using System.Diagnostics;
using System.Text.Json;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace DeckSecoSeco;

internal sealed class MainForm : Form
{
    // Flags do Chromium: não frear em segundo plano + cache mínimo.
    private const string BrowserArgs =
        "--disable-background-timer-throttling " +
        "--disable-renderer-backgrounding " +
        "--disable-backgrounding-occluded-windows " +
        "--disable-ipc-flooding-protection " +
        "--disable-features=CalculateNativeWinOcclusion,IntensiveWakeUpThrottling,Translate,OptimizationHints,MediaRouter,BackForwardCache " +
        "--aggressive-cache-discard " +
        "--media-cache-size=1 " +
        "--disk-cache-size=10485760 " +
        "--disable-background-networking " +
        "--disable-component-update " +
        "--disable-domain-reliability " +
        "--disable-sync " +
        "--disable-breakpad " +
        "--no-pings";

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    /// <summary>Números de uma conta que só o painel usa.</summary>
    private sealed class PaneStats
    {
        public DateTime? OnlineSince;
        public readonly List<DateTime> Drops = new();
    }

    /// <summary>Um jogo aberto: o perfil salvo + as contas (painéis) dele.</summary>
    private sealed class GameRuntime
    {
        public GameRuntime(GameProfile profile) => Profile = profile;
        public GameProfile Profile { get; }
        public List<AccountPane> Panes { get; } = new();
    }

    private readonly AppSettings _cfg = AppSettings.Load();
    private readonly SessionState _session = SessionState.Load();

    private readonly List<GameRuntime> _games = new();
    private readonly Dictionary<AccountPane, PaneStats> _paneStats = new();
    private readonly List<(GameRuntime Game, int Index)> _dashMap = new();
    private readonly Dictionary<string, (DateTime Stamp, Bitmap Image)> _photoCache = new();
    private readonly AccountTile[] _tiles = new AccountTile[GameProfile.MaxAccounts];

    private readonly Panel _topBar = new();
    private readonly NavSidebar _nav = new();
    private readonly Panel _stage = new();
    private readonly StatsBar _stats = new();
    private readonly ToolTip _tip = new();
    private int _dividerX;

    private readonly DashboardPanel _dash = new();
    private readonly ResourceMonitor _monitor = new();
    private readonly System.Windows.Forms.Timer _dashTimer = new() { Interval = 2000 };
    private readonly List<ActivityEntry> _activity = new();
    private bool _dashboardOn;
    private bool _rightClickReady;

    // ---- farming (pontos do canal da Twitch)
    private readonly FarmEngine _farm;
    private readonly FarmPanel _farmPanel = new();
    private GameRuntime? _farmRuntime;
    private bool _farmOn, _farmPlayers, _farmBusy, _farmLoginMode;
    private string _farmLogin = "";
    private int _farmTicks;

    private readonly ChipButton _btnPanel;
    private readonly ChipButton _btnGrid;
    private readonly ChipButton _btnLayout;
    private readonly ChipButton _btnMain;
    private readonly ChipButton _btnFull;
    private readonly ChipButton _btnAll;
    private readonly ChipButton _btnSettings;

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 5000 };
    private readonly NotifyIcon _tray = new();
    private readonly Icon _appIcon;
    private readonly IntPtr _iconHandle;

    private CoreWebView2Environment? _env;
    private LayoutMode _prevMulti = LayoutMode.Grid;
    private bool _full, _afk, _ticking, _recovering, _closing;
    private int _tickCount;
    private DateTime _lastTrim = DateTime.UtcNow;
    private FormWindowState _stateBeforeFull = FormWindowState.Normal;

    // O jogo selecionado e as contas dele.
    private GameRuntime ActiveGame => _games.First(g => g.Profile.Id == _cfg.ActiveGame);
    private List<AccountPane> Panes => ActiveGame.Panes;
    private IEnumerable<AccountPane> AllPanes => _games.SelectMany(g => g.Panes);
    private IEnumerable<AccountPane> EveryPane => AllPanes.Concat(_farmRuntime?.Panes ?? Enumerable.Empty<AccountPane>());

    private int ActiveIdx
    {
        get => ActiveGame.Profile.ActiveIndex;
        set => ActiveGame.Profile.ActiveIndex = value;
    }

    public MainForm()
    {
        _cfg.Normalize();
        if (_cfg.Layout != LayoutMode.Single) _prevMulti = _cfg.Layout;

        Text = string.Empty; // Oculta o nome na barra de título.
        ShowIcon = false; // Remove o ícone à esquerda da barra; o ícone da bandeja continua disponível.
        BackColor = Theme.Bg;
        ForeColor = Theme.Fg;
        Font = Theme.Ui;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(this.Px(960), this.Px(580));
        Size = new Size(this.Px(1320), this.Px(780));

        (_appIcon, _iconHandle) = CreateIcon();
        Icon = _appIcon;

        // ---- estrutura: Fill primeiro, depois Left e Top (ordem de encaixe do WinForms)
        _stage.Dock = DockStyle.Fill;
        _stage.BackColor = Theme.Bg;

        _nav.Dock = DockStyle.Left;
        _nav.Width = this.Px(216);

        _topBar.Dock = DockStyle.Top;
        _topBar.Height = this.Px(58);
        _topBar.BackColor = Theme.Bar;
        _topBar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1);
            if (_dividerX > 0)
                e.Graphics.DrawLine(pen, _dividerX, this.Px(17), _dividerX, _topBar.Height - this.Px(17));
        };

        Controls.Add(_stage);
        Controls.Add(_nav);
        Controls.Add(_topBar);
        Theme.StyleToolTip(_tip);

        _dash.Dock = DockStyle.Fill;
        _dash.Visible = false;
        _dash.SetPhotoProvider(PhotoForDash);
        _dash.AccountClicked += OnDashAccountClicked;
        _dash.ToggleClicked += OnDashToggle;
        _stage.Controls.Add(_dash);

        _farmPanel.Dock = DockStyle.Fill;
        _farmPanel.Visible = false;
        _farmPanel.Clicked += OnFarmClicked;
        _stage.Controls.Add(_farmPanel);
        _dashTimer.Tick += (_, _) => { _monitor.Sample(); RefreshDashboard(); };

        // ---- botões da direita
        _btnGrid = MakeChip("Grade", IconKind.Grid, ToggleGrid);
        _btnLayout = MakeChip(LayoutLabel(_cfg.Layout), IconKind.None, ShowLayoutMenu);
        _btnLayout.Chevron = true;
        _btnMain = MakeChip("Principal", IconKind.Main, ToggleMain);
        _btnPanel = MakeChip("Painel", IconKind.Home, ToggleDashboard);
        _btnFull = MakeChip("Tela cheia", IconKind.Full, ToggleFullscreen, ChipStyle.Ghost);
        _btnAll = MakeChip("Todas", IconKind.Refresh, ReloadAll, ChipStyle.Ghost);
        _btnSettings = MakeChip("Ajustes", IconKind.Settings, OpenSettings, ChipStyle.Ghost);
        _topBar.Controls.Add(_stats);

        // ---- quadrados das contas (no máximo 8; o menu mostra os do jogo selecionado)
        for (int i = 0; i < _tiles.Length; i++)
        {
            int idx = i;
            var tile = new AccountTile
            {
                Index = idx,
                Label = $"C{idx + 1}",
                BaseColor = Theme.Accounts[idx % Theme.Accounts.Length]
            };
            tile.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) SelectAccount(idx);
                else if (e.Button == MouseButtons.Right) ShowTileMenu(tile, idx, e.Location);
            };
            _tiles[idx] = tile;
        }
        _nav.AttachTiles(_tiles);
        _nav.HomeClicked += ToggleDashboard;
        _nav.AddClicked += AddGame;
        _nav.GameClicked += SelectGame;
        _nav.GameRightClicked += ShowGameMenu;
        _nav.BlankRightClicked += () => { if (_cfg.RightClickPanel) ToggleDashboard(); };
        _nav.FarmClicked += ToggleFarm;

        // ---- jogos e contas
        foreach (var profile in _cfg.Games) CreateRuntime(profile);

        // ---- farming: 2 players que dividem o mesmo login da Twitch
        _farm = new FarmEngine(_cfg.Farm);
        var farmProfile = new GameProfile
        {
            Id = "twitchfarm",
            Name = "Twitch",
            Url = "about:blank",
            Accounts = 2,
            SharedProfile = "DeckSecoSeco_twitch",
            Farming = true
        };
        farmProfile.EnsureSlots();
        _farmRuntime = new GameRuntime(farmProfile);
        for (int i = 0; i < 2; i++) AddPane(_farmRuntime, i, farm: true);

        // ---- bandeja (modo AFK)
        var trayMenu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkColors()) };
        trayMenu.Items.Add("Abrir Deck SecoSeco", null, (_, _) => ExitAfk());
        trayMenu.Items.Add("Sair", null, (_, _) => Close());
        _tray.Icon = _appIcon;
        _tray.Text = "Deck SecoSeco — AFK";
        _tray.ContextMenuStrip = trayMenu;
        _tray.Visible = false;
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ExitAfk(); };

        _timer.Tick += OnTick;
        _topBar.Resize += (_, _) => LayoutTopBar();
        _stage.Resize += (_, _) => ApplyLayout();
        Shown += (_, _) => Theme.ApplyDarkTitleBar(this);
        Shown += async (_, _) => await StartAsync();
        FormClosing += OnFormClosing;

        UpdateChips();
        LayoutTopBar();
        BindTiles();
        RefreshNav();
        RefreshStats();

        HookRightClick(this);
        _rightClickReady = true;
        AddActivity("Deck SecoSeco iniciado", Theme.Accent);
    }

    // ====================================================================== criação de UI

    private ChipButton MakeChip(string text, IconKind icon, Action onClick, ChipStyle style = ChipStyle.Outline)
    {
        var chip = new ChipButton { Text = text, Icon = icon, Style = style, BackColor = Theme.Bar };
        chip.Click += (_, _) => onClick();
        _topBar.Controls.Add(chip);
        return chip;
    }

    private static (Icon, IntPtr) CreateIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            Icons.DrawBrandMark(g, new RectangleF(1, 1, 30, 30));
        }
        IntPtr handle = bmp.GetHicon();
        return (Icon.FromHandle(handle), handle);
    }

    private void LayoutTopBar()
    {
        int h = this.Px(32);
        int y = Math.Max(0, (_topBar.Height - h) / 2);
        int gap = this.Px(8);
        int right = _topBar.Width - this.Px(16);

        // largura do seletor = a do texto mais largo
        int layoutW = Math.Max(_btnLayout.WidthFor(LayoutLabel(LayoutMode.Single)),
            Math.Max(_btnLayout.WidthFor(LayoutLabel(LayoutMode.Grid)), _btnLayout.WidthFor(LayoutLabel(LayoutMode.Main))));
        _btnLayout.Text = LayoutLabel(_cfg.Layout);
        _btnLayout.Width = layoutW;

        // grupo de ações (direita)
        foreach (var chip in new[] { _btnSettings, _btnAll, _btnFull })
        {
            chip.Fit();
            chip.Height = h;
            chip.Top = y;
            chip.Left = right - chip.Width;
            right = chip.Left - this.Px(4);
        }

        // divisor entre os grupos
        right -= this.Px(8);
        _dividerX = right;
        right -= this.Px(12);

        // grupo de visualização
        foreach (var chip in new[] { _btnMain, _btnLayout, _btnGrid, _btnPanel })
        {
            if (chip != _btnLayout) chip.Fit();
            chip.Height = h;
            chip.Top = y;
            chip.Left = right - chip.Width;
            right = chip.Left - gap;
        }

        _stats.SetBounds(this.Px(16), 0, Math.Max(50, right - this.Px(16)), _topBar.Height);
        _topBar.Invalidate();
    }

    private static string LayoutLabel(LayoutMode m) => m switch
    {
        LayoutMode.Grid => "Todas em grade",
        LayoutMode.Main => "Principal + demais",
        _ => "1 tela (uma conta)"
    };

    // ---------------------------------------------------------------- foto do quadrado (botão direito)

    private void ShowTileMenu(AccountTile tile, int index, Point at)
    {
        var profile = ActiveGame.Profile;
        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColors()),
            BackColor = Theme.Surface,
            ForeColor = Theme.Fg,
            Font = Theme.Ui,
            ShowImageMargin = false
        };

        var choose = new ToolStripMenuItem($"Escolher foto da {profile.NameOf(index)}…")
        {
            ForeColor = Theme.Fg,
            BackColor = Theme.Surface
        };
        choose.Click += (_, _) => ChooseTileImage(index);
        menu.Items.Add(choose);

        if (!string.IsNullOrWhiteSpace(profile.ImageOf(index)))
        {
            var remove = new ToolStripMenuItem("Remover foto")
            {
                ForeColor = Theme.Fg,
                BackColor = Theme.Surface
            };
            remove.Click += (_, _) => RemoveTileImage(index);
            menu.Items.Add(remove);
        }

        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(tile, at);
    }

    private void ChooseTileImage(int index)
    {
        var profile = ActiveGame.Profile;
        using var dialog = new OpenFileDialog
        {
            Title = $"Foto da {profile.NameOf(index)}",
            Filter = "Imagens (JPG, PNG)|*.jpg;*.jpeg;*.png|Todos os arquivos|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            string ext = Path.GetExtension(dialog.FileName).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif"))
                throw new InvalidOperationException("Formato não suportado. Use JPG ou PNG.");

            using (var probe = Image.FromFile(dialog.FileName)) { } // garante que é uma imagem válida

            string folder = Path.Combine(AppContext.BaseDirectory, "AccountImages");
            Directory.CreateDirectory(folder);
            string dest = Path.Combine(folder, $"{profile.Id}-account{index + 1}{ext}");

            if (!SamePath(dialog.FileName, dest)) File.Copy(dialog.FileName, dest, true);

            string old = profile.ImageOf(index);
            if (!string.IsNullOrWhiteSpace(old) && !SamePath(old, dest)) TryDeleteManagedImage(old);

            profile.Images[index] = dest;
            _cfg.Save();
            LoadAccountTileImage(_tiles[index], index);
            _dash.Invalidate();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Não foi possível usar essa imagem: " + ex.Message,
                "Foto da conta", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void RemoveTileImage(int index)
    {
        var profile = ActiveGame.Profile;
        TryDeleteManagedImage(profile.ImageOf(index));
        profile.Images[index] = "";
        _cfg.Save();
        _tiles[index].TileImage = null;
        _dash.Invalidate();
    }

    private static bool SamePath(string a, string b)
        => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Só apaga cópias dentro da pasta AccountImages, nunca o arquivo original do usuário.</summary>
    private static void TryDeleteManagedImage(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "AccountImages")) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(path);
            if (full.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && File.Exists(full)) File.Delete(full);
        }
        catch
        {
            // Arquivo em uso: ignora.
        }
    }

    private void LoadAccountTileImage(AccountTile tile, int index)
    {
        string path = ActiveGame.Profile.ImageOf(index);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { tile.TileImage = null; return; }
        try
        {
            using var source = Image.FromFile(path);
            tile.TileImage = new Bitmap(source);
        }
        catch { tile.TileImage = null; }
    }

    /// <summary>Foto de uma conta para o painel (qualquer jogo), com cache para não reler o arquivo.</summary>
    private Image? PhotoForDash(int flatIndex)
    {
        if (flatIndex < 0 || flatIndex >= _dashMap.Count) return null;
        var (game, index) = _dashMap[flatIndex];
        string path = game.Profile.ImageOf(index);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;

        try
        {
            var stamp = File.GetLastWriteTimeUtc(path);
            if (_photoCache.TryGetValue(path, out var cached) && cached.Stamp == stamp) return cached.Image;

            using var source = Image.FromFile(path);
            var copy = new Bitmap(source);
            if (_photoCache.TryGetValue(path, out var old)) old.Image.Dispose();
            _photoCache[path] = (stamp, copy);
            return copy;
        }
        catch
        {
            return null;
        }
    }

    // ====================================================================== atualização visual

    private void UpdateChips()
    {
        _btnGrid.Active = _cfg.Layout == LayoutMode.Grid;
        _btnMain.Active = _cfg.Layout == LayoutMode.Main;
        _btnFull.Active = _full;
        _btnLayout.Text = LayoutLabel(_cfg.Layout);
    }

    /// <summary>Atualiza os quadrados para o jogo selecionado (quantidade, foto, nome e cor).</summary>
    private void BindTiles()
    {
        var profile = ActiveGame.Profile;
        for (int i = 0; i < _tiles.Length; i++)
        {
            if (i >= profile.Accounts) continue;
            var tile = _tiles[i];
            tile.Label = $"C{i + 1}";
            tile.BaseColor = Theme.Accounts[i % Theme.Accounts.Length];
            LoadAccountTileImage(tile, i);
            tile.Invalidate();
        }
        UpdateTiles();
        _nav.Relayout();
    }

    private void UpdateTiles()
    {
        var panes = Panes;
        for (int i = 0; i < _tiles.Length && i < panes.Count; i++)
        {
            _tiles[i].Selected = i == ActiveIdx;
            _tiles[i].State = panes[i].State;
            _tip.SetToolTip(_tiles[i], ActiveGame.Profile.NameOf(i));
        }
    }

    private static int StableIndex(string text)
    {
        int h = 7;
        foreach (char c in text) h = h * 31 + c;
        return h & 0x7fffffff;
    }

    private void RefreshNav()
    {
        var items = _games.Select(g => new NavGame(
            g.Profile.Id, g.Profile.Name,
            g.Panes.Count(p => p.State == PaneState.Online), g.Panes.Count,
            Theme.Accounts[StableIndex(g.Profile.Id) % Theme.Accounts.Length],
            g.Profile.Id == _cfg.ActiveGame)).ToList();
        _nav.SetModel(items, _dashboardOn, Panes.Count, BuildNavFarm());
    }

    private void RefreshStats()
    {
        int online = AllPanes.Count(p => p.State == PaneState.Online);
        int total = AllPanes.Count();
        int drops = _session.DropsUtc.Count(d => d > DateTime.UtcNow.AddHours(-24));

        Color dot = online == total ? Theme.Ok : online == 0 ? Theme.Bad : Theme.Warn;

        _stats.Set(new List<StatPill>
        {
            new(dot, IconKind.None, $"{online}/{total}", "online", Theme.Fg),
            new(null, IconKind.Clock, SessionText(), "sessão", Theme.Fg),
            new(null, IconKind.Pulse, drops.ToString(), "quedas recuperadas · 24h", Theme.Fg)
        });
    }

    // ====================================================================== layouts

    private void ApplyLayout()
    {
        var r = _stage.ClientRectangle;
        if (r.Width < 20 || r.Height < 20 || _games.Count == 0) return;

        var shown = new HashSet<AccountPane>();
        bool farmView = _farmOn && _farmPlayers;
        var panes = farmView
            ? _farmRuntime!.Panes.Take(Math.Clamp(_cfg.Farm.Slots, 1, 2)).ToList()
            : Panes;
        int n = panes.Count;

        if (!_dashboardOn && (!_farmOn || farmView) && n > 0)
        {
            int a = farmView ? 0 : Math.Clamp(ActiveIdx, 0, n - 1);
            int half = this.Px(6) / 2;          // metade do espaço entre as contas
            var mode = farmView ? (n == 1 ? LayoutMode.Single : LayoutMode.Grid) : n == 1 ? LayoutMode.Single : _cfg.Layout;
            _stage.SuspendLayout();

            switch (mode)
            {
                case LayoutMode.Single:
                    panes[a].Bounds = r;
                    shown.Add(panes[a]);
                    break;

                case LayoutMode.Grid:
                {
                    int cols = n <= 4 ? 2 : n <= 9 ? 3 : 4;
                    int rows = (n + cols - 1) / cols;
                    var area = Rectangle.Inflate(r, -half, -half);
                    int cellH = area.Height / rows;
                    for (int row = 0; row < rows; row++)
                    {
                        int inRow = Math.Min(cols, n - row * cols);
                        int cellW = area.Width / inRow;
                        for (int c = 0; c < inRow; c++)
                        {
                            int i = row * cols + c;
                            var cell = new Rectangle(
                                area.X + c * cellW, area.Y + row * cellH,
                                c == inRow - 1 ? area.Width - c * cellW : cellW,
                                row == rows - 1 ? area.Height - row * cellH : cellH);
                            panes[i].Bounds = Rectangle.Inflate(cell, -half, -half);
                            shown.Add(panes[i]);
                        }
                    }
                    break;
                }

                case LayoutMode.Main:
                {
                    var area = Rectangle.Inflate(r, -half, -half);
                    int mainW = (int)(area.Width * 0.7);
                    panes[a].Bounds = Rectangle.Inflate(new Rectangle(area.X, area.Y, mainW, area.Height), -half, -half);
                    shown.Add(panes[a]);

                    int side = n - 1, sideH = area.Height / side, k = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (i == a) continue;
                        int hh = k == side - 1 ? area.Height - k * sideH : sideH;
                        var cell = new Rectangle(area.X + mainW, area.Y + k * sideH, area.Width - mainW, hh);
                        panes[i].Bounds = Rectangle.Inflate(cell, -half, -half);
                        shown.Add(panes[i]);
                        k++;
                    }
                    break;
                }
            }

            for (int i = 0; i < n; i++)
                panes[i].SetHighlight(mode != LayoutMode.Single && i == a);

            _stage.ResumeLayout(true);
        }

        // Só mexe na visibilidade de quem mudou (evita piscar ao redimensionar).
        foreach (var pane in EveryPane)
        {
            bool want = shown.Contains(pane);
            if (pane.Visible != want) pane.Visible = want;
        }
    }

    private void SetLayout(LayoutMode mode)
    {
        if (mode != LayoutMode.Single) _prevMulti = mode;
        _cfg.Layout = mode;
        LeaveDashboard(false);
        ApplyLayout();
        UpdateChips();
        UpdateTiles();
        RefreshNav();
        _cfg.Save();
    }

    private void ToggleGrid() => SetLayout(_cfg.Layout == LayoutMode.Grid ? LayoutMode.Single : LayoutMode.Grid);
    private void ToggleMain() => SetLayout(_cfg.Layout == LayoutMode.Main ? LayoutMode.Single : LayoutMode.Main);

    private void ShowLayoutMenu()
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColors()),
            BackColor = Theme.Surface,
            ForeColor = Theme.Fg,
            Font = Theme.Ui,
            ShowImageMargin = false
        };

        foreach (var mode in new[] { LayoutMode.Single, LayoutMode.Grid, LayoutMode.Main })
        {
            var m = mode;
            var item = new ToolStripMenuItem(LayoutLabel(m))
            {
                Checked = _cfg.Layout == m,
                ForeColor = Theme.Fg,
                BackColor = Theme.Surface
            };
            item.Click += (_, _) => SetLayout(m);
            menu.Items.Add(item);
        }

        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(_btnLayout, new Point(0, _btnLayout.Height + 4));
    }

    private void SelectAccount(int index)
    {
        if (index < 0 || index >= Panes.Count) return;
        ActiveIdx = index;
        if (_cfg.Layout == LayoutMode.Grid) _cfg.Layout = LayoutMode.Single; // clicou no quadrado = abrir essa conta
        LeaveDashboard(false);
        ApplyLayout();
        UpdateChips();
        UpdateTiles();
        RefreshNav();
        _cfg.Save();
    }

    private void OnPaneFocusClicked(AccountPane pane)
    {
        if (_cfg.Layout == LayoutMode.Single)
        {
            SetLayout(_prevMulti);
        }
        else
        {
            ActiveIdx = pane.Index;
            SetLayout(LayoutMode.Single);
        }
    }

    // ====================================================================== jogos (menu "Meus jogos")

    private GameRuntime CreateRuntime(GameProfile profile)
    {
        var runtime = new GameRuntime(profile);
        _games.Add(runtime);
        for (int i = 0; i < profile.Accounts; i++) AddPane(runtime, i);
        return runtime;
    }

    private AccountPane AddPane(GameRuntime runtime, int index, bool farm = false)
    {
        var pane = new AccountPane(runtime.Profile, index, _cfg);
        if (farm)
        {
            pane.StateChanged += _ => RefreshFarmUi();
            pane.TwitchMessage += OnTwitchMessage;
            pane.KeyMessage += HandleKey;
            pane.BrowserDied += p => { _ = RecoverBrowserAsync(); };
        }
        else
        {
            pane.StateChanged += OnPaneStateChanged;
            pane.Recovered += OnPaneRecovered;
            pane.BrowserDied += p => { _ = RecoverBrowserAsync(); };
            pane.FocusClicked += OnPaneFocusClicked;
            pane.KeyMessage += HandleKey;
        }
        pane.Visible = false;

        runtime.Panes.Add(pane);
        _paneStats[pane] = new PaneStats();
        _stage.Controls.Add(pane);

        if (_rightClickReady)
        {
            pane.MouseUp += OnRightClickToggle;
            HookRightClick(pane);
        }
        return pane;
    }

    private void RemovePane(GameRuntime runtime, AccountPane pane)
    {
        runtime.Panes.Remove(pane);
        _paneStats.Remove(pane);
        _stage.Controls.Remove(pane);
        pane.Dispose();
    }

    private async Task InitRuntimeAsync(GameRuntime runtime)
    {
        if (_env is null) return;
        foreach (var pane in runtime.Panes.ToList())
        {
            try { await pane.InitAsync(_env); }
            catch (Exception ex) { Debug.WriteLine(ex); pane.MarkDown(); }
        }
    }

    private void SelectGame(string id)
    {
        if (_games.All(g => g.Profile.Id != id)) return;
        _cfg.ActiveGame = id;
        LeaveDashboard(false);
        BindTiles();
        ApplyLayout();
        UpdateChips();
        RefreshNav();
        _cfg.Save();
    }

    private string UniqueId(string name)
    {
        string slug = new string(name.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
        if (slug.Length == 0) slug = "jogo";
        if (slug.Length > 18) slug = slug[..18];

        string id = slug;
        int n = 2;
        while (_games.Any(g => g.Profile.Id == id)) id = slug + n++;
        return id;
    }

    private async void AddGame()
    {
        var draft = new GameProfile { Id = "novo", Name = "Novo jogo", Url = "https://", Accounts = 2 };
        draft.EnsureSlots();

        using var dialog = new GameEditorForm(draft, isNew: true, canRemove: false);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var profile = dialog.Result;
        profile.Id = UniqueId(profile.Name);
        profile.Normalize();
        _cfg.Games.Add(profile);
        _cfg.ActiveGame = profile.Id;
        _cfg.Save();

        var runtime = CreateRuntime(profile);
        AddActivity($"Jogo \"{profile.Name}\" adicionado", Theme.Accent);
        SelectGame(profile.Id);
        await InitRuntimeAsync(runtime);
        RefreshStats();
    }

    private void ShowGameMenu(string id, Point screenPoint)
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColors()),
            BackColor = Theme.Surface,
            ForeColor = Theme.Fg,
            Font = Theme.Ui,
            ShowImageMargin = false
        };

        var edit = new ToolStripMenuItem("Editar jogo…") { ForeColor = Theme.Fg, BackColor = Theme.Surface };
        edit.Click += (_, _) => EditGame(id);
        menu.Items.Add(edit);

        if (_games.Count > 1)
        {
            var remove = new ToolStripMenuItem("Remover jogo") { ForeColor = Theme.Fg, BackColor = Theme.Surface };
            remove.Click += (_, _) => RemoveGame(id);
            menu.Items.Add(remove);
        }

        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(screenPoint);
    }

    private async void EditGame(string id)
    {
        var runtime = _games.FirstOrDefault(g => g.Profile.Id == id);
        if (runtime is null) return;

        using var dialog = new GameEditorForm(runtime.Profile.Clone(), isNew: false, canRemove: _games.Count > 1);
        var result = dialog.ShowDialog(this);
        if (result == DialogResult.Abort)
        {
            RemoveGame(id);
            return;
        }
        if (result != DialogResult.OK) return;

        await ApplyGameEditAsync(runtime, dialog.Result);
    }

    private async Task ApplyGameEditAsync(GameRuntime runtime, GameProfile edited)
    {
        var profile = runtime.Profile;
        bool urlChanged = !string.Equals(profile.Url, edited.Url, StringComparison.Ordinal);

        profile.Name = edited.Name;
        profile.Url = edited.Url;
        profile.Names = edited.Names;
        profile.Accounts = edited.Accounts;
        profile.Normalize();                         // mantém o Id e as fotos

        // contas a mais ou a menos
        while (runtime.Panes.Count > profile.Accounts) RemovePane(runtime, runtime.Panes[^1]);
        var created = new List<AccountPane>();
        while (runtime.Panes.Count < profile.Accounts) created.Add(AddPane(runtime, runtime.Panes.Count));

        foreach (var pane in runtime.Panes)
        {
            pane.RefreshName();
            if (urlChanged && !created.Contains(pane)) pane.NavigateToConfiguredUrl();
        }

        _cfg.Save();
        BindTiles();
        ApplyLayout();
        RefreshNav();
        RefreshStats();
        RefreshDashboard();
        AddActivity($"Jogo \"{profile.Name}\" atualizado", Theme.Accent);

        if (_env is not null)
        {
            foreach (var pane in created)
            {
                try { await pane.InitAsync(_env); }
                catch (Exception ex) { Debug.WriteLine(ex); pane.MarkDown(); }
            }
        }
    }

    private void RemoveGame(string id)
    {
        var runtime = _games.FirstOrDefault(g => g.Profile.Id == id);
        if (runtime is null || _games.Count <= 1) return;

        var answer = MessageBox.Show(this,
            $"Remover \"{runtime.Profile.Name}\"?\n\nAs contas dele serão fechadas. Os logins continuam guardados na pasta do programa (WebView2Data).",
            "Remover jogo", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;

        bool wasActive = runtime.Profile.Id == _cfg.ActiveGame;
        foreach (var pane in runtime.Panes.ToList()) RemovePane(runtime, pane);
        _games.Remove(runtime);
        _cfg.Games.Remove(runtime.Profile);
        if (wasActive) _cfg.ActiveGame = _games[0].Profile.Id;
        _cfg.Save();

        AddActivity($"Jogo \"{runtime.Profile.Name}\" removido", Theme.Warn);
        BindTiles();
        ApplyLayout();
        UpdateChips();
        RefreshNav();
        RefreshStats();
        RefreshDashboard();
    }

    // ====================================================================== tela cheia / AFK

    private void ToggleFullscreen()
    {
        if (!_full)
        {
            _stateBeforeFull = WindowState;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Normal;
            WindowState = FormWindowState.Maximized;
            _full = true;
        }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            WindowState = _stateBeforeFull;
            _full = false;
        }
        UpdateChips();
    }

    private void EnterAfk()
    {
        if (_afk) return;
        _afk = true;
        _dashTimer.Stop();
        _tray.Visible = true;
        _tray.ShowBalloonTip(2500, "Deck SecoSeco", "Modo AFK ativo. Clique no ícone para reabrir.", ToolTipIcon.Info);
        Hide(); // janela oculta = nada é renderizado
        ProcessTuner.SetPriority(ProcessPriorityClass.Idle);
        _ = Task.Run(() => ProcessTuner.TrimMemory());
    }

    private void ExitAfk()
    {
        if (!_afk) return;
        _afk = false;
        _tray.Visible = false;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        ApplyPriority();
        ApplyLayout();
        RefreshStats();
        if (_dashboardOn) _dashTimer.Start();
    }

    // ====================================================================== atalhos

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        string? key = keyData switch
        {
            Keys.F4 or (Keys.Alt | Keys.G) => "grid",
            Keys.F11 => "full",
            Keys.Escape when _full => "full",
            Keys.Alt | Keys.A => "afk",
            Keys.Alt | Keys.M => "mute",
            Keys.Alt | Keys.P => "panel",
            Keys.Alt | Keys.D1 => "tab:1",
            Keys.Alt | Keys.D2 => "tab:2",
            Keys.Alt | Keys.D3 => "tab:3",
            Keys.Alt | Keys.D4 => "tab:4",
            Keys.Alt | Keys.D5 => "tab:5",
            Keys.Alt | Keys.D6 => "tab:6",
            Keys.Alt | Keys.D7 => "tab:7",
            Keys.Alt | Keys.D8 => "tab:8",
            _ => null
        };

        if (key is not null)
        {
            HandleKey("key:" + key);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void HandleKey(string message)
    {
        string key = message.StartsWith("key:", StringComparison.Ordinal) ? message[4..] : message;
        if (key.StartsWith("tab:", StringComparison.Ordinal) && int.TryParse(key[4..], out int n) && n >= 1 && n <= Panes.Count)
        {
            SelectAccount(n - 1);
            return;
        }

        switch (key)
        {
            case "grid": ToggleGrid(); break;
            case "full": ToggleFullscreen(); break;
            case "afk": EnterAfk(); break;
            case "panel": ToggleDashboard(); break;
            case "mute":
                _cfg.Muted = !_cfg.Muted;
                foreach (var p in EveryPane) p.SetMuted(_cfg.Muted);
                _cfg.Save();
                break;
        }
    }

    // ====================================================================== ações

    private void ReloadAll()
    {
        foreach (var p in Panes) p.Reload();
    }

    private async void OpenSettings()
    {
        var before = (_cfg.KeepAlive, _cfg.NoSprites, _cfg.LoadHunt, _cfg.RightClickPanel);

        using var dialog = new SettingsForm(_cfg, () => _ = Task.Run(() => ProcessTuner.TrimMemory()));
        var result = dialog.ShowDialog(this);

        if (result == DialogResult.OK)
        {
            _cfg.Save();
            bool needReload = before != (_cfg.KeepAlive, _cfg.NoSprites, _cfg.LoadHunt, _cfg.RightClickPanel);
            await ApplyAllSettingsAsync(needReload);
        }
        else if (result == DialogResult.Abort)
        {
            EnterAfk(); // botão "Modo AFK" dentro dos Ajustes
        }
    }

    private async Task ApplyAllSettingsAsync(bool reload)
    {
        foreach (var p in EveryPane.ToList())
        {
            if (!p.Game.Farming) p.RefreshName();
            await p.SyncHuntAsync();
            p.ApplySettings();
            await p.InstallBootScriptAsync();
            if (reload && !p.Game.Farming) p.NavigateToConfiguredUrl();
        }
        ApplyPriority();
        UpdateTiles();
        RefreshDashboard();
    }

    private void ApplyPriority()
        => ProcessTuner.SetPriority(ProcessTuner.ToPriority(_cfg.CpuPriority));

    private void OnPaneRecovered(AccountPane pane)
    {
        _session.DropsUtc.Add(DateTime.UtcNow);
        if (_paneStats.TryGetValue(pane, out var stats)) stats.Drops.Add(DateTime.UtcNow);
        _session.Save();
        AddActivity($"{pane.Game.NameOf(pane.Index)} recuperada", Theme.Ok);
        if (!_afk) RefreshStats();
        RefreshDashboard();
    }

    // ====================================================================== painel inicial (modo leve)

    private void ShowDashboard()
    {
        if (_dashboardOn) return;
        LeaveOverlays(false);
        _dashboardOn = true;
        foreach (var pane in EveryPane) pane.Visible = false;   // contas ocultas = sem renderizar = modo leve
        _dash.Visible = true;
        _dash.BringToFront();
        _btnPanel.Active = true;
        _ = Task.Run(() => ProcessTuner.TrimMemory());
        _monitor.Sample();                                      // primeira leitura: referência para a CPU
        RefreshDashboard();
        RefreshNav();
        if (!_afk) _dashTimer.Start();
    }

    private void HideDashboard() => LeaveOverlays(true);

    private void LeaveDashboard(bool applyLayout) => LeaveOverlays(applyLayout);

    /// <summary>Sai do painel inicial e da tela do Farming e volta a mostrar as contas do jogo.</summary>
    private void LeaveOverlays(bool applyLayout)
    {
        if (!_dashboardOn && !_farmOn) return;
        _dashboardOn = false;
        _farmOn = false;
        _farmPlayers = false;
        if (_farmLoginMode) EndFarmLogin();
        _dashTimer.Stop();
        _dash.Visible = false;
        _farmPanel.Visible = false;
        _btnPanel.Active = false;
        if (applyLayout) ApplyLayout();
        RefreshNav();
    }

    private void ToggleDashboard()
    {
        if (_dashboardOn || _farmOn) HideDashboard();
        else ShowDashboard();
    }

    /// <summary>Clique no cartão de uma conta do painel: abre o jogo e a conta dela.</summary>
    private void OnDashAccountClicked(int flatIndex)
    {
        if (flatIndex < 0 || flatIndex >= _dashMap.Count) return;
        var (game, index) = _dashMap[flatIndex];
        _cfg.ActiveGame = game.Profile.Id;
        BindTiles();
        SelectAccount(index);
    }

    private void OnDashToggle(string which)
    {
        switch (which)
        {
            case "mute":
                _cfg.Muted = !_cfg.Muted;
                foreach (var p in EveryPane) p.SetMuted(_cfg.Muted);
                break;
            case "recover":
                _cfg.AutoRecover = !_cfg.AutoRecover;
                break;
        }
        _cfg.Save();
        RefreshDashboard();
    }

    private void OnPaneStateChanged(AccountPane pane)
    {
        if (_paneStats.TryGetValue(pane, out var stats))
        {
            if (pane.State == PaneState.Online)
            {
                stats.OnlineSince ??= DateTime.UtcNow;
            }
            else
            {
                if (pane.State == PaneState.Down) AddActivity($"{pane.Game.NameOf(pane.Index)} caiu", Theme.Bad);
                stats.OnlineSince = null;
            }
        }

        if (_games.Count > 0)
        {
            UpdateTiles();
            RefreshNav();
            if (!_afk) RefreshStats();
            RefreshDashboard();
        }
    }

    private void AddActivity(string text, Color color)
    {
        _activity.Insert(0, new ActivityEntry(DateTime.UtcNow, text, color));
        if (_activity.Count > 40) _activity.RemoveAt(_activity.Count - 1);
    }

    private string SessionText()
    {
        var elapsed = DateTime.UtcNow - _session.SessionStartUtc;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        return $"{(int)elapsed.TotalHours}h{elapsed.Minutes:00}";
    }

    private static string FormatDuration(TimeSpan t)
    {
        if (t.TotalMinutes < 1) return "<1 min";
        if (t.TotalHours < 1) return $"{(int)t.TotalMinutes} min";
        return $"{(int)t.TotalHours}h{t.Minutes:00}";
    }

    private void RefreshDashboard()
    {
        if (!_dashboardOn || _closing) return;

        var now = DateTime.UtcNow;
        var cutoff = now.AddHours(-24);
        bool several = _games.Count > 1;

        var accounts = new List<AccountInfo>();
        _dashMap.Clear();
        foreach (var game in _games)
        {
            for (int i = 0; i < game.Panes.Count; i++)
            {
                var pane = game.Panes[i];
                var stats = _paneStats[pane];
                var state = pane.State;
                string since = stats.OnlineSince is { } t ? FormatDuration(now - t) : "";
                string status = state switch
                {
                    PaneState.Online => since.Length > 0 ? $"Conectada · há {since}" : "Conectada",
                    PaneState.Down => "Reconectando…",
                    _ => "Carregando…"
                };

                accounts.Add(new AccountInfo(
                    game.Profile.NameOf(i), $"C{i + 1}", Theme.Accounts[i % Theme.Accounts.Length], state, status, since,
                    stats.Drops.Count(d => d > cutoff), several ? game.Profile.Name : ""));
                _dashMap.Add((game, i));
            }
        }

        _dash.SetData(new DashboardData
        {
            Online = accounts.Count(a => a.State == PaneState.Online),
            Total = accounts.Count,
            SessionText = SessionText(),
            Drops24h = _session.DropsUtc.Count(d => d > cutoff),
            HuntOn = _cfg.LoadHunt,
            Muted = _cfg.Muted,
            AutoRecover = _cfg.AutoRecover,
            Accounts = accounts,
            HasCpu = _monitor.HasCpu,
            Cpu = _monitor.Cpu,
            Cores = _monitor.Cores,
            AppBytes = _monitor.AppBytes,
            WebBytes = _monitor.WebBytes,
            TotalBytes = _monitor.TotalBytes,
            CpuHistory = _monitor.History.ToArray(),
            Activity = _activity.ToArray()
        });
    }

    /// <summary>
    /// Clique direito em qualquer lugar alterna o painel. Ficam de fora os quadrados (menu da foto)
    /// e o menu "Meus jogos" (menu do jogo), que tratam o clique direito sozinhos.
    /// </summary>
    private void HookRightClick(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c is AccountTile or NavSidebar) continue;
            c.MouseUp += OnRightClickToggle;
            HookRightClick(c);
        }
    }

    private void OnRightClickToggle(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right && _cfg.RightClickPanel) ToggleDashboard();
    }

    // ====================================================================== farming (pontos do canal da Twitch)

    private const int TickSeconds = 5;

    private void ToggleFarm()
    {
        if (_farmOn && !_farmPlayers) HideDashboard();     // clicar de novo volta ao jogo
        else ShowFarm(false);
    }

    private void ShowFarm(bool players)
    {
        if (!_farmOn) LeaveOverlays(false);
        if (!players && _farmLoginMode) EndFarmLogin();    // voltou para o painel: o farm pode retomar

        _farmOn = true;
        _farmPlayers = players;
        _farmPanel.Visible = !players;
        if (!players) _farmPanel.BringToFront();
        ApplyLayout();
        RefreshFarmUi();
    }

    private void EndFarmLogin()
    {
        _farmLoginMode = false;
        if (_farmRuntime is null) return;
        foreach (var pane in _farmRuntime.Panes) pane.SetLightMode(true);
    }

    /// <summary>Abre a página de login da Twitch no player 1 (o login fica salvo no perfil do programa).</summary>
    private void OpenTwitchLogin()
    {
        if (_farmRuntime is null) return;
        _farmLoginMode = true;
        foreach (var pane in _farmRuntime.Panes) pane.SetLightMode(false);   // o login usa imagens (captcha)
        _farmRuntime.Panes[0].SetTitle("Twitch (login)");
        _farmRuntime.Panes[0].NavigateTo("https://www.twitch.tv/login");
        ShowFarm(true);
    }

    private void ApplyFarmSlot(int slot, string? channel)
    {
        if (_farmRuntime is null || slot >= _farmRuntime.Panes.Count) return;
        var pane = _farmRuntime.Panes[slot];
        pane.SetTitle(channel ?? "Livre");
        pane.NavigateTo(channel is null ? "about:blank" : $"https://www.twitch.tv/{channel}");
        AddActivity(channel is null ? $"Farming: player {slot + 1} livre" : $"Farming: assistindo {channel}", Theme.Accent);
    }

    private async Task FarmTickAsync()
    {
        if (_farmBusy || _farmRuntime is null || _env is null || !_farmRuntime.Panes[0].Ready) return;
        _farmBusy = true;
        try
        {
            // A conta está vinculada? (cookies da Twitch no perfil do farming)
            _farmTicks++;
            if (_farmTicks % (_farmOn ? 2 : 12) == 1)
            {
                var first = _farmRuntime.Panes[0];
                string? token = await first.GetCookieAsync("https://www.twitch.tv", "auth-token");
                string? login = string.IsNullOrEmpty(token) ? null : await first.GetCookieAsync("https://www.twitch.tv", "login");
                _farmLogin = login ?? "";
            }

            bool active = _cfg.Farm.Enabled && _farmLogin.Length > 0 && !_farmLoginMode;

            if ((active || _farmOn) && _farm.NeedsLiveRefresh(DateTime.UtcNow))
                await _farm.RefreshLiveAsync();

            _farm.AddWatchedSeconds(TickSeconds, DateTime.UtcNow);
            foreach (var (slot, channel) in _farm.Plan(DateTime.UtcNow, active))
            {
                if (_farmLoginMode && slot == 0) continue;   // não derruba a página de login
                ApplyFarmSlot(slot, channel);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
        finally
        {
            _farmBusy = false;
            RefreshFarmUi();
        }
    }

    /// <summary>Estado que a página da Twitch informa: ao vivo, tocando e pontos do canal.</summary>
    private void OnTwitchMessage(AccountPane pane, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            bool live = root.TryGetProperty("live", out var l) && l.ValueKind == JsonValueKind.True;
            bool playing = root.TryGetProperty("playing", out var pl) && pl.ValueKind == JsonValueKind.True;
            string balance = root.TryGetProperty("balance", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
            _farm.OnPageStatus(pane.Index, live, playing, balance);
        }
        catch
        {
            // Mensagem inválida: ignora.
        }
    }

    private void OnFarmClicked(string id)
    {
        switch (id)
        {
            case "login": OpenTwitchLogin(); break;
            case "players": ShowFarm(!_farmPlayers); break;
            case "t:farm":
                _cfg.Farm.Enabled = !_cfg.Farm.Enabled;
                _cfg.Save();
                RefreshFarmUi();
                break;
            case "edit": EditFarm(); break;
            case "unpin": ClearPins(); break;
            case "t:fill":
                _cfg.Farm.FillWithOthers = !_cfg.Farm.FillWithOthers;
                _cfg.Save();
                RefreshFarmUi();
                _ = FarmTickAsync();
                break;
            default:
                if (id.StartsWith("c:", StringComparison.Ordinal)) TogglePin(id[2..]);
                break;
            case "check": _ = RefreshFarmNowAsync(); break;
        }
    }

    private async Task RefreshFarmNowAsync()
    {
        try { await _farm.RefreshLiveAsync(); }
        catch (Exception ex) { Debug.WriteLine(ex); }
        RefreshFarmUi();
    }

    private async void EditFarm()
    {
        using var dialog = new FarmEditorForm(_cfg.Farm.Clone());
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var edited = dialog.Result;
        _cfg.Farm.Slots = edited.Slots;
        _cfg.Farm.RotateMinutes = edited.RotateMinutes;
        _cfg.Farm.Channels = edited.Channels;
        _cfg.Farm.Normalize();
        _cfg.Save();

        _farm.Reload();
        await RefreshFarmNowAsync();
    }

    /// <summary>Clicar num canal escolhe ou solta. O limite é a quantidade de lives por vez (no máximo 2).</summary>
    private void TogglePin(string name)
    {
        var farm = _cfg.Farm;
        int max = Math.Clamp(farm.Slots, 1, 2);

        int existing = farm.Pinned.FindIndex(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
        {
            farm.Pinned.RemoveAt(existing);
            AddActivity($"Farming: {name} deixou de ser escolhida", Theme.Muted);
        }
        else
        {
            if (farm.Pinned.Count >= max)
            {
                string out0 = farm.Pinned[0];
                farm.Pinned.RemoveAt(0);
                AddActivity($"Farming: {out0} saiu das escolhidas", Theme.Muted);
            }
            farm.Pinned.Add(name);
            AddActivity($"Farming: {name} escolhida", Theme.Accent);
        }

        farm.Normalize();
        _cfg.Save();
        RefreshFarmUi();
        _ = FarmTickAsync();              // aplica na hora (se já estiver ocupado, o próximo ciclo aplica)
    }

    private void ClearPins()
    {
        if (_cfg.Farm.Pinned.Count == 0) return;
        _cfg.Farm.Pinned.Clear();
        _cfg.Save();
        AddActivity("Farming: modo automático", Theme.Muted);
        RefreshFarmUi();
        _ = FarmTickAsync();
    }

    private static string FormatWatched(int seconds)
        => seconds < 60 ? "" : seconds < 3600 ? $"{seconds / 60} min" : $"{seconds / 3600}h{seconds % 3600 / 60:00}";

    private NavFarm BuildNavFarm()
    {
        int watching = _farm.WatchingCount;
        string sub;
        Color color;
        if (!_cfg.Farm.Enabled) { sub = _farm.LiveCount > 0 ? $"{_farm.LiveCount} ao vivo" : "desligado"; color = Theme.Muted; }
        else if (_farmLogin.Length == 0) { sub = "entrar"; color = Theme.Warn; }
        else if (watching > 0) { sub = $"assistindo {watching}"; color = Theme.Ok; }
        else { sub = _cfg.Farm.Pinned.Count > 0 ? "escolhidas" : "aguardando"; color = Theme.Warn; }
        return new NavFarm(sub, color, _farmOn);
    }

    private void RefreshFarmUi()
    {
        if (_closing) return;
        RefreshNav();
        if (!_farmOn || _farmPlayers) return;

        var rows = _farm.Channels
            .Select(c => new FarmRow(c.Name, c.Live, c.Slot >= 0 && c.Live != false, FormatWatched(c.WatchedSeconds), c.Balance,
                _cfg.Farm.Pinned.FindIndex(p => string.Equals(p, c.Name, StringComparison.OrdinalIgnoreCase)) + 1))
            .ToList();

        _farmPanel.SetData(new FarmData
        {
            LoggedIn = _farmLogin.Length > 0,
            Login = _farmLogin,
            Enabled = _cfg.Farm.Enabled,
            LoginMode = _farmLoginMode,
            Slots = _cfg.Farm.Slots,
            RotateMinutes = _cfg.Farm.RotateMinutes,
            Watching = _farm.WatchingCount,
            PinnedCount = _cfg.Farm.Pinned.Count,
            FillWithOthers = _cfg.Farm.FillWithOthers,
            LiveCount = _farm.LiveCount,
            Rows = rows
        });
    }

    // ====================================================================== inicialização / recuperação

    private static Task<CoreWebView2Environment> CreateEnvironmentAsync()
    {
        string dataDir = Path.Combine(AppContext.BaseDirectory, "WebView2Data");
        return CoreWebView2Environment.CreateAsync(null, dataDir, new CoreWebView2EnvironmentOptions(BrowserArgs) { AreBrowserExtensionsEnabled = true });
    }

    private async Task StartAsync()
    {
        ApplyLayout();

        try
        {
            _env = await CreateEnvironmentAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "Não foi possível iniciar o WebView2.\n\n" +
                "Instale o \"Microsoft Edge WebView2 Runtime\" e abra o programa de novo.\n\n" + ex.Message,
                "Deck SecoSeco", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }

        foreach (var runtime in _games.ToList())
            await InitRuntimeAsync(runtime);
        if (_farmRuntime is not null) await InitRuntimeAsync(_farmRuntime);

        ApplyPriority();
        _lastTrim = DateTime.UtcNow;
        _timer.Start();
        RefreshStats();
    }

    /// <summary>O processo principal do WebView2 caiu: recria o ambiente e todas as contas.</summary>
    private async Task RecoverBrowserAsync()
    {
        if (_recovering || _closing) return;
        _recovering = true;
        try
        {
            foreach (var p in EveryPane.ToList()) p.MarkDown();
            await Task.Delay(1500);
            _env = await CreateEnvironmentAsync();
            foreach (var p in EveryPane.ToList()) await p.RebuildAsync(_env);
            ApplyPriority();
            ApplyLayout();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex); // o próximo Tick tenta de novo
        }
        finally
        {
            _recovering = false;
        }
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        if (_ticking || _closing) return;
        _ticking = true;
        try
        {
            _tickCount++;
            bool heartbeat = _tickCount % 6 == 0; // ~30 s

            if (_cfg.AutoRecover && !_recovering && EveryPane.Any(p => !p.Ready && p.State == PaneState.Down))
                _ = RecoverBrowserAsync();

            foreach (var p in EveryPane.ToList()) await p.TickAsync(heartbeat);
            await FarmTickAsync();

            _session.LastSeenUtc = DateTime.UtcNow;
            _session.Prune();
            if (_tickCount % 12 == 0) _session.Save(); // ~1 min

            if (!_afk)
            {
                RefreshStats();
                if (_tickCount % 12 == 0) ApplyPriority(); // pega subprocessos novos
            }

            if (_cfg.RamTrimSeconds > 0 && (DateTime.UtcNow - _lastTrim).TotalSeconds >= _cfg.RamTrimSeconds)
            {
                _lastTrim = DateTime.UtcNow;
                await Task.Run(() => ProcessTuner.TrimMemory());
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
        finally
        {
            _ticking = false;
        }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        _closing = true;
        _timer.Stop();
        _dashTimer.Stop();
        _tray.Visible = false;
        _session.LastSeenUtc = DateTime.UtcNow;
        _session.Save();
        _cfg.Save();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _dashTimer.Dispose();
            _tray.Dispose();
            _tip.Dispose();
            _appIcon.Dispose();
            foreach (var cached in _photoCache.Values) cached.Image.Dispose();
            _photoCache.Clear();
            if (_iconHandle != IntPtr.Zero) DestroyIcon(_iconHandle);
        }
        base.Dispose(disposing);
    }
}
