namespace DeckSecoSeco;

/// <summary>Consulta leve para saber se um canal está ao vivo (sem login e sem abrir a página).</summary>
internal static class TwitchLive
{
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(8)
    };

    /// <summary>
    /// A miniatura ao vivo só existe enquanto o canal transmite: 200 = ao vivo, redirecionamento/404 = offline.
    /// Pode atrasar alguns minutos; a página do canal confirma depois. Devolve null se não deu para saber.
    /// </summary>
    public static async Task<bool?> IsLiveAsync(string login)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"https://static-cdn.jtvnw.net/previews-ttv/live_user_{login.ToLowerInvariant()}-80x45.jpg");
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            int code = (int)response.StatusCode;
            if (code == 200) return true;
            if (code is 301 or 302 or 303 or 307 or 308 or 404) return false;
            return null;
        }
        catch
        {
            return null;
        }
    }
}

internal sealed class FarmChannel
{
    public FarmChannel(string name) => Name = name;

    public string Name { get; }
    public string Login => Name.ToLowerInvariant();

    public bool? Live { get; set; }                 // null = ainda não sabemos
    public bool Playing { get; set; }               // o vídeo está tocando na página
    public int WatchedSeconds { get; set; }         // tempo assistido nesta sessão
    public string Balance { get; set; } = "";       // pontos do canal, lidos da página
    public int Slot { get; set; } = -1;             // -1 = não está sendo assistido
    public DateTime SlotSince { get; set; }
    public DateTime PageOfflineUntil { get; set; }  // a página disse "offline": ignora a miniatura por um tempo
}

/// <summary>
/// Decide quais canais assistir. A Twitch só conta até 2 lives ao mesmo tempo por conta (com mais de 2,
/// nenhuma é contada), então o rodízio usa no máximo 2 "slots" e troca de canal entre os que estão ao vivo,
/// dando preferência a quem foi menos assistido.
/// </summary>
internal sealed class FarmEngine
{
    private readonly FarmSettings _cfg;
    private readonly string?[] _assigned = new string?[2];
    private DateTime _lastCheck = DateTime.MinValue;

    public List<FarmChannel> Channels { get; private set; } = new();

    public FarmEngine(FarmSettings cfg)
    {
        _cfg = cfg;
        Reload();
    }

    public int WatchingCount => Channels.Count(c => c.Slot >= 0 && c.Live != false);
    public int LiveCount => Channels.Count(c => c.Live == true);

    /// <summary>Recarrega a lista de canais das configurações, guardando o que já se sabia de cada um.</summary>
    public void Reload()
    {
        var old = Channels.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        Channels = _cfg.Channels
            .Select(name => old.TryGetValue(name, out var known) ? known : new FarmChannel(name))
            .ToList();
        _lastCheck = DateTime.MinValue;   // força uma nova consulta
    }

    public bool NeedsLiveRefresh(DateTime now) => (now - _lastCheck).TotalSeconds >= _cfg.CheckSeconds;

    public async Task RefreshLiveAsync()
    {
        _lastCheck = DateTime.UtcNow;
        using var gate = new SemaphoreSlim(6);   // poucas consultas ao mesmo tempo, para ser educado com o servidor

        await Task.WhenAll(Channels.ToList().Select(async channel =>
        {
            await gate.WaitAsync();
            try
            {
                bool? live = await TwitchLive.IsLiveAsync(channel.Login);
                if (!live.HasValue) return;
                if (live == true && channel.PageOfflineUntil > DateTime.UtcNow) return;
                channel.Live = live;
            }
            finally
            {
                gate.Release();
            }
        }));
    }

    /// <summary>Estado que a própria página do canal informa (a cada ~15 s).</summary>
    public void OnPageStatus(int slot, bool live, bool playing, string balance)
    {
        var channel = Channels.FirstOrDefault(c => c.Slot == slot);
        if (channel is null) return;

        channel.Playing = playing;
        if (!string.IsNullOrWhiteSpace(balance)) channel.Balance = balance;

        if (live)
        {
            channel.Live = true;
        }
        else if ((DateTime.UtcNow - channel.SlotSince).TotalSeconds > 90)   // dá tempo de a página carregar
        {
            channel.Live = false;
            channel.PageOfflineUntil = DateTime.UtcNow.AddMinutes(10);
        }
    }

    /// <summary>Soma o tempo assistido de quem está em um slot com o vídeo tocando.</summary>
    public void AddWatchedSeconds(int seconds, DateTime now)
    {
        foreach (var channel in Channels.Where(c => c.Slot >= 0))
        {
            if (channel.Playing || (now - channel.SlotSince).TotalSeconds < 60)
                channel.WatchedSeconds += seconds;
        }
    }

    /// <summary>
    /// Devolve o que precisa mudar nos slots: (slot, canal) ou (slot, null) para liberar.
    /// Com canais escolhidos, só eles são assistidos (cada um fica no seu slot, sem rodízio). Sem escolhidos,
    /// o rodízio automático escolhe entre as lives no ar.
    /// </summary>
    public List<(int Slot, string? Channel)> Plan(DateTime now, bool active)
    {
        var changes = new List<(int, string?)>();
        int slots = Math.Clamp(_cfg.Slots, 1, 2);

        var pins = new List<FarmChannel>();
        foreach (string name in _cfg.Pinned)
        {
            var channel = Channels.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
            if (channel is not null && !pins.Contains(channel) && pins.Count < slots) pins.Add(channel);
        }
        bool manual = pins.Count > 0;

        // cada escolhida fica no slot em que já estava; as novas vão para o primeiro slot livre
        var reserved = new FarmChannel?[2];
        foreach (var pin in pins.Where(p => p.Slot is 0 or 1 && p.Slot < slots))
            reserved[pin.Slot] ??= pin;
        foreach (var pin in pins.Where(p => !reserved.Contains(p)))
        {
            int free = Array.FindIndex(reserved, 0, slots, x => x is null);
            if (free >= 0) reserved[free] = pin;
        }

        for (int s = 0; s < 2; s++)
        {
            var current = Channels.FirstOrDefault(c => c.Slot == s);

            if (!active || s >= slots)
            {
                if (current is not null) current.Slot = -1;
                Release(s, changes);
                continue;
            }

            FarmChannel? next;
            var pinned = reserved[s];
            if (pinned is not null)
            {
                // escolhida: fica enquanto estiver no ar; offline, o slot espera (ou é completado, se o usuário quiser)
                bool usable = pinned.Live == true || (ReferenceEquals(current, pinned) && pinned.Live != false);
                next = usable ? pinned : _cfg.FillWithOthers ? Rotate(s, current, now, pins) : null;
            }
            else if (manual && !_cfg.FillWithOthers)
            {
                next = null;
            }
            else
            {
                next = Rotate(s, current, now, pins);
            }

            if (current is not null && !ReferenceEquals(current, next)) current.Slot = -1;

            if (next is null)
            {
                Release(s, changes);
                continue;
            }

            if (!ReferenceEquals(current, next))
            {
                next.Slot = s;
                next.SlotSince = now;
                next.Playing = false;
            }
            if (!string.Equals(_assigned[s], next.Login, StringComparison.Ordinal))
            {
                _assigned[s] = next.Login;
                changes.Add((s, next.Login));
            }
        }
        return changes;
    }

    private void Release(int slot, List<(int, string?)> changes)
    {
        if (_assigned[slot] is null) return;
        _assigned[slot] = null;
        changes.Add((slot, null));
    }

    /// <summary>Rodízio automático: continua no atual até vencer o tempo; depois vai para a live menos assistida.</summary>
    private FarmChannel? Rotate(int slot, FarmChannel? current, DateTime now, List<FarmChannel> pins)
    {
        bool currentIsPin = current is not null && pins.Contains(current);
        if (current is not null && !currentIsPin && current.Live != false
            && (now - current.SlotSince).TotalMinutes < _cfg.RotateMinutes)
            return current;

        var next = Channels
            .Select((channel, index) => (channel, index))
            .Where(t => t.channel.Live == true && !pins.Contains(t.channel)
                        && (t.channel.Slot == -1 || t.channel.Slot == slot) && t.channel != current)
            .OrderBy(t => t.channel.WatchedSeconds)
            .ThenBy(t => t.index)
            .Select(t => t.channel)
            .FirstOrDefault();

        // o tempo do atual venceu, mas não há outra live: continua nele e recomeça a contagem
        if (next is null && current is { Live: not false } && !currentIsPin)
        {
            current.SlotSince = now;
            next = current;
        }
        return next;
    }
}
