using System.Text.Json;

namespace DeckSecoSeco;

internal enum LayoutMode { Single, Grid, Main }

/// <summary>Preferências do usuário, salvas em config.json ao lado do executável.</summary>
internal sealed class AppSettings
{
    private static readonly string ConfigPath = Path.Combine(AppContext.BaseDirectory, "config.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string Url { get; set; } = "https://pokeidle.io/app";
    public string[] Names { get; set; } = ["Conta 1", "Conta 2", "Conta 3", "Conta 4"];
    public string[] AccountImages { get; set; } = ["", "", "", ""];
    public LayoutMode Layout { get; set; } = LayoutMode.Single;
    public int ActiveIndex { get; set; } = 0;

    public bool Muted { get; set; } = true;            // áudio desligado (economiza CPU)
    public bool KeepAlive { get; set; } = true;        // anti-throttling em segundo plano
    public bool EcoCss { get; set; } = true;           // remove animações/sombras da página
    public bool NoSprites { get; set; } = false;       // troca imagens por 1x1 transparente
    public bool BlockTrackers { get; set; } = true;    // bloqueia analytics
    public bool AutoRecover { get; set; } = true;      // reconecta contas que caírem
    public bool LoadHunt { get; set; } = true;         // extensão /hunt (onde caçar)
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
        defaults.Save();
        return defaults;
    }

    public void Normalize()
    {
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http"))
            Url = "https://pokeidle.io/app";

        var names = new string[4];
        for (int i = 0; i < 4; i++)
        {
            string? n = Names is { Length: > 0 } && i < Names.Length ? Names[i] : null;
            names[i] = string.IsNullOrWhiteSpace(n) ? $"Conta {i + 1}" : n.Trim();
        }
        Names = names;

        var images = new string[4];
        for (int i = 0; i < 4; i++)
            images[i] = AccountImages is { Length: > 0 } && i < AccountImages.Length ? AccountImages[i] ?? "" : "";
        AccountImages = images;

        if (ActiveIndex < 0 || ActiveIndex > 3) ActiveIndex = 0;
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
