namespace DeckSecoSeco;

/// <summary>
/// Adicionar ou editar um jogo. Resultado: OK = salvou, Cancel = fechou sem salvar,
/// Abort = o usuário pediu para remover o jogo.
/// </summary>
internal sealed class GameEditorForm : Form
{
    private readonly bool _isNew;
    private readonly ToolTip _tip = new() { AutoPopDelay = 12000, InitialDelay = 400 };
    private readonly FlatInput _name;
    private readonly FlatInput _url;
    private readonly FlatInput[] _names = new FlatInput[GameProfile.MaxAccounts];
    private readonly Stepper _count;
    private readonly Label _error;

    /// <summary>Cópia que está sendo editada (só vale depois de OK).</summary>
    public GameProfile Result { get; }

    private int P(int value) => this.Px(value);

    public GameEditorForm(GameProfile profile, bool isNew, bool canRemove)
    {
        Result = profile;
        _isNew = isNew;
        profile.EnsureSlots();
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
        ClientSize = new Size(P(560), P(618));
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += (_, _) => Theme.ApplyDarkTitleBar(this);

        int x = P(24), w = P(512);

        // ---- site
        var cardSite = new Card { Title = "Site", Bounds = new Rectangle(x, P(84), w, P(166)) };
        Controls.Add(cardSite);
        AddCaption(cardSite, "Nome", P(16), P(40));
        _name = new FlatInput { Value = profile.Name, Bounds = new Rectangle(P(16), P(58), w - P(32), P(32)) };
        cardSite.Controls.Add(_name);
        AddCaption(cardSite, "Endereço do site", P(16), P(100));
        _url = new FlatInput { Value = profile.Url, Bounds = new Rectangle(P(16), P(118), w - P(32), P(32)) };
        cardSite.Controls.Add(_url);
        _tip.SetToolTip(_url.Box, "Endereço completo da página do jogo. Exemplo: https://pokeidle.io/app");

        // ---- contas
        var cardAccounts = new Card { Title = "Contas", Bounds = new Rectangle(x, P(262), w, P(272)) };
        Controls.Add(cardAccounts);
        AddCaption(cardAccounts, "Contas rodando ao mesmo tempo", P(16), P(46));
        _count = new Stepper
        {
            Minimum = 1,
            Maximum = GameProfile.MaxAccounts,
            Increment = 1,
            Suffix = " contas",
            Value = profile.Accounts,
            BackColor = Theme.Surface,
            Bounds = new Rectangle(w - P(16) - P(150), P(38), P(150), P(32))
        };
        _count.ValueChanged += (_, _) => UpdateCount();
        _tip.SetToolTip(_count, "Quantas contas deste jogo ficam abertas ao mesmo tempo (de 1 a 8). Cada uma tem login próprio.");
        cardAccounts.Controls.Add(_count);

        AddCaption(cardAccounts, "Nomes das contas", P(16), P(84));
        int colW = (w - P(32) - P(8)) / 2;
        for (int i = 0; i < GameProfile.MaxAccounts; i++)
        {
            _names[i] = new FlatInput
            {
                Value = profile.Names[i],
                Bounds = new Rectangle(P(16) + (i % 2) * (colW + P(8)), P(106) + (i / 2) * P(40), colW, P(32))
            };
            cardAccounts.Controls.Add(_names[i]);
        }

        // ---- rodapé
        _error = new Label
        {
            AutoSize = false,
            Bounds = new Rectangle(P(24), P(556), P(310), P(50)),
            ForeColor = Theme.Bad,
            BackColor = Theme.Bg,
            TextAlign = ContentAlignment.MiddleLeft
        };
        Controls.Add(_error);

        var save = new ChipButton
        {
            Text = isNew ? "Adicionar" : "Salvar",
            Style = ChipStyle.Primary,
            BackColor = Theme.Bg,
            Bounds = new Rectangle(ClientSize.Width - P(24) - P(112), P(564), P(112), P(34))
        };
        save.Click += (_, _) => Save();
        var cancel = new ChipButton
        {
            Text = "Cancelar",
            BackColor = Theme.Bg,
            Bounds = new Rectangle(save.Left - P(8) - P(100), P(564), P(100), P(34))
        };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(cancel);
        Controls.Add(save);

        if (canRemove)
        {
            var remove = new ChipButton
            {
                Text = "Remover jogo",
                Style = ChipStyle.Danger,
                BackColor = Theme.Bg,
                Bounds = new Rectangle(cancel.Left - P(8) - P(124), P(564), P(124), P(34))
            };
            remove.Click += (_, _) => { DialogResult = DialogResult.Abort; Close(); };
            _tip.SetToolTip(remove, "Fecha as contas deste jogo e tira ele do menu. Os logins ficam guardados na pasta do programa.");
            Controls.Add(remove);
        }

        Paint += (_, e) =>
        {
            var g = e.Graphics;
            TextRenderer.DrawText(g, _isNew ? "Novo jogo" : "Editar jogo", Theme.Title, new Point(P(24), P(16)), Theme.Fg, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "Escolha o site e quantas contas vão rodar ao mesmo tempo.",
                Theme.Small, new Point(P(25), P(46)), Theme.Muted, TextFormatFlags.NoPadding);
            using var pen = new Pen(Theme.Border);
            g.DrawLine(pen, 0, P(72), ClientSize.Width, P(72));
            g.DrawLine(pen, 0, P(546), ClientSize.Width, P(546));
        };

        UpdateCount();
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

    /// <summary>Mostra só os campos de nome das contas que existem.</summary>
    private void UpdateCount()
    {
        int n = _count.Value;
        _count.Suffix = n == 1 ? " conta" : " contas";
        for (int i = 0; i < _names.Length; i++) _names[i].Visible = i < n;
    }

    private void Save()
    {
        string name = _name.Value.Trim();
        if (name.Length == 0)
        {
            _error.Text = "Digite um nome para o jogo.";
            _name.Box.Focus();
            return;
        }

        string url = _url.Value.Trim();
        if (url.Length > 0 && !url.Contains("://", StringComparison.Ordinal)) url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http") || uri.Host.Length == 0)
        {
            _error.Text = "Endereço inválido. Exemplo: https://pokeidle.io/app";
            _url.Box.Focus();
            return;
        }

        Result.Name = name;
        Result.Url = url;
        Result.Accounts = _count.Value;
        for (int i = 0; i < _names.Length; i++) Result.Names[i] = _names[i].Value;

        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
