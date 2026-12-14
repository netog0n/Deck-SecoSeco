namespace DeckSecoSeco;

/// <summary>Editar a lista de canais e como o rodízio funciona. Resultado: OK = salvou, Cancel = fechou sem salvar.</summary>
internal sealed class FarmEditorForm : Form
{
    private readonly ToolTip _tip = new() { AutoPopDelay = 12000, InitialDelay = 400 };
    private readonly Stepper _slots;
    private readonly Stepper _rotate;
    private readonly TextBox _channels;
    private readonly Label _error;

    /// <summary>Cópia que está sendo editada (só vale depois de OK).</summary>
    public FarmSettings Result { get; }

    private int P(int value) => this.Px(value);

    public FarmEditorForm(FarmSettings settings)
    {
        Result = settings;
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
        ClientSize = new Size(P(560), P(640));
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += (_, _) => Theme.ApplyDarkTitleBar(this);

        int x = P(24), w = P(512);

        // ---- como assistir
        var cardHow = new Card { Title = "Como assistir", Bounds = new Rectangle(x, P(84), w, P(124)) };
        Controls.Add(cardHow);

        AddCaption(cardHow, "Lives ao mesmo tempo (a Twitch conta no máximo 2)", P(16), P(46));
        _slots = new Stepper
        {
            Minimum = 1,
            Maximum = 2,
            Increment = 1,
            Suffix = " lives",
            Value = settings.Slots,
            BackColor = Theme.Surface,
            Bounds = new Rectangle(w - P(16) - P(130), P(38), P(130), P(32))
        };
        _slots.ValueChanged += (_, _) => _slots.Suffix = _slots.Value == 1 ? " live" : " lives";
        _slots.Suffix = settings.Slots == 1 ? " live" : " lives";
        cardHow.Controls.Add(_slots);

        AddCaption(cardHow, "Trocar de canal a cada", P(16), P(86));
        _rotate = new Stepper
        {
            Minimum = 10,
            Maximum = 240,
            Increment = 10,
            Suffix = " min",
            Value = settings.RotateMinutes,
            BackColor = Theme.Surface,
            Bounds = new Rectangle(w - P(16) - P(130), P(78), P(130), P(32))
        };
        _tip.SetToolTip(_rotate, "Com várias lives no ar, o programa dá a vez a quem foi menos assistido a cada tanto tempo.");
        cardHow.Controls.Add(_rotate);

        // ---- canais
        var cardList = new Card { Title = "Canais", Bounds = new Rectangle(x, P(220), w, P(318)) };
        Controls.Add(cardList);
        AddCaption(cardList, "Um por linha. Pode colar o nome ou o link do canal.", P(16), P(38));

        var box = new Panel
        {
            BackColor = Theme.Field,
            Padding = new Padding(P(10)),
            Bounds = new Rectangle(P(16), P(62), w - P(32), P(240))
        };
        _channels = new TextBox
        {
            Multiline = true,
            AcceptsReturn = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Field,
            ForeColor = Theme.Fg,
            Font = Theme.Ui,
            Dock = DockStyle.Fill,
            Text = string.Join(Environment.NewLine, settings.Channels)
        };
        box.Controls.Add(_channels);
        cardList.Controls.Add(box);

        // ---- rodapé
        _error = new Label
        {
            AutoSize = false,
            Bounds = new Rectangle(P(24), P(572), P(300), P(50)),
            ForeColor = Theme.Bad,
            BackColor = Theme.Bg,
            TextAlign = ContentAlignment.MiddleLeft
        };
        Controls.Add(_error);

        var save = new ChipButton
        {
            Text = "Salvar",
            Style = ChipStyle.Primary,
            BackColor = Theme.Bg,
            Bounds = new Rectangle(ClientSize.Width - P(24) - P(112), P(580), P(112), P(34))
        };
        save.Click += (_, _) => Save();
        var cancel = new ChipButton
        {
            Text = "Cancelar",
            BackColor = Theme.Bg,
            Bounds = new Rectangle(save.Left - P(8) - P(100), P(580), P(100), P(34))
        };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(cancel);
        Controls.Add(save);

        Paint += (_, e) =>
        {
            var g = e.Graphics;
            TextRenderer.DrawText(g, "Canais do farming", Theme.Title, new Point(P(24), P(16)), Theme.Fg, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "Os canais que dão pontos aparecem em Bônus Twitch, dentro do jogo.",
                Theme.Small, new Point(P(25), P(46)), Theme.Muted, TextFormatFlags.NoPadding);
            using var pen = new Pen(Theme.Border);
            g.DrawLine(pen, 0, P(72), ClientSize.Width, P(72));
            g.DrawLine(pen, 0, P(556), ClientSize.Width, P(556));
        };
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

    private void Save()
    {
        var names = new List<string>();
        var ignored = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string raw in _channels.Text.Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string? name = FarmSettings.CleanChannel(raw);
            if (name is null) ignored.Add(raw.Trim());
            else if (seen.Add(name)) names.Add(name);
        }

        if (ignored.Count > 0)
        {
            _error.Text = "Nome inválido: " + string.Join(", ", ignored.Take(3)) + (ignored.Count > 3 ? "…" : "");
            _channels.Focus();
            return;
        }

        Result.Channels = names;
        Result.Slots = _slots.Value;
        Result.RotateMinutes = _rotate.Value;
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
