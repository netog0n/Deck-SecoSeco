using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeckSecoSeco;

internal enum LayoutMode { Single, Grid, Main }

/// <summary>Um jogo/site com várias contas: endereço, quantidade de contas, nomes e fotos.</summary>
internal sealed class GameProfile
{
    public const int MaxAccounts = 8;
    public const string LegacyId = "pokeidle";
    public const string DefaultUrl = "https://pokeidle.io/app";

    public string Id { get; set; } = LegacyId;
    public string Name { get; set; } = "PokeIdle";
    public string Url { get; set; } = DefaultUrl;
    public int Accounts { get; set; } = 4;
    public string[] Names { get; set; } = [];
    public string[] Images { get; set; } = [];
    public int ActiveIndex { get; set; }

    public string NameOf(int index)
        => index >= 0 && index < Names.Length && !string.IsNullOrWhiteSpace(Names[index]) ? Names[index] : $"Conta {index + 1}";

    public string ImageOf(int index)
        => index >= 0 && index < Images.Length ? Images[index] ?? "" : "";

    /// <summary>Nome do perfil do WebView2. O primeiro jogo mantém os nomes antigos, para não perder os logins.</summary>
    public string ProfileName(int index)
        => SharedProfile ?? (Id == LegacyId ? $"DeckSecoSeco_{index + 1}" : $"DeckSecoSeco_{Id}_{index + 1}");

    /// <summary>Se definido, todas as contas deste perfil usam o mesmo perfil do WebView2 (um login só).</summary>
    [JsonIgnore]
    public string? SharedProfile { get; set; }

    /// <summary>Contas do farming da Twitch: modo econômico forçado e scripts da Twitch.</summary>
    [JsonIgnore]
    public bool Farming { get; set; }

    public GameProfile Clone() => new()
    {
        Id = Id,
        Name = Name,
        Url = Url,
        Accounts = Accounts,
        Names = (string[])Names.Clone(),
        Images = (string[])Images.Clone(),
        ActiveIndex = ActiveIndex
    };

    /// <summary>Garante 8 posições em Names e Images.</summary>
    public void EnsureSlots()
    {
        var names = new string[MaxAccounts];
        var images = new string[MaxAccounts];
        for (int i = 0; i < MaxAccounts; i++)
        {
            string? n = Names is { Length: > 0 } && i < Names.Length ? Names[i] : null;
            names[i] = string.IsNullOrWhiteSpace(n) ? $"Conta {i + 1}" : n.Trim();
            images[i] = Images is { Length: > 0 } && i < Images.Length ? Images[i] ?? "" : "";
        }
        Names = names;
        Images = images;
    }

    public void Normalize()
    {
        string id = new string((Id ?? "").ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
        Id = id.Length == 0 ? "jogo" : id.Length > 20 ? id[..20] : id;

        Name = string.IsNullOrWhiteSpace(Name) ? "Jogo" : Name.Trim();
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http"))
            Url = DefaultUrl;

        Accounts = Math.Clamp(Accounts, 1, MaxAccounts);
        EnsureSlots();
        ActiveIndex = Math.Clamp(ActiveIndex, 0, Accounts - 1);
    }
}

/// <summary>Farming de pontos do canal da Twitch: quais canais assistir e como.</summary>
internal sealed class FarmSettings
{
    /// <summary>Canais oficiais que aparecem em "Bônus Twitch" no jogo (pode editar a lista).</summary>
    public static readonly string[] SeedChannels =
    [
        "Kennzy", "Rodil", "ClovaoBengala", "aXtLOL", "FaturetoSL", "Guaxilol1", "DenisSniderTV", "mecmeno",
        "Moulazz", "Daniels", "YoDa", "TFToddy", "PatoPapao", "Biscoitao", "cogu", "Techzz", "dersin2k",
        "yeTz", "revolta", "ookina", "matta", "fnblol9", "brtt"
    ];

    public bool Enabled { get; set; }              // começa desligado: ligue depois de entrar na Twitch
    public int Slots { get; set; } = 2;            // a Twitch conta no máximo 2 lives por conta
    public int RotateMinutes { get; set; } = 30;   // troca de canal a cada tanto tempo
    public int CheckSeconds { get; set; } = 120;   // de quanto em quanto tempo olha quem está ao vivo
    public bool Seeded { get; set; }
    public List<string> Channels { get; set; } = new();
    public List<string> Pinned { get; set; } = new();     // as lives escolhidas pelo usuário (até 2)
    public bool FillWithOthers { get; set; }              // se uma escolhida está offline, usa o slot com outra live

    public FarmSettings Clone() => new()
    {
        Enabled = Enabled,
        Slots = Slots,
        RotateMinutes = RotateMinutes,
        CheckSeconds = CheckSeconds,
        Seeded = Seeded,
        Channels = new List<string>(Channels),
        Pinned = new List<string>(Pinned),
        FillWithOthers = FillWithOthers
    };

    /// <summary>Aceita "nome", "@nome" ou o link do canal. Devolve null se não for um nome válido.</summary>
    public static string? CleanChannel(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = raw.Trim();
        int slash = s.LastIndexOf('/');
        if (slash >= 0) s = s[(slash + 1)..];
        int cut = s.IndexOfAny(new[] { '?', '#' });
        if (cut >= 0) s = s[..cut];
        s = s.Trim().TrimStart('@');
        if (s.Length < 3 || s.Length > 25) return null;
        return s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? s : null;
    }

    public void Normalize()
    {
        Slots = Math.Clamp(Slots, 1, 2);
        RotateMinutes = Math.Clamp(RotateMinutes, 10, 240);
        CheckSeconds = Math.Clamp(CheckSeconds, 60, 900);
        Channels ??= new();

        if (!Seeded)
        {
            if (Channels.Count == 0) Channels.AddRange(SeedChannels);
            Seeded = true;   // depois disso, uma lista vazia é escolha do usuário
        }

        var clean = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in Channels)
        {
            string? name = CleanChannel(raw);
            if (name is not null && seen.Add(name)) clean.Add(name);
        }
        Channels = clean;

        // escolhidas: só valem canais que estão na lista (com a grafia dela), sem repetir, até o limite de slots
        var pins = new List<string>();
        foreach (var raw in Pinned ?? new List<string>())
        {
            string? match = Channels.FirstOrDefault(c => string.Equals(c, CleanChannel(raw), StringComparison.OrdinalIgnoreCase));
            if (match is not null && !pins.Contains(match) && pins.Count < Slots) pins.Add(match);
        }
        Pinned = pins;
    }
}

/// <summary>Preferências do usuário, salvas em config.json ao lado do executável.</summary>
internal sealed class AppSettings
{
    private static readonly string ConfigPath = Path.Combine(AppContext.BaseDirectory, "config.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public List<GameProfile> Games { get; set; } = new();
    public FarmSettings Farm { get; set; } = new();
    public string ActiveGame { get; set; } = GameProfile.LegacyId;
    public LayoutMode Layout { get; set; } = LayoutMode.Single;

    // Campos da v1 (um jogo só): lidos apenas para migrar e descartados depois.
    [JsonPropertyName("Url"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyUrl { get; set; }
    [JsonPropertyName("Names"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? LegacyNames { get; set; }
    [JsonPropertyName("AccountImages"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? LegacyImages { get; set; }
    [JsonPropertyName("ActiveIndex"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LegacyActive { get; set; }

    public bool Muted { get; set; } = true;            // áudio desligado (economiza CPU)
    public bool KeepAlive { get; set; } = true;        // anti-throttling em segundo plano
    public bool EcoCss { get; set; } = true;           // remove animações/sombras da página
    public bool NoSprites { get; set; } = false;       // troca imagens por 1x1 transparente
    public bool BlockTrackers { get; set; } = true;    // bloqueia analytics
    public bool AutoRecover { get; set; } = true;      // reconecta contas que caírem
    public bool LoadHunt { get; set; } = true;         // extensão /hunt (onde caçar)
    public bool RightClickPanel { get; set; } = true;  // clique direito alterna entre a conta e o painel
    public int RamTrimSeconds { get; set; } = 60;      // 0 = desligado
    public int CpuPriority { get; set; } = 1;          // 0 normal, 1 abaixo do normal, 2 ociosa

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(ConfigPath));
                if (loaded is not null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch
        {
            // JSON corrompido: cai para os padrões.
        }

        var defaults = new AppSettings();
        defaults.Normalize();
        defaults.Save();
        return defaults;
    }

    public void Normalize()
    {
        Games ??= new();
        Farm ??= new();
        Farm.Normalize();

        // Migração da v1: um jogo (PokeIdle) com 4 contas.
        if (Games.Count == 0)
        {
            Games.Add(new GameProfile
            {
                Id = GameProfile.LegacyId,
                Name = "PokeIdle",
                Url = LegacyUrl ?? GameProfile.DefaultUrl,
                Accounts = 4,
                Names = LegacyNames ?? Array.Empty<string>(),
                Images = LegacyImages ?? Array.Empty<string>(),
                ActiveIndex = LegacyActive ?? 0
            });
            ActiveGame = GameProfile.LegacyId;
        }
        LegacyUrl = null;
        LegacyNames = null;
        LegacyImages = null;
        LegacyActive = null;

        var ids = new HashSet<string>();
        foreach (var game in Games)
        {
            game.Normalize();
            string baseId = game.Id;
            int n = 2;
            while (!ids.Add(game.Id)) game.Id = baseId + n++;
        }
        if (!Games.Any(g => g.Id == ActiveGame)) ActiveGame = Games[0].Id;

        if (!Enum.IsDefined(Layout)) Layout = LayoutMode.Single;
        if (CpuPriority < 0 || CpuPriority > 2) CpuPriority = 1;
        RamTrimSeconds = RamTrimSeconds <= 0 ? 0 : Math.Clamp(RamTrimSeconds, 15, 3600);
    }

    public void Save()
    {
        try
        {
            Normalize();
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, Json));
        }
        catch
        {
            // Pasta somente leitura: ignora.
        }
    }
}

/// <summary>
/// Guarda quando a sessão começou e as quedas recuperadas, para o contador "sessão" e
/// "quedas recuperadas 24h" sobreviverem a um reinício rápido do programa.
/// </summary>
internal sealed class SessionState
{
    private static readonly string StatePath = Path.Combine(AppContext.BaseDirectory, "state.json");

    public DateTime SessionStartUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenUtc { get; set; } = DateTime.UtcNow;
    public List<DateTime> DropsUtc { get; set; } = new();

    public static SessionState Load()
    {
        try
        {
            if (File.Exists(StatePath))
            {
                var s = JsonSerializer.Deserialize<SessionState>(File.ReadAllText(StatePath));
                // Só continua a sessão se o programa esteve ativo há poucos minutos.
                if (s is not null
                    && s.SessionStartUtc <= DateTime.UtcNow
                    && DateTime.UtcNow - s.LastSeenUtc < TimeSpan.FromMinutes(15))
                {
                    s.DropsUtc ??= new();
                    s.Prune();
                    return s;
                }
            }
        }
        catch
        {
            // Estado inválido: começa uma sessão nova.
        }
        return new SessionState();
    }

    public void Prune() => DropsUtc.RemoveAll(d => d < DateTime.UtcNow.AddHours(-24));

    public void Save()
    {
        try
        {
            File.WriteAllText(StatePath, JsonSerializer.Serialize(this));
        }
        catch
        {
            // Ignora falha de escrita.
        }
    }
}
