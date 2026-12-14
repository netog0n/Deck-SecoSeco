using System.Drawing.Drawing2D;

namespace DeckSecoSeco;

/// <summary>PinSlot: 0 = não escolhido; 1 ou 2 = ordem em que foi escolhido.</summary>
internal sealed record FarmRow(string Name, bool? Live, bool Watching, string Watched, string Balance, int PinSlot);

/// <summary>Tudo o que a tela do Farming precisa para desenhar.</summary>
internal sealed class FarmData
{
    public bool LoggedIn { get; init; }
    public string Login { get; init; } = "";
    public bool Enabled { get; init; }
    public bool LoginMode { get; init; }
    public int Slots { get; init; } = 2;
    public int RotateMinutes { get; init; } = 30;
    public int Watching { get; init; }
    public int PinnedCount { get; init; }
    public bool FillWithOthers { get; init; }
    public int LiveCount { get; init; }
    public IReadOnlyList<FarmRow> Rows { get; init; } = Array.Empty<FarmRow>();
}

/// <summary>Tela do Farming (pontos do canal da Twitch). Desenhada à mão, como o painel inicial.</summary>
internal sealed class FarmPanel : PaintControl
{
    private const TextFormatFlags FlagsLeft = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
    private const TextFormatFlags FlagsRight = TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
    private const TextFormatFlags FlagsCenter = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
    private const TextFormatFlags FlagsWrap = TextFormatFlags.Left | TextFormatFlags.Top |
        TextFormatFlags.NoPadding | TextFormatFlags.WordBreak;

    private static readonly Color TwitchPurple = Color.FromArgb(145, 70, 255);

    private readonly List<(Rectangle Rect, string Id)> _hits = new();
    private FarmData _data = new();
    private string? _hoverId;
    private int _scroll, _maxScroll;

    /// <summary>Ids: login, players, t:farm, t:fill, edit, check, unpin e c:NomeDoCanal.</summary>
    public event Action<string>? Clicked;

    public FarmPanel()
    {
        BackColor = Theme.Bg;
    }

    public void SetData(FarmData data)
    {
        _data = data;
        Invalidate();
    }

    // ------------------------------------------------------------------ mouse

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        string? id = null;
        foreach (var (rect, hitId) in _hits)
        {
            if (rect.Contains(e.Location)) { id = hitId; break; }
        }
        if (id == _hoverId) return;
        _hoverId = id;
        Cursor = id is null ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverId is null) return;
        _hoverId = null;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && _hoverId is not null) Clicked?.Invoke(_hoverId);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int next = Math.Clamp(_scroll + (e.Delta > 0 ? -1 : 1), 0, _maxScroll);
        if (next == _scroll) return;
        _scroll = next;
        Invalidate();
    }

    // ------------------------------------------------------------------ utilidades

    private static Rectangle R(int x, int y, int w, int h) => new(x, y, Math.Max(1, w), Math.Max(1, h));

    private static int W(string text, Font font)
        => TextRenderer.MeasureText(text, font, Unbounded, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

    private static void Draw(Graphics g, string text, Font font, Color color, Rectangle r, TextFormatFlags flags)
        => TextRenderer.DrawText(g, text, font, r, color, flags);

    private void DrawCard(Graphics g, Rectangle r, Color fill, Color border, int radius)
    {
        using var path = Theme.Round(r, this.Px(radius));
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        using (var p = new Pen(border)) g.DrawPath(p, path);
    }

    private void DrawButton(Graphics g, Rectangle r, string text, string id, bool primary = false)
    {
        bool hot = _hoverId == id;
        Color fill = primary ? (hot ? Theme.AccentHover : Theme.Accent) : (hot ? Theme.SurfaceHover : Theme.Field);
        Color line = primary ? fill : (hot ? Theme.BorderStrong : Theme.Border);
        DrawCard(g, r, fill, line, 8);
        Draw(g, text, Theme.Ui, primary ? Theme.OnAccent : Theme.Fg, r, FlagsCenter);
        _hits.Add((r, id));
    }

    private void DrawSwitch(Graphics g, Rectangle r, bool on, string id)
    {
        bool hot = _hoverId == id;
        using (var path = Theme.Round(r, r.Height / 2))
        using (var b = new SolidBrush(on ? (hot ? Theme.AccentHover : Theme.Accent) : (hot ? Theme.BorderStrong : Theme.Border)))
            g.FillPath(b, path);

        int d = r.Height - this.Px(6);
        int kx = on ? r.Right - this.Px(3) - d : r.X + this.Px(3);
        using (var knob = new SolidBrush(on ? Color.White : Theme.Muted))
            g.FillEllipse(knob, kx, r.Y + this.Px(3), d, d);
        _hits.Add((r, id));
    }

    // ------------------------------------------------------------------ pintura

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        _hits.Clear();

        int pad = this.Px(20), gap = this.Px(14);
        int w = Width - pad * 2;
        if (w < this.Px(480)) return;

        // ---- título
        int mark = this.Px(28);
        using (var path = Theme.Round(new Rectangle(pad, pad + this.Px(2), mark, mark), this.Px(8)))
        using (var brush = new SolidBrush(TwitchPurple))
            g.FillPath(brush, path);
        Draw(g, "T", Theme.UiBold, Color.White, new Rectangle(pad, pad + this.Px(2), mark, mark), FlagsCenter);
        Draw(g, "Farming · Twitch", Theme.Title, Theme.Fg, R(pad + mark + this.Px(12), pad, w - mark, this.Px(32)), FlagsLeft);
        Draw(g, "Assistir lives gera pontos do canal. Depois você troca por bônus de XP em \"Bônus Twitch\", dentro do jogo.",
            Theme.Small, Theme.Muted, R(pad + mark + this.Px(12), pad + this.Px(32), w - mark, this.Px(18)), FlagsLeft);

        // ---- dois cartões: conta e automático
        int top = pad + this.Px(64), cardH = this.Px(148);
        int leftW = (w - gap) * 46 / 100;
        var account = new Rectangle(pad, top, leftW, cardH);
        var auto = new Rectangle(pad + leftW + gap, top, w - leftW - gap, cardH);
        DrawAccountCard(g, account);
        DrawAutoCard(g, auto);

        // ---- observação sobre o limite da Twitch
        int noteH = this.Px(34);
        var note = new Rectangle(pad, Height - pad - noteH, w, noteH);
        Draw(g, "A Twitch só conta até 2 lives por conta ao mesmo tempo (com 3 ou mais, nenhuma conta). " +
                "Por isso o programa assiste no máximo 2 e vai trocando entre as que estão ao vivo.",
            Theme.Small, Theme.Muted, note, FlagsWrap);

        // ---- lista de canais
        var list = new Rectangle(pad, auto.Bottom + gap, w, note.Y - this.Px(8) - (auto.Bottom + gap));
        if (list.Height > this.Px(80)) DrawChannels(g, list);
    }

    private void DrawAccountCard(Graphics g, Rectangle r)
    {
        DrawCard(g, r, Theme.Surface, Theme.Border, 14);
        int px = r.X + this.Px(16);
        Draw(g, "Conta da Twitch", Theme.UiBold, Theme.Fg, R(px, r.Y + this.Px(12), r.Width - this.Px(32), this.Px(20)), FlagsLeft);

        int d = this.Px(9);
        Color state = _data.LoggedIn ? Theme.Ok : Theme.Warn;
        using (var dot = new SolidBrush(state))
            g.FillEllipse(dot, px, r.Y + this.Px(42) + (this.Px(20) - d) / 2, d, d);
        string text = _data.LoginMode ? "Entrando… use a tela abaixo"
            : _data.LoggedIn ? $"Vinculada: {_data.Login}" : "Não vinculada";
        Draw(g, text, Theme.Ui, Theme.Fg, R(px + d + this.Px(8), r.Y + this.Px(42), r.Width - this.Px(60), this.Px(20)), FlagsLeft);
        Draw(g, _data.LoggedIn ? "Os pontos vão para esta conta. O login fica salvo."
                : "Entre uma vez; o login fica salvo neste programa.",
            Theme.Small, Theme.Muted, R(px, r.Y + this.Px(64), r.Width - this.Px(32), this.Px(16)), FlagsLeft);

        int by = r.Bottom - this.Px(14) - this.Px(32);
        int bw1 = Math.Min(this.Px(150), (r.Width - this.Px(40)) / 2);
        DrawButton(g, new Rectangle(px, by, bw1, this.Px(32)), _data.LoggedIn ? "Trocar conta" : "Entrar na Twitch", "login", !_data.LoggedIn);
        DrawButton(g, new Rectangle(px + bw1 + this.Px(8), by, bw1, this.Px(32)), "Ver players", "players");
    }

    private void DrawAutoCard(Graphics g, Rectangle r)
    {
        DrawCard(g, r, Theme.Surface, Theme.Border, 14);
        int px = r.X + this.Px(16), inner = r.Width - this.Px(32);
        Draw(g, "Farm automático", Theme.UiBold, Theme.Fg, R(px, r.Y + this.Px(12), r.Width - this.Px(90), this.Px(20)), FlagsLeft);

        var sw = new Rectangle(r.Right - this.Px(16) - this.Px(40), r.Y + this.Px(12), this.Px(40), this.Px(22));
        DrawSwitch(g, sw, _data.Enabled, "t:farm");

        string status = !_data.Enabled ? "Desligado"
            : !_data.LoggedIn ? "Ligado, aguardando você entrar na Twitch"
            : _data.Watching > 0 ? $"Assistindo {_data.Watching} live{(_data.Watching == 1 ? "" : "s")} agora"
            : _data.PinnedCount > 0 ? "Ligado, esperando as escolhidas entrarem no ar"
            : _data.LiveCount == 0 ? "Ligado, nenhuma live da lista no ar" : "Ligado, preparando…";
        Color statusColor = !_data.Enabled ? Theme.Muted : _data.Watching > 0 ? Theme.Ok : Theme.Warn;
        Draw(g, status, Theme.Ui, statusColor, R(px, r.Y + this.Px(40), inner, this.Px(20)), FlagsLeft);

        string mode = _data.PinnedCount > 0
            ? $"Modo: {_data.PinnedCount} de {_data.Slots} escolhida{(_data.PinnedCount == 1 ? "" : "s")} por você · 160p, sem som"
            : $"Modo: automático · {_data.Slots} por vez · troca a cada {_data.RotateMinutes} min";
        Draw(g, mode, Theme.Small, Theme.Muted, R(px, r.Y + this.Px(60), inner, this.Px(16)), FlagsLeft);

        // com escolhidas: opção de completar o slot quando uma delas estiver offline
        if (_data.PinnedCount > 0)
        {
            string label = "Se uma escolhida estiver offline, usar outra live";
            Draw(g, label, Theme.Small, Theme.Fg, R(px, r.Y + this.Px(80), inner - this.Px(44), this.Px(18)), FlagsLeft);
            DrawSwitch(g, new Rectangle(r.Right - this.Px(16) - this.Px(34), r.Y + this.Px(80), this.Px(34), this.Px(18)),
                _data.FillWithOthers, "t:fill");
        }

        int by = r.Bottom - this.Px(14) - this.Px(32);
        int bw = Math.Min(this.Px(150), (r.Width - this.Px(40)) / 2);
        DrawButton(g, new Rectangle(px, by, bw, this.Px(32)), "Editar canais", "edit");
        DrawButton(g, new Rectangle(px + bw + this.Px(8), by, bw, this.Px(32)), "Verificar lives", "check");
    }

    private void DrawChannels(Graphics g, Rectangle r)
    {
        DrawCard(g, r, Theme.Surface, Theme.Border, 14);

        int px = r.X + this.Px(16);
        const string title = "Canais";
        int tw = W(title, Theme.UiBold);
        Draw(g, title, Theme.UiBold, Theme.Fg, R(px, r.Y + this.Px(10), tw + 4, this.Px(22)), FlagsLeft);

        int rightLimit = r.Right - this.Px(16);
        if (_data.PinnedCount > 0)
        {
            const string clearText = "Limpar escolhidas";
            int bw = W(clearText, Theme.Small) + this.Px(20);
            var clear = new Rectangle(rightLimit - bw, r.Y + this.Px(8), bw, this.Px(24));
            bool hotClear = _hoverId == "unpin";
            DrawCard(g, clear, hotClear ? Theme.SurfaceHover : Theme.Field, hotClear ? Theme.BorderStrong : Theme.Border, 8);
            Draw(g, clearText, Theme.Small, Theme.Fg, clear, FlagsCenter);
            _hits.Add((clear, "unpin"));
            rightLimit = clear.X - this.Px(10);
        }

        int hintX = px + tw + this.Px(10);
        Draw(g, $"{_data.LiveCount} ao vivo · clique num canal para escolher até {_data.Slots}", Theme.Small, Theme.Muted,
            R(hintX, r.Y + this.Px(10), rightLimit - hintX, this.Px(22)), FlagsLeft);

        var saved = g.Save();
        using (var clip = Theme.Round(r, this.Px(14))) g.SetClip(clip);

        int top = r.Y + this.Px(40);
        int avail = r.Bottom - this.Px(8) - top;
        int rowsTotal = (_data.Rows.Count + 1) / 2;
        int rowH = Math.Clamp(rowsTotal == 0 ? this.Px(28) : avail / rowsTotal, this.Px(24), this.Px(30));
        int visible = Math.Max(1, avail / rowH);
        _maxScroll = Math.Max(0, rowsTotal - visible);
        _scroll = Math.Clamp(_scroll, 0, _maxScroll);
        int colW = (r.Width - this.Px(32) - this.Px(16)) / 2;

        for (int i = 0; i < _data.Rows.Count; i++)
        {
            int rowIndex = i / 2 - _scroll;
            if (rowIndex < 0 || rowIndex >= visible) continue;

            var item = _data.Rows[i];
            int x = px + (i % 2) * (colW + this.Px(16)), y = top + rowIndex * rowH;

            // área clicável do canal (fixar / soltar)
            var area = new Rectangle(x - this.Px(8), y, colW + this.Px(16), rowH);
            string id = "c:" + item.Name;
            bool hot = _hoverId == id;
            if (hot || item.PinSlot > 0)
            {
                using var path = Theme.Round(area, this.Px(8));
                using var fill = new SolidBrush(item.PinSlot > 0 ? Color.FromArgb(46, TwitchPurple) : Theme.SurfaceHover);
                g.FillPath(fill, path);
            }
            _hits.Add((area, id));

            // marcador: número do player (escolhido) ou bolinha de estado
            int mark = this.Px(16);
            if (item.PinSlot > 0)
            {
                var badge = new Rectangle(x, y + (rowH - mark) / 2, mark, mark);
                using (var path = Theme.Round(badge, this.Px(5)))
                using (var fill = new SolidBrush(TwitchPurple))
                    g.FillPath(fill, path);
                Draw(g, item.PinSlot.ToString(), Theme.Small, Color.White, badge, FlagsCenter);
            }
            else
            {
                Color dotColor = item.Live == true ? Theme.Ok : item.Live == false ? Theme.BorderStrong : Theme.Warn;
                int d = this.Px(8);
                using var dot = new SolidBrush(dotColor);
                g.FillEllipse(dot, x + (mark - d) / 2, y + (rowH - d) / 2, d, d);
            }

            string status = item.Watching ? "assistindo" : item.Live == true ? "ao vivo" : item.Live == false ? "offline" : "…";
            Color statusColor = item.Watching ? TwitchPurple : item.Live == true ? Theme.Ok : Theme.Muted;
            int sw = W(status, Theme.Small);
            Draw(g, status, Theme.Small, statusColor, R(x + colW - sw - 2, y, sw + 4, rowH), FlagsRight);

            string extra = string.Join(" · ", new[] { item.Watched, item.Balance }.Where(t => t.Length > 0));
            int ew = extra.Length == 0 ? 0 : W(extra, Theme.Small) + this.Px(10);
            if (ew > 0)
                Draw(g, extra, Theme.Small, Theme.Muted, R(x + colW - sw - this.Px(12) - ew, y, ew, rowH), FlagsRight);

            int nameX = x + mark + this.Px(8);
            int nameW = colW - mark - this.Px(8) - sw - this.Px(12) - ew;
            Draw(g, item.Name, item.PinSlot > 0 ? Theme.UiBold : Theme.Ui,
                item.Live == false && item.PinSlot == 0 ? Theme.Muted : Theme.Fg, R(nameX, y, nameW, rowH), FlagsLeft);
        }

        g.Restore(saved);
    }
}
