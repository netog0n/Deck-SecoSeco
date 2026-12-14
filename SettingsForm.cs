namespace DeckSecoSeco;

/// <summary>
/// Ajustes gerais do programa (os de cada jogo ficam em "Editar jogo").
/// Resultado: OK = salvou, Cancel = fechou sem salvar, Abort = o usuário pediu para entrar no modo AFK.
/// </summary>
internal sealed class SettingsForm : Form
{
    private readonly AppSettings _cfg;
    private readonly Action _trimNow;
    private readonly ToolTip _tip = new() { AutoPopDelay = 15000, InitialDelay = 400 };

    private readonly ToggleSwitch _hunt, _muted, _keepAlive, _eco, _noSprites, _trackers, _recover, _rightClick;
    private readonly SegmentedControl _priority;
    private readonly Stepper _ram;

    private int P(int value) => this.Px(value);

    public SettingsForm(AppSettings cfg, Action trimNow)
    {
        _cfg = cfg;
        _trimNow = trimNow;
        Theme.StyleToolTip(_tip);

        Text = "Deck SecoSeco";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ShowIcon = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Bg;
        ForeColor = Theme.Fg;
        Font = Theme.Ui;
        DoubleBuffered = true;
        KeyPreview = true;
        ClientSize = new Size(P(800), P(576));
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += (_, _) => Theme.ApplyDarkTitleBar(this);

        int leftX = P(24), rightX = P(408), colW = P(368);

        // ---------------------------------------------------------------- coluna esquerda
        var cardSystem = MakeCard("Sistema", leftX, P(84), colW, P(156));
        AddCaption(cardSystem, "Prioridade de CPU", P(16), P(42));
        _priority = new SegmentedControl
        {
            Items = ["Normal", "Abaixo do normal", "Baixa"],
            SelectedIndex = Math.Clamp(cfg.CpuPriority, 0, 2),
            BackColor = Theme.Surface,
            Bounds = new Rectangle(P(16), P(62), colW - P(32), P(32))
        };
        _tip.SetToolTip(_priority, "Abaixo do normal evita engasgos no seu jogo principal.");
        cardSystem.Controls.Add(_priority);

        AddCaption(cardSystem, "Limpar a RAM a cada", P(16), P(124));
        _ram = new Stepper
        {
            Minimum = 0,
            Maximum = 3600,
            Increment = 15,
            Suffix = " s",
            ZeroText = "Desligado",
            Value = cfg.RamTrimSeconds,
            BackColor = Theme.Surface,
            Bounds = new Rectangle(colW - P(16) - P(150), P(112), P(150), P(32))
        };
        cardSystem.Controls.Add(_ram);

        var cardActions = MakeCard("Ações", leftX, P(252), colW, P(100));
        int half = (colW - P(32) - P(8)) / 2;
        var btnTrim = new ChipButton
        {
            Text = "Limpar RAM agora",
            BackColor = Theme.Surface,
            Bounds = new Rectangle(P(16), P(46), half, P(34))
        };
        btnTrim.Click += (_, _) => _trimNow();
        var btnAfk = new ChipButton
        {
            Text = "Modo AFK",
            BackColor = Theme.Surface,
            Bounds = new Rectangle(P(16) + half + P(8), P(46), half, P(34))
        };
        btnAfk.Click += (_, _) =>
        {
            DialogResult = DialogResult.Abort;
            Close();
        };
        _tip.SetToolTip(btnTrim, "Reduz a memória física usada pelo programa e pelas contas.");
        _tip.SetToolTip(btnAfk, "Oculta a janela na bandeja, desliga a renderização e baixa a prioridade da CPU. Atalho: Alt+A.");
        cardActions.Controls.Add(btnTrim);
        cardActions.Controls.Add(btnAfk);

        var cardKeys = MakeCard("Atalhos", leftX, P(364), colW, P(128));
        string[] keys =
        [
            "Alt+1 a 8   trocar de conta",
            "F4   grade      F11   tela cheia",
            "Alt+M   áudio      Alt+A   modo AFK",
            "Alt+P ou botão direito   painel"
        ];
        for (int i = 0; i < keys.Length; i++)
            AddCaption(cardKeys, keys[i], P(16), P(38) + i * P(22));

        // ---------------------------------------------------------------- coluna direita
        var cardFeatures = MakeCard("Recursos", rightX, P(84), colW, P(408));
        int row = P(44), step = P(44);
        _hunt = AddToggle(cardFeatures, row, "Extensão /hunt", "Mostra onde caçar (XP/h e ouro/h)", cfg.LoadHunt,
            "Carrega a extensão \"/hunt for PokeIdle\" (feita por Liang) em todas as contas. Usa um pouco mais de RAM. Recarrega as contas ao salvar.");
        _muted = AddToggle(cardFeatures, row += step, "Silenciar áudio", "Poupa CPU. Atalho: Alt+M", cfg.Muted,
            "Áudio desligado em todas as contas.");
        _keepAlive = AddToggle(cardFeatures, row += step, "Manter ativo em segundo plano", "O jogo não “dorme” quando oculto", cfg.KeepAlive,
            "Impede o navegador de frear timers e conexão quando a conta está oculta, minimizada ou em outra aba. Recarrega as contas ao salvar.");
        _eco = AddToggle(cardFeatures, row += step, "Modo eco visual", "Sem animações e sombras", cfg.EcoCss,
            "Remove animações, transições e sombras das páginas. Reduz uso de CPU/GPU.");
        _noSprites = AddToggle(cardFeatures, row += step, "Sem imagens", "RAM mínima (sem sprites)", cfg.NoSprites,
            "Troca todas as imagens por um pixel transparente. Recarrega as contas ao salvar.");
        _trackers = AddToggle(cardFeatures, row += step, "Bloquear rastreadores", "Cloudflare Insights, Google Analytics", cfg.BlockTrackers,
            "Bloqueia Cloudflare Insights, Google Analytics e Tag Manager.");
        _recover = AddToggle(cardFeatures, row += step, "Reconexão automática", "Recarrega a conta se ela cair", cfg.AutoRecover,
            "Detecta falha de rede, erro do servidor ou página travada e recarrega a conta. Alimenta o contador \"quedas recuperadas\".");
        _rightClick = AddToggle(cardFeatures, row += step, "Painel com botão direito", "Clique direito alterna conta e painel", cfg.RightClickPanel,
            "Com o botão direito em qualquer lugar da janela, o programa alterna entre a última conta e o painel inicial (modo leve). Atalho: Alt+P. Recarrega as contas ao salvar.");

        // ---------------------------------------------------------------- rodapé
        var btnSave = new ChipButton
        {
            Text = "Salvar",
            Style = ChipStyle.Primary,
            BackColor = Theme.Bg,
            Bounds = new Rectangle(ClientSize.Width - P(24) - P(112), P(522), P(112), P(34))
        };
        btnSave.Click += (_, _) => Save();
        var btnCancel = new ChipButton
        {
            Text = "Cancelar",
            BackColor = Theme.Bg,
            Bounds = new Rectangle(btnSave.Left - P(8) - P(104), P(522), P(104), P(34))
        };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);
        Controls.Add(btnSave);

        Paint += (_, e) =>
        {
            var g = e.Graphics;
            TextRenderer.DrawText(g, "Ajustes", Theme.Title, new Point(P(24), P(16)), Theme.Fg, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "Ajustes gerais do programa. O endereço e as contas de cada jogo ficam em Editar jogo.",
                Theme.Small, new Point(P(25), P(46)), Theme.Muted, TextFormatFlags.NoPadding);
            using var pen = new Pen(Theme.Border);
            g.DrawLine(pen, 0, P(72), ClientSize.Width, P(72));
            g.DrawLine(pen, 0, P(508), ClientSize.Width, P(508));
        };
    }

    // ------------------------------------------------------------------ construção

    private Card MakeCard(string title, int x, int y, int w, int h)
    {
        var card = new Card { Title = title, Bounds = new Rectangle(x, y, w, h) };
        Controls.Add(card);
        return card;
    }

    private static void AddCaption(Card card, string text, int x, int y)
    {
        card.Controls.Add(new Label
        {
            Text = text,
            AutoSize = true,
            Left = x,
            Top = y,
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface
        });
    }

    private ToggleSwitch AddToggle(Card card, int y, string title, string hint, bool value, string tip)
    {
        int textW = card.Width - P(16) - P(16) - P(40) - P(12);
        var titleLabel = new Label
        {
            Text = title,
            AutoSize = false,
            AutoEllipsis = true,
            Bounds = new Rectangle(P(16), y, textW, P(20)),
            ForeColor = Theme.Fg,
            BackColor = Theme.Surface
        };
        var hintLabel = new Label
        {
            Text = hint,
            AutoSize = false,
            AutoEllipsis = true,
            Font = Theme.Small,
            Bounds = new Rectangle(P(16), y + P(20), textW, P(16)),
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface
        };
        var toggle = new ToggleSwitch
        {
            Checked = value,
            Bounds = new Rectangle(card.Width - P(16) - P(40), y + P(7), P(40), P(22))
        };
        card.Controls.Add(titleLabel);
        card.Controls.Add(hintLabel);
        card.Controls.Add(toggle);
        _tip.SetToolTip(titleLabel, tip);
        _tip.SetToolTip(hintLabel, tip);
        return toggle;
    }

    // ------------------------------------------------------------------ salvar

    private void Save()
    {
        _cfg.LoadHunt = _hunt.Checked;
        _cfg.RightClickPanel = _rightClick.Checked;
        _cfg.Muted = _muted.Checked;
        _cfg.KeepAlive = _keepAlive.Checked;
        _cfg.EcoCss = _eco.Checked;
        _cfg.NoSprites = _noSprites.Checked;
        _cfg.BlockTrackers = _trackers.Checked;
        _cfg.AutoRecover = _recover.Checked;
        _cfg.CpuPriority = _priority.SelectedIndex;
        _cfg.RamTrimSeconds = _ram.Value;
        _cfg.Normalize();

        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
