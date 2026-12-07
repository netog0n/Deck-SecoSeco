using System.Diagnostics;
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
        "--renderer-process-limit=4 " +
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

    private readonly AppSettings _cfg = AppSettings.Load();
    private readonly SessionState _session = SessionState.Load();

    private readonly AccountPane[] _panes = new AccountPane[4];
    private readonly AccountTile[] _tiles = new AccountTile[4];
    private readonly Panel _topBar = new();
    private readonly Panel _sidebar = new();
    private readonly Panel _stage = new();
    private readonly StatsBar _stats = new();
    private readonly ToolTip _tip = new();
    private int _dividerX;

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
        MinimumSize = new Size(this.Px(900), this.Px(560));
        Size = new Size(this.Px(1280), this.Px(760));

        (_appIcon, _iconHandle) = CreateIcon();
        Icon = _appIcon;

        // ---- estrutura: Fill primeiro, depois Left e Top (ordem de encaixe do WinForms)
        _stage.Dock = DockStyle.Fill;
        _stage.BackColor = Theme.Bg;

        _sidebar.Dock = DockStyle.Left;
        _sidebar.Width = this.Px(68);
        _sidebar.BackColor = Theme.Bar;
        _sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
        };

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
        Controls.Add(_sidebar);
        Controls.Add(_topBar);
        Theme.StyleToolTip(_tip);

        // ---- botões da direita (iguais ao print)
        _btnGrid = MakeChip("Grade", IconKind.Grid, ToggleGrid);
        _btnLayout = MakeChip(LayoutLabel(_cfg.Layout), IconKind.None, ShowLayoutMenu);
        _btnLayout.Chevron = true;
        _btnMain = MakeChip("Principal", IconKind.Main, ToggleMain);
        _btnFull = MakeChip("Tela cheia", IconKind.Full, ToggleFullscreen, ChipStyle.Ghost);
        _btnAll = MakeChip("Todas", IconKind.Refresh, ReloadAll, ChipStyle.Ghost);
        _btnSettings = MakeChip("Ajustes", IconKind.Settings, OpenSettings, ChipStyle.Ghost);
        _topBar.Controls.Add(_stats);

        // ---- contas
        for (int i = 0; i < 4; i++)
        {
            int idx = i;

            var pane = new AccountPane(idx, _cfg);
            pane.StateChanged += _ => { UpdateTiles(); if (!_afk) RefreshStats(); };
            pane.Recovered += OnPaneRecovered;
            pane.BrowserDied += p => { _ = RecoverBrowserAsync(); };
            pane.FocusClicked += OnPaneFocusClicked;
            pane.KeyMessage += HandleKey;
            _panes[idx] = pane;
            _stage.Controls.Add(pane);

            var tile = new AccountTile { Index = idx, Label = $"C{idx + 1}", BaseColor = Theme.Accounts[idx] };
            LoadAccountTileImage(tile, idx);
            tile.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) SelectAccount(idx);
                else if (e.Button == MouseButtons.Right) ShowTileMenu(tile, idx, e.Location);
            };
            _tiles[idx] = tile;
            _sidebar.Controls.Add(tile);
        }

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
        _sidebar.Resize += (_, _) => LayoutSidebar();
        _stage.Resize += (_, _) => ApplyLayout();
        Shown += (_, _) => Theme.ApplyDarkTitleBar(this);
        Shown += async (_, _) => await StartAsync();
        FormClosing += OnFormClosing;

        UpdateChips();
        LayoutTopBar();
        LayoutSidebar();
        UpdateTiles();
        RefreshStats();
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
        foreach (var chip in new[] { _btnMain, _btnLayout, _btnGrid })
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

    // ---------------------------------------------------------------- foto do quadrado (botão direito)

    private void ShowTileMenu(AccountTile tile, int index, Point at)
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColors()),
            BackColor = Theme.Surface,
            ForeColor = Theme.Fg,
            Font = Theme.Ui,
            ShowImageMargin = false
        };

        var choose = new ToolStripMenuItem($"Escolher foto da {_cfg.Names[index]}…")
        {
            ForeColor = Theme.Fg,
            BackColor = Theme.Surface
        };
        choose.Click += (_, _) => ChooseTileImage(index);
        menu.Items.Add(choose);

        if (!string.IsNullOrWhiteSpace(_cfg.AccountImages[index]))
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
        using var dialog = new OpenFileDialog
        {
            Title = $"Foto da {_cfg.Names[index]}",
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
            string dest = Path.Combine(folder, $"account{index + 1}{ext}");

            if (!SamePath(dialog.FileName, dest)) File.Copy(dialog.FileName, dest, true);

            string old = _cfg.AccountImages[index];
            if (!string.IsNullOrWhiteSpace(old) && !SamePath(old, dest)) TryDeleteManagedImage(old);

            _cfg.AccountImages[index] = dest;
            _cfg.Save();
            LoadAccountTileImage(_tiles[index], index);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Não foi possível usar essa imagem: " + ex.Message,
                "Foto da conta", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void RemoveTileImage(int index)
    {
        TryDeleteManagedImage(_cfg.AccountImages[index]);
        _cfg.AccountImages[index] = "";
        _cfg.Save();
        _tiles[index].TileImage = null;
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
        string path = _cfg.AccountImages[index];
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { tile.TileImage = null; return; }
        try
        {
            using var source = Image.FromFile(path);
            tile.TileImage = new Bitmap(source);
        }
        catch { tile.TileImage = null; }
    }

    private void LayoutSidebar()
    {
        int height = this.Px(56), gap = this.Px(4);
        for (int i = 0; i < 4; i++)
            _tiles[i].SetBounds(0, this.Px(12) + i * (height + gap), _sidebar.Width - 1, height);
    }

    private static string LayoutLabel(LayoutMode m) => m switch
    {
        LayoutMode.Grid => "4 telas (grade 2x2)",
        LayoutMode.Main => "Principal + 3",
        _ => "1 tela (uma conta)"
    };

    // ====================================================================== atualização visual

    private void UpdateChips()
    {
        _btnGrid.Active = _cfg.Layout == LayoutMode.Grid;
        _btnMain.Active = _cfg.Layout == LayoutMode.Main;
        _btnFull.Active = _full;
        _btnLayout.Text = LayoutLabel(_cfg.Layout);
    }

    private void UpdateTiles()
    {
        for (int i = 0; i < 4; i++)
        {
            _tiles[i].Selected = i == _cfg.ActiveIndex;
            _tiles[i].State = _panes[i].State;
            _tip.SetToolTip(_tiles[i], _cfg.Names[i]);
        }
    }

    private void RefreshStats()
    {
        int online = _panes.Count(p => p.State == PaneState.Online);
        var elapsed = DateTime.UtcNow - _session.SessionStartUtc;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        string session = $"{(int)elapsed.TotalHours}h{elapsed.Minutes:00}";
        int drops = _session.DropsUtc.Count(d => d > DateTime.UtcNow.AddHours(-24));

        Color dot = online == 4 ? Theme.Ok : online == 0 ? Theme.Bad : Theme.Warn;

        _stats.Set(new List<StatPill>
        {
            new(dot, IconKind.None, $"{online}/4", "online", Theme.Fg),
            new(null, IconKind.Clock, session, "sessão", Theme.Fg),
            new(null, IconKind.Pulse, drops.ToString(), "quedas recuperadas · 24h", Theme.Fg)
        });
    }

    // ====================================================================== layouts

    private void ApplyLayout()
    {
        var r = _stage.ClientRectangle;
        if (r.Width < 20 || r.Height < 20) return;

        int a = _cfg.ActiveIndex;
        int half = this.Px(6) / 2;          // metade do espaço entre as contas
        _stage.SuspendLayout();

        switch (_cfg.Layout)
        {
            case LayoutMode.Single:
                for (int i = 0; i < 4; i++)
                {
                    _panes[i].Visible = i == a;
                    if (i == a) _panes[i].Bounds = r;
                }
                break;

            case LayoutMode.Grid:
            {
                var area = Rectangle.Inflate(r, -half, -half);
                int w = area.Width / 2, h = area.Height / 2;
                for (int i = 0; i < 4; i++)
                {
                    int col = i % 2, row = i / 2;
                    var cell = new Rectangle(
                        area.X + col * w, area.Y + row * h,
                        col == 1 ? area.Width - w : w,
                        row == 1 ? area.Height - h : h);
                    _panes[i].Visible = true;
                    _panes[i].Bounds = Rectangle.Inflate(cell, -half, -half);
                }
                break;
            }

            case LayoutMode.Main:
            {
                var area = Rectangle.Inflate(r, -half, -half);
                int mainW = (int)(area.Width * 0.7);
                _panes[a].Visible = true;
                _panes[a].Bounds = Rectangle.Inflate(new Rectangle(area.X, area.Y, mainW, area.Height), -half, -half);

                int sideH = area.Height / 3, k = 0;
                for (int i = 0; i < 4; i++)
                {
                    if (i == a) continue;
                    int hh = k == 2 ? area.Height - 2 * sideH : sideH;
                    var cell = new Rectangle(area.X + mainW, area.Y + k * sideH, area.Width - mainW, hh);
                    _panes[i].Visible = true;
                    _panes[i].Bounds = Rectangle.Inflate(cell, -half, -half);
                    k++;
                }
                break;
            }
        }

        for (int i = 0; i < 4; i++)
            _panes[i].SetHighlight(_cfg.Layout != LayoutMode.Single && i == a);

        _stage.ResumeLayout(true);
    }

    private void SetLayout(LayoutMode mode)
    {
        if (mode != LayoutMode.Single) _prevMulti = mode;
        _cfg.Layout = mode;
        ApplyLayout();
        UpdateChips();
        UpdateTiles();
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
        _cfg.ActiveIndex = index;
        if (_cfg.Layout == LayoutMode.Grid) _cfg.Layout = LayoutMode.Single; // clicou no quadrado = abrir essa conta
        ApplyLayout();
        UpdateChips();
        UpdateTiles();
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
            _cfg.ActiveIndex = pane.Index;
            SetLayout(LayoutMode.Single);
        }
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
            Keys.Alt | Keys.D1 => "tab:1",
            Keys.Alt | Keys.D2 => "tab:2",
            Keys.Alt | Keys.D3 => "tab:3",
            Keys.Alt | Keys.D4 => "tab:4",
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
        if (key.StartsWith("tab:", StringComparison.Ordinal) && int.TryParse(key[4..], out int n) && n is >= 1 and <= 4)
        {
            SelectAccount(n - 1);
            return;
        }

        switch (key)
        {
            case "grid": ToggleGrid(); break;
            case "full": ToggleFullscreen(); break;
            case "afk": EnterAfk(); break;
            case "mute":
                _cfg.Muted = !_cfg.Muted;
                foreach (var p in _panes) p.SetMuted(_cfg.Muted);
                _cfg.Save();
                break;
        }
    }

    // ====================================================================== ações

    private void ReloadAll()
    {
        foreach (var p in _panes) p.Reload();
    }

    private async void OpenSettings()
    {
        var before = (_cfg.Url, _cfg.KeepAlive, _cfg.NoSprites, _cfg.LoadHunt);

        using var dlg = new SettingsForm(_cfg, () => _ = Task.Run(() => ProcessTuner.TrimMemory()));
        var result = dlg.ShowDialog(this);

        if (result == DialogResult.OK)
        {
            _cfg.Save();
            for (int i = 0; i < 4; i++) LoadAccountTileImage(_tiles[i], i);
            bool needReload = before != (_cfg.Url, _cfg.KeepAlive, _cfg.NoSprites, _cfg.LoadHunt);
            await ApplyAllSettingsAsync(needReload);
        }
        else if (result == DialogResult.Abort)
        {
            EnterAfk(); // botão "Modo AFK" dentro dos Ajustes
        }
    }

    private async Task ApplyAllSettingsAsync(bool reload)
    {
        foreach (var p in _panes)
        {
            p.RefreshName();
            await p.SyncHuntAsync();
            p.ApplySettings();
            await p.InstallBootScriptAsync();
            if (reload) p.NavigateToConfiguredUrl();
        }
        ApplyPriority();
        UpdateTiles();
    }

    private void ApplyPriority()
        => ProcessTuner.SetPriority(ProcessTuner.ToPriority(_cfg.CpuPriority));

    private void OnPaneRecovered(AccountPane pane)
    {
        _session.DropsUtc.Add(DateTime.UtcNow);
        _session.Save();
        if (!_afk) RefreshStats();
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

        foreach (var p in _panes)
        {
            try { await p.InitAsync(_env); }
            catch (Exception ex) { Debug.WriteLine(ex); p.MarkDown(); }
        }

        ApplyPriority();
        _lastTrim = DateTime.UtcNow;
        _timer.Start();
        RefreshStats();
    }

    /// <summary>O processo principal do WebView2 caiu: recria o ambiente e as 4 contas.</summary>
    private async Task RecoverBrowserAsync()
    {
        if (_recovering || _closing) return;
        _recovering = true;
        try
        {
            foreach (var p in _panes) p.MarkDown();
            await Task.Delay(1500);
            _env = await CreateEnvironmentAsync();
            foreach (var p in _panes) await p.RebuildAsync(_env);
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

            if (_cfg.AutoRecover && !_recovering && _panes.Any(p => !p.Ready && p.State == PaneState.Down))
                _ = RecoverBrowserAsync();

            foreach (var p in _panes) await p.TickAsync(heartbeat);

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
            _tray.Dispose();
            _tip.Dispose();
            _appIcon.Dispose();
            if (_iconHandle != IntPtr.Zero) DestroyIcon(_iconHandle);
        }
        base.Dispose(disposing);
    }
}
