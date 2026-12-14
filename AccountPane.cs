using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DeckSecoSeco;

internal enum PaneState { Loading, Online, Down }

/// <summary>
/// Uma conta: cabeçalho (status + nome + botões) e um WebView2 com perfil próprio e isolado.
/// Também cuida de detectar queda e reconectar sozinho.
/// </summary>
internal sealed class AccountPane : Panel
{
    private static readonly byte[] Png1x1 = MakeTransparentPng();
    private static readonly string[] TrackerHosts = ["cloudflareinsights.com", "google-analytics.com", "googletagmanager.com"];

    // Roda em toda página antes dos scripts do jogo.
    private const string BootTemplate = """
        (() => {
          if (window.__dss) return;
          const addDoc = document.addEventListener.bind(document);

          // 1. Mantém a página "visível" para o navegador não frear timers e WebSocket em segundo plano.
          if (__KEEP__) {
            try {
              Object.defineProperty(document, 'hidden', { configurable: true, get: () => false });
              Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => 'visible' });
              window.addEventListener('visibilitychange', (e) => e.stopImmediatePropagation(), true);
              addDoc('visibilitychange', (e) => e.stopImmediatePropagation(), true);
              document.addEventListener = (t, l, o) =>
                (t === 'visibilitychange' || t === 'webkitvisibilitychange') ? undefined : addDoc(t, l, o);
            } catch (e) {}
          }

          // 2. Modo eco visual: sem animações, transições e sombras.
          let sheet = null;
          const ECO = '*,*::before,*::after{animation:none!important;transition:none!important;box-shadow:none!important;text-shadow:none!important;filter:none!important;backdrop-filter:none!important}';
          window.__dss = {
            eco(on) {
              try {
                if (!sheet) { sheet = new CSSStyleSheet(); sheet.replaceSync(ECO); }
                const has = document.adoptedStyleSheets.includes(sheet);
                if (on && !has) document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
                else if (!on && has) document.adoptedStyleSheets = document.adoptedStyleSheets.filter((s) => s !== sheet);
              } catch (e) {}
            }
          };
          window.__dss.eco(__ECO__);

          // 3. Atalhos funcionam mesmo com o foco dentro do jogo.
          window.addEventListener('keydown', (e) => {
            const w = window.chrome && window.chrome.webview;
            if (!w) return;
            let k = null;
            const c = (e.key || '').toLowerCase();
            if (e.key === 'F4' && !e.altKey && !e.ctrlKey) k = 'grid';
            else if (e.key === 'F11') k = 'full';
            else if (e.altKey && !e.ctrlKey && !e.shiftKey) {
              if (c.length === 1 && c >= '1' && c <= '8') k = 'tab:' + c;
              else if (c === 'g') k = 'grid';
              else if (c === 'a') k = 'afk';
              else if (c === 'm') k = 'mute';
              else if (c === 'p') k = 'panel';
            }
            if (k) { e.preventDefault(); w.postMessage('key:' + k); }
          }, true);

          // 4. Clique direito alterna entre a conta e o painel inicial.
          window.addEventListener('contextmenu', (e) => {
            const w = window.chrome && window.chrome.webview;
            if (!__RC__ || !w) return;
            e.preventDefault();
            w.postMessage('key:panel');
          }, true);
        })();
        """;

    // Só nas contas do farming: qualidade mínima, sem som, clica no baú de bônus e informa o estado à janela.
    private const string TwitchTemplate = """
        (() => {
          if (!/(^|\.)twitch\.tv$/.test(location.hostname) || window.__dssTw) return;
          window.__dssTw = true;

          try {
            localStorage.setItem('video-quality', JSON.stringify({ default: '160p30' }));
            localStorage.setItem('video-muted', JSON.stringify({ default: true }));
            localStorage.setItem('volume', '0');
          } catch (e) {}

          const post = (o) => {
            try { window.chrome.webview.postMessage('twitch:' + JSON.stringify(o)); } catch (e) {}
          };
          const click = (el) => {
            if (!el) return false;
            (el.closest('button') || el).click();
            return true;
          };

          setInterval(() => {
            try {
              // aviso de conteúdo para maiores
              click(document.querySelector('[data-a-target="content-classification-gate-overlay-start-watching-button"]'));
              // baú de bônus dos pontos do canal
              click(document.querySelector('button[aria-label="Claim Bonus"], .claimable-bonus__icon'));

              const v = document.querySelector('video');
              if (v) {
                v.muted = true;
                if (v.paused) v.play().catch(() => {});
              }
              const bal = document.querySelector('[data-test-selector="copo-balance-string"]');
              post({
                live: !!v && v.readyState > 0 && v.duration === Infinity,
                playing: !!v && !v.paused && v.readyState > 2,
                balance: bal ? bal.textContent.trim() : ''
              });
            } catch (e) {}
          }, 15000);
        })();
        """;

    private readonly AppSettings _cfg;
    private readonly Panel _header;
    private readonly ChipButton _btnFocus;
    private readonly ChipButton _btnReload;
    private readonly List<(string Uri, CoreWebView2WebResourceContext Ctx)> _filters = new();

    private WebView2? _web;
    private string? _scriptId;
    private readonly GameProfile _game;
    private string _displayName;
    private bool _pendingRecovery;
    private DateTime _retryAtUtc = DateTime.MaxValue;
    private int _retryStreak;
    private int _heartbeatFails;

    public int Index { get; }
    public GameProfile Game => _game;

    private string? _urlOverride;
    private bool _light = true;
    private string Url => _urlOverride ?? _game.Url;
    private bool ImagesBlocked => _cfg.NoSprites || (_game.Farming && _light);
    public PaneState State { get; private set; } = PaneState.Loading;
    public bool Ready => _web?.CoreWebView2 is not null;

    public event Action<AccountPane>? StateChanged;
    public event Action<AccountPane>? Recovered;
    public event Action<AccountPane>? BrowserDied;
    public event Action<AccountPane>? FocusClicked;
    public event Action<string>? KeyMessage;
    public event Action<AccountPane, string>? TwitchMessage;

    public AccountPane(GameProfile game, int index, AppSettings cfg)
    {
        Index = index;
        _cfg = cfg;
        _game = game;
        _displayName = game.NameOf(index);

        Padding = new Padding(1);
        BackColor = Theme.Border;

        _header = new Panel { Dock = DockStyle.Top, Height = this.Px(32), BackColor = Theme.Surface };
        _header.Paint += PaintHeader;
        _header.Resize += (_, _) => LayoutHeader();

        _btnFocus = new ChipButton { Icon = IconKind.Full, Style = ChipStyle.Ghost, BackColor = Theme.Surface };
        _btnReload = new ChipButton { Icon = IconKind.Refresh, Style = ChipStyle.Ghost, BackColor = Theme.Surface };
        _btnFocus.Click += (_, _) => FocusClicked?.Invoke(this);
        _btnReload.Click += (_, _) => Reload();
        _header.Controls.Add(_btnFocus);
        _header.Controls.Add(_btnReload);

        Controls.Add(_header);
        LayoutHeader();
    }

    private static byte[] MakeTransparentPng()
    {
        using var bmp = new Bitmap(1, 1, PixelFormat.Format32bppArgb);
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    // ---------------------------------------------------------------- cabeçalho

    private void LayoutHeader()
    {
        int w = this.Px(28), h = this.Px(24), gap = this.Px(2);
        int y = Math.Max(0, (_header.Height - h) / 2);
        int right = _header.Width - this.Px(6);
        _btnReload.SetBounds(right - w, y, w, h);
        _btnFocus.SetBounds(right - w * 2 - gap, y, w, h);
    }

    private void PaintHeader(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var pen = new Pen(Theme.Border))
            g.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);

        int d = this.Px(8), cy = _header.Height / 2;
        using (var b = new SolidBrush(Theme.StateColor(State)))
            g.FillEllipse(b, this.Px(12), cy - d / 2, d, d);

        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                      TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

        // estado à direita, antes dos botões
        string status = State switch
        {
            PaneState.Down => "Reconectando…",
            PaneState.Loading => "Carregando…",
            _ => "Online"
        };
        Color statusColor = State switch
        {
            PaneState.Down => Theme.Bad,
            PaneState.Loading => Theme.Warn,
            _ => Theme.Muted
        };
        int right = _btnFocus.Left - this.Px(8);
        int sw = TextRenderer.MeasureText(status, Theme.Small, new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        TextRenderer.DrawText(g, status, Theme.Small, new Rectangle(right - sw, 0, sw + 4, _header.Height), statusColor, flags);

        int left = this.Px(28);
        int width = Math.Max(10, right - sw - this.Px(10) - left);
        TextRenderer.DrawText(g, _displayName, Theme.UiBold, new Rectangle(left, 0, width, _header.Height), Theme.Fg,
            flags | TextFormatFlags.EndEllipsis);
    }

    public void SetHighlight(bool on) => BackColor = on ? Theme.Accent : Theme.Border;

    public void RefreshName()
    {
        _displayName = _game.NameOf(Index);
        _header.Invalidate();
    }

    // ---------------------------------------------------------------- estado

    private void SetState(PaneState s)
    {
        if (State == s) return;
        State = s;
        _header.Invalidate();
        StateChanged?.Invoke(this);
    }

    public void MarkDown()
    {
        _pendingRecovery = true;
        _retryAtUtc = DateTime.UtcNow.AddSeconds(5);
        SetState(PaneState.Down);
    }

    // ---------------------------------------------------------------- WebView2

    private void BuildWebView()
    {
        _web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Theme.Bg };
        Controls.Add(_web);
        Controls.SetChildIndex(_web, 0); // o Fill precisa ser o primeiro da lista para ocupar o resto
    }

    public async Task InitAsync(CoreWebView2Environment env)
    {
        if (_web is null) BuildWebView();
        SetState(PaneState.Loading);

        var options = env.CreateCoreWebView2ControllerOptions();
        options.ProfileName = _game.ProfileName(Index);   // perfil próprio = cookies e saves isolados
        options.IsInPrivateModeEnabled = false;
        options.ScriptLocale = "pt-BR";

        await _web!.EnsureCoreWebView2Async(env, options);
        var core = _web.CoreWebView2;

        core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;

        core.ProcessFailed += OnProcessFailed;
        core.WebResourceRequested += OnResourceRequested;
        core.NavigationStarting += (_, _) => { if (State == PaneState.Online) SetState(PaneState.Loading); };
        core.NavigationCompleted += OnNavigationCompleted;
        core.WebMessageReceived += (_, args) =>
        {
            try
            {
                string msg = args.TryGetWebMessageAsString();
                if (msg.StartsWith("key:", StringComparison.Ordinal)) KeyMessage?.Invoke(msg);
                else if (msg.StartsWith("twitch:", StringComparison.Ordinal)) TwitchMessage?.Invoke(this, msg[7..]);
            }
            catch
            {
                // Mensagem que não é texto: ignora.
            }
        };

        await SyncHuntAsync();      // a extensão precisa estar pronta antes da navegação
        ApplySettings();
        await InstallBootScriptAsync();
        core.Navigate(Url);
    }

    /// <summary>Recria o controle do zero (usado quando o navegador inteiro caiu).</summary>
    public async Task RebuildAsync(CoreWebView2Environment env)
    {
        if (_web is not null)
        {
            Controls.Remove(_web);
            try { _web.Dispose(); } catch { /* o navegador já estava morto */ }
            _web = null;
        }
        _filters.Clear();
        _scriptId = null;
        BuildWebView();
        await InitAsync(env);
    }

    private string BuildBootScript()
    {
        string script = BootTemplate
            .Replace("__KEEP__", _cfg.KeepAlive || _game.Farming ? "true" : "false")
            .Replace("__ECO__", _cfg.EcoCss || _game.Farming ? "true" : "false")
            .Replace("__RC__", _cfg.RightClickPanel ? "true" : "false");
        return _game.Farming ? script + "\n" + TwitchTemplate : script;
    }

    public async Task InstallBootScriptAsync()
    {
        var core = _web?.CoreWebView2;
        if (core is null) return;

        if (_scriptId is not null)
        {
            core.RemoveScriptToExecuteOnDocumentCreated(_scriptId);
            _scriptId = null;
        }
        _scriptId = await core.AddScriptToExecuteOnDocumentCreatedAsync(BuildBootScript());

        try
        {
            await core.ExecuteScriptAsync($"window.__dss && window.__dss.eco({(_cfg.EcoCss ? "true" : "false")})");
        }
        catch
        {
            // Página em transição.
        }
    }

    /// <summary>Pasta da extensão /hunt, copiada junto do executável.</summary>
    private static string? HuntDirectory()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Extensions", "hunt");
        return File.Exists(Path.Combine(dir, "manifest.json")) ? dir : null;
    }

    /// <summary>Liga/desliga a extensão /hunt neste perfil, conforme os Ajustes.</summary>
    public async Task SyncHuntAsync()
    {
        var core = _web?.CoreWebView2;
        if (core is null || _game.Farming) return;

        try
        {
            var all = await core.Profile.GetBrowserExtensionsAsync();
            var hunt = all.FirstOrDefault(x => x.Name.Contains("hunt", StringComparison.OrdinalIgnoreCase));

            if (_cfg.LoadHunt)
            {
                string? dir = HuntDirectory();
                if (hunt is null && dir is not null) await core.Profile.AddBrowserExtensionAsync(dir);
                else if (hunt is not null && !hunt.IsEnabled) await hunt.EnableAsync(true);
            }
            else if (hunt is not null)
            {
                await hunt.RemoveAsync();
            }
        }
        catch
        {
            // Runtime sem suporte a extensões: o programa segue sem o /hunt.
        }
    }

    /// <summary>Aplica áudio e filtros de requisição (rastreadores / sem sprites).</summary>
    public void ApplySettings()
    {
        var core = _web?.CoreWebView2;
        if (core is null) return;

        core.IsMuted = _cfg.Muted;

        foreach (var (uri, ctx) in _filters)
            core.RemoveWebResourceRequestedFilter(uri, ctx);
        _filters.Clear();

        if (_cfg.BlockTrackers)
        {
            foreach (string host in TrackerHosts)
                AddFilter(core, $"*{host}*", CoreWebView2WebResourceContext.All);
        }
        if (ImagesBlocked)
            AddFilter(core, "*", CoreWebView2WebResourceContext.Image);
    }

    private void AddFilter(CoreWebView2 core, string uri, CoreWebView2WebResourceContext ctx)
    {
        core.AddWebResourceRequestedFilter(uri, ctx);
        _filters.Add((uri, ctx));
    }

    public void SetMuted(bool muted)
    {
        var core = _web?.CoreWebView2;
        if (core is not null) core.IsMuted = muted;
    }

    private void OnResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var env = _web?.CoreWebView2?.Environment;
        if (env is null) return;

        string uri = e.Request.Uri;
        bool tracker = TrackerHosts.Any(h => uri.Contains(h, StringComparison.OrdinalIgnoreCase));

        if (tracker && _cfg.BlockTrackers)
        {
            e.Response = env.CreateWebResourceResponse(Stream.Null, 204, "No Content", "");
        }
        else if (e.ResourceContext == CoreWebView2WebResourceContext.Image && ImagesBlocked)
        {
            e.Response = env.CreateWebResourceResponse(
                new MemoryStream(Png1x1, writable: false), 200, "OK", "Content-Type: image/png");
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        bool ok = e.IsSuccess && e.HttpStatusCode < 500;
        if (ok)
        {
            _retryAtUtc = DateTime.MaxValue;
            _retryStreak = 0;
            _heartbeatFails = 0;
            SetState(PaneState.Online);
            if (_pendingRecovery)
            {
                _pendingRecovery = false;
                Recovered?.Invoke(this);
            }
        }
        else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
        {
            MarkDown();
        }
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        switch (e.ProcessFailedKind)
        {
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                BrowserDied?.Invoke(this);
                break;
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
            case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
            case CoreWebView2ProcessFailedKind.FrameRenderProcessExited:
                MarkDown(); // o próximo Tick navega de novo
                break;
        }
    }

    // ---------------------------------------------------------------- ações

    public void Reload()
    {
        var core = _web?.CoreWebView2;
        if (core is null) return;
        if (State == PaneState.Down) core.Navigate(Url);
        else core.Reload();
    }

    /// <summary>Vai para outro endereço (o farming troca o canal de cada slot). Também vale para as recuperações.</summary>
    public void NavigateTo(string url)
    {
        _urlOverride = url;
        _web?.CoreWebView2?.Navigate(url);
    }

    /// <summary>Contas do farming: true = modo mais econômico (sem imagens). Falso só durante o login, que usa imagens.</summary>
    public void SetLightMode(bool on)
    {
        _light = on;
        ApplySettings();
    }

    public void SetTitle(string text)
    {
        _displayName = text;
        _header.Invalidate();
    }

    /// <summary>Lê um cookie do perfil desta conta (o farming usa para saber se a Twitch está logada).</summary>
    public async Task<string?> GetCookieAsync(string uri, string name)
    {
        var core = _web?.CoreWebView2;
        if (core is null) return null;
        try
        {
            var cookies = await core.CookieManager.GetCookiesAsync(uri);
            return cookies.FirstOrDefault(c => c.Name == name)?.Value;
        }
        catch
        {
            return null;
        }
    }

    public void NavigateToConfiguredUrl() => _web?.CoreWebView2?.Navigate(Url);

    /// <summary>Chamado a cada ~5 s: reconecta se caiu e, a cada ~30 s, testa se a página responde.</summary>
    public async Task TickAsync(bool heartbeat)
    {
        if (!_cfg.AutoRecover) return;
        var core = _web?.CoreWebView2;
        if (core is null) return;

        try
        {
            if (State == PaneState.Down)
            {
                if (DateTime.UtcNow >= _retryAtUtc)
                {
                    _retryStreak++;
                    _retryAtUtc = DateTime.UtcNow.AddSeconds(Math.Min(120, 10 * _retryStreak));
                    core.Navigate(Url);
                }
                return;
            }

            if (!heartbeat || State != PaneState.Online) return;

            var probe = core.ExecuteScriptAsync("1");
            if (await Task.WhenAny(probe, Task.Delay(8000)) == probe)
            {
                _heartbeatFails = 0;
                return;
            }
            RegisterHeartbeatFailure();
        }
        catch
        {
            RegisterHeartbeatFailure();
        }
    }

    private void RegisterHeartbeatFailure()
    {
        // Duas falhas seguidas, para não confundir uma travada rápida com queda.
        if (++_heartbeatFails < 2) return;
        _heartbeatFails = 0;
        MarkDown();
    }
}
