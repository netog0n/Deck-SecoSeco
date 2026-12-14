using System.Drawing.Drawing2D;

namespace DeckSecoSeco;

internal sealed record AccountInfo(
    string Name, string Label, Color BaseColor, PaneState State, string StatusText, string OnlineFor, int Drops24h,
    string GameName);

internal sealed record ActivityEntry(DateTime Time, string Text, Color Color);

/// <summary>Tudo o que o painel precisa para desenhar uma tela.</summary>
internal sealed class DashboardData
{
    public int Online { get; init; }
    public int Total { get; init; } = 4;
    public string SessionText { get; init; } = "0h00";
    public int Drops24h { get; init; }
    public bool HuntOn { get; init; }
    public bool Muted { get; init; }
    public bool AutoRecover { get; init; }
    public IReadOnlyList<AccountInfo> Accounts { get; init; } = Array.Empty<AccountInfo>();

    public bool HasCpu { get; init; }
    public double Cpu { get; init; }
    public int Cores { get; init; } = 1;
    public long AppBytes { get; init; }
    public long WebBytes { get; init; }
    public long TotalBytes { get; init; }
    public long RamBytes => AppBytes + WebBytes;
    public IReadOnlyList<double> CpuHistory { get; init; } = Array.Empty<double>();

    public IReadOnlyList<ActivityEntry> Activity { get; init; } = Array.Empty<ActivityEntry>();
}

/// <summary>
/// Painel inicial. Desenhado inteiro à mão, numa única superfície, e só redesenhado quando está visível:
/// é o "modo leve", em que as contas ficam ocultas (sem renderizar) e continuam rodando em segundo plano.
/// </summary>
internal sealed class DashboardPanel : PaintControl
{
    private const TextFormatFlags FlagsLeft = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
    private const TextFormatFlags FlagsRight = TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
    private const TextFormatFlags FlagsCenter = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
    private const TextFormatFlags FlagsWrap = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPadding | TextFormatFlags.WordBreak;

    private static readonly Color ProgramColor = Color.FromArgb(124, 146, 255);

    private readonly List<(Rectangle Rect, string Id)> _hits = new();
    private DashboardData _data = new();
    private Func<int, Image?>? _photoProvider;
    private string? _hoverId;

    public event Action<int>? AccountClicked;
    public event Action<string>? ToggleClicked;

    public DashboardPanel()
    {
        BackColor = Theme.Bg;
    }

    public void SetData(DashboardData data)
    {
        _data = data;
        Invalidate();
    }

    /// <summary>De onde vêm as fotos dos quadrados (lidas na hora de desenhar, então nunca ficam velhas).</summary>
    public void SetPhotoProvider(Func<int, Image?> provider) => _photoProvider = provider;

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
        if (e.Button != MouseButtons.Left || _hoverId is null) return;

        if (_hoverId.StartsWith("a:", StringComparison.Ordinal) && int.TryParse(_hoverId[2..], out int index))
            AccountClicked?.Invoke(index);
        else if (_hoverId.StartsWith("t:", StringComparison.Ordinal))
            ToggleClicked?.Invoke(_hoverId[2..]);
    }

    // ------------------------------------------------------------------ utilidades de desenho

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

    private static string Pct(double v) => v.ToString("0.0").Replace('.', ',') + "%";

    private static string FmtBytes(long bytes)
    {
        double gb = bytes / 1073741824.0;
        if (gb >= 1) return (gb >= 10 ? gb.ToString("0") : gb.ToString("0.0")).Replace('.', ',') + " GB";
        return (bytes / 1048576.0).ToString("0") + " MB";
    }

    // ------------------------------------------------------------------ pintura

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        _hits.Clear();

        int pad = this.Px(20), gap = this.Px(14), titleH = this.Px(28);
        int w = Width - pad * 2;
        if (w < this.Px(500)) return;

        int heroH = Math.Clamp((int)(Height * 0.34), this.Px(176), this.Px(224));
        var hero = new Rectangle(pad, pad, w, heroH);
        DrawHero(g, hero);

        int top = hero.Bottom + gap;
        int lowerH = Height - top - pad;
        if (lowerH < this.Px(120)) return;

        int cols = w - gap * 2;
        int accW = cols * 50 / 100, monW = cols * 27 / 100, actW = cols - accW - monW;
        DrawAccounts(g, new Rectangle(pad, top, accW, lowerH), titleH);
        DrawMonitor(g, new Rectangle(pad + accW + gap, top, monW, lowerH), titleH);
        DrawActivity(g, new Rectangle(pad + accW + gap + monW + gap, top, actW, lowerH), titleH);
    }

    // ---- topo: resumo

    private void DrawHero(Graphics g, Rectangle hero)
    {
        DrawCard(g, hero, Theme.Surface, Theme.Border, 16);

        // brilho verde suave atrás da marca
        var saved = g.Save();
        using (var clip = Theme.Round(hero, this.Px(16))) g.SetClip(clip);
        var glow = new Rectangle(hero.Right - this.Px(380), hero.Y - this.Px(90), this.Px(440), hero.Height + this.Px(180));
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(glow);
            using var pg = new PathGradientBrush(gp)
            {
                CenterColor = Color.FromArgb(64, Theme.Accent),
                SurroundColors = new[] { Color.FromArgb(0, Theme.Accent) }
            };
            g.FillPath(pg, gp);
        }
        g.Restore(saved);

        int online = _data.Online;
        int total = Math.Max(1, _data.Total);
        int lx = hero.X + this.Px(28);
        int leftW = hero.Width * 62 / 100 - this.Px(28);

        string title = online == total ? "Tudo rodando"
            : online == 0 ? "Nenhuma conta online"
            : total - online == 1 ? "1 conta com problema"
            : $"{total - online} contas com problema";
        Draw(g, title, Theme.Huge, Theme.Fg, R(lx, hero.Y + this.Px(14), leftW, this.Px(38)), FlagsLeft);
        Draw(g, "Modo leve ativo · as contas continuam rodando em segundo plano", Theme.Ui, Theme.Muted,
            R(lx, hero.Y + this.Px(52), leftW, this.Px(20)), FlagsLeft);

        // cartões de números
        int sg = this.Px(10), cardH = this.Px(72);
        int cw = (leftW - sg * 3) / 4;
        int cy = hero.Bottom - this.Px(16) - cardH;
        var stats = new (IconKind Icon, string Label, string Value, string Sub, Color Color)[]
        {
            (IconKind.Grid, "Contas", online.ToString(), $"de {total} online",
                online == total ? Theme.Ok : online == 0 ? Theme.Bad : Theme.Warn),
            (IconKind.Clock, "Sessão", _data.SessionText, "sem parar", Theme.Fg),
            (IconKind.Pulse, "Quedas", _data.Drops24h.ToString(), "recuperadas · 24h", Theme.Fg),
            (IconKind.Target, "/hunt", _data.HuntOn ? "Ligada" : "Desligada", "extensão",
                _data.HuntOn ? Theme.Ok : Theme.Muted)
        };
        for (int i = 0; i < stats.Length; i++)
        {
            var s = stats[i];
            var r = new Rectangle(lx + i * (cw + sg), cy, cw, cardH);
            DrawCard(g, r, Theme.Field, Theme.Border, 12);

            int ix = r.X + this.Px(12), innerW = cw - this.Px(24);
            Icons.Draw(g, s.Icon, new RectangleF(ix, r.Y + this.Px(11), this.Px(13), this.Px(13)), Theme.Muted, 1.3f);
            Draw(g, s.Label, Theme.Small, Theme.Muted, R(ix + this.Px(19), r.Y + this.Px(8), innerW - this.Px(19), this.Px(18)), FlagsLeft);

            Font valueFont = W(s.Value, Theme.Big) <= innerW ? Theme.Big : Theme.UiBold;
            Draw(g, s.Value, valueFont, s.Color, R(ix, r.Y + this.Px(26), innerW, this.Px(26)), FlagsLeft);
            Draw(g, s.Sub, Theme.Small, Theme.Muted, R(ix, r.Y + this.Px(52), innerW, this.Px(16)), FlagsLeft);
        }

        // marca + interruptores rápidos
        int artX = hero.X + hero.Width * 66 / 100;
        int artW = hero.Right - this.Px(24) - artX;
        int mark = this.Px(64);
        Icons.DrawBrandMark(g, new RectangleF(artX + (artW - mark) / 2f, hero.Y + this.Px(16), mark, mark));

        int th = this.Px(30), tg = this.Px(6);
        int y2 = hero.Bottom - this.Px(14) - th, y1 = y2 - tg - th;
        DrawToggle(g, new Rectangle(artX, y1, artW, th), "Silenciar áudio", _data.Muted, "t:mute");
        DrawToggle(g, new Rectangle(artX, y2, artW, th), "Reconexão automática", _data.AutoRecover, "t:recover");
    }

    private void DrawToggle(Graphics g, Rectangle r, string label, bool on, string id)
    {
        bool hot = _hoverId == id;
        DrawCard(g, r, hot ? Theme.SurfaceHover : Theme.Field, hot ? Theme.BorderStrong : Theme.Border, 10);
        Draw(g, label, Theme.Ui, Theme.Fg, R(r.X + this.Px(12), r.Y, r.Width - this.Px(64), r.Height), FlagsLeft);

        var track = new Rectangle(r.Right - this.Px(12) - this.Px(34), r.Y + (r.Height - this.Px(18)) / 2, this.Px(34), this.Px(18));
        using (var path = Theme.Round(track, track.Height / 2))
        using (var b = new SolidBrush(on ? Theme.Accent : Theme.Border))
            g.FillPath(b, path);

        int d = track.Height - this.Px(6);
        int kx = on ? track.Right - this.Px(3) - d : track.X + this.Px(3);
        using (var knob = new SolidBrush(on ? Color.White : Theme.Muted))
            g.FillEllipse(knob, kx, track.Y + this.Px(3), d, d);

        _hits.Add((r, id));
    }

    // ---- esquerda: contas

    private void DrawAccounts(Graphics g, Rectangle area, int titleH)
    {
        int tw = W("Resumo das contas", Theme.Brand);
        Draw(g, "Resumo das contas", Theme.Brand, Theme.Fg, R(area.X, area.Y, tw + 4, titleH), FlagsLeft);
        Draw(g, $"{_data.Online} de {_data.Total} online", Theme.Small, Theme.Muted,
            R(area.X + tw + this.Px(10), area.Y + 2, area.Width - tw - this.Px(10), titleH), FlagsLeft);

        int count = Math.Min(_data.Accounts.Count, 8);
        int rows = Math.Max(1, (count + 1) / 2);
        int gap = this.Px(12);
        int ch = Math.Clamp((area.Height - titleH - gap * (rows - 1)) / rows, this.Px(58), this.Px(124));
        bool compact = ch < this.Px(88);          // muitas contas: cartões mais baixos, sem as etiquetas
        int cw = (area.Width - gap) / 2;

        for (int i = 0; i < count; i++)
        {
            var a = _data.Accounts[i];
            var r = new Rectangle(area.X + (i % 2) * (cw + gap), area.Y + titleH + (i / 2) * (ch + gap), cw, ch);
            string id = "a:" + i;
            bool hot = _hoverId == id;
            DrawCard(g, r, hot ? Theme.SurfaceHover : Theme.Surface, hot ? Theme.Accent : Theme.Border, 12);

            int size = this.Px(compact ? 28 : 32);
            var avatar = new Rectangle(r.X + this.Px(12), compact ? r.Y + (ch - size) / 2 : r.Y + this.Px(14), size, size);
            DrawAvatar(g, avatar, i, a);

            int tx = avatar.Right + this.Px(10), tr = r.Right - this.Px(12);
            int nameY = compact ? r.Y + (ch - this.Px(38)) / 2 : r.Y + this.Px(12);

            string tag = hot ? "Abrir ›" : a.GameName;
            int tagW = tag.Length == 0 ? 0 : Math.Min(W(tag, Theme.Small) + 4, (tr - tx) / 2);
            Draw(g, a.Name, Theme.UiBold, Theme.Fg, R(tx, nameY, tr - tx - tagW - (tagW > 0 ? this.Px(6) : 0), this.Px(18)), FlagsLeft);
            if (tagW > 0)
                Draw(g, tag, Theme.Small, hot ? Theme.Accent : Theme.Muted, R(tr - tagW, nameY, tagW, this.Px(18)), FlagsRight);

            int statusY = nameY + this.Px(compact ? 20 : 24), d = this.Px(7);
            using (var dot = new SolidBrush(Theme.StateColor(a.State)))
                g.FillEllipse(dot, tx, statusY + (this.Px(16) - d) / 2, d, d);
            Draw(g, a.StatusText, Theme.Small, a.State == PaneState.Online ? Theme.Muted : Theme.StateColor(a.State),
                R(tx + d + this.Px(6), statusY, tr - tx - d - this.Px(6), this.Px(16)), FlagsLeft);

            if (!compact)
            {
                int chipY = r.Bottom - this.Px(14) - this.Px(22), cx = r.X + this.Px(14), maxRight = r.Right - this.Px(10);
                cx += DrawChip(g, cx, chipY, a.OnlineFor.Length == 0 ? "—" : a.OnlineFor, IconKind.Clock, maxRight);
                if (cx > r.X + this.Px(14)) cx += this.Px(6);
                DrawChip(g, cx, chipY, $"{a.Drops24h} {(a.Drops24h == 1 ? "queda" : "quedas")}", IconKind.Pulse, maxRight);
            }

            _hits.Add((r, id));
        }
    }

    private void DrawAvatar(Graphics g, Rectangle r, int index, AccountInfo a)
    {
        using var path = Theme.Round(r, this.Px(9));
        using (var b = new SolidBrush(a.BaseColor)) g.FillPath(b, path);

        Image? photo = null;
        try { photo = _photoProvider?.Invoke(index); } catch { /* foto indisponível */ }

        if (photo is not null)
        {
            var saved = g.Save();
            g.SetClip(path);
            try { g.DrawImage(photo, r); } catch { /* imagem inválida: fica só a cor */ }
            g.Restore(saved);
        }
        else
        {
            Draw(g, a.Label, Theme.UiBold, Color.White, r, FlagsCenter);
        }
    }

    /// <summary>Etiqueta pequena com ícone. Devolve a largura usada (0 se não couber).</summary>
    private int DrawChip(Graphics g, int x, int y, string text, IconKind icon, int maxRight)
    {
        int ic = this.Px(12), padX = this.Px(8), gap = this.Px(5);
        int tw = W(text, Theme.Small);
        int w = padX + ic + gap + tw + padX;
        if (x + w > maxRight) return 0;

        var r = new Rectangle(x, y, w, this.Px(22));
        DrawCard(g, r, Theme.Field, Theme.Border, 8);
        Icons.Draw(g, icon, new RectangleF(x + padX, y + (r.Height - ic) / 2f, ic, ic), Theme.Muted, 1.2f);
        Draw(g, text, Theme.Small, Theme.Fg, R(x + padX + ic + gap, y, tw + 4, r.Height), FlagsLeft);
        return w;
    }

    // ---- meio: monitor

    private void DrawMonitor(Graphics g, Rectangle area, int titleH)
    {
        int tw = W("Monitor", Theme.Brand);
        Draw(g, "Monitor", Theme.Brand, Theme.Fg, R(area.X, area.Y, tw + 4, titleH), FlagsLeft);

        const string live = "ao vivo · 2 s";
        int lw = W(live, Theme.Small), dot = this.Px(7);
        Draw(g, live, Theme.Small, Theme.Muted, R(area.Right - lw - 2, area.Y, lw + 4, titleH), FlagsLeft);
        using (var b = new SolidBrush(Theme.Ok))
            g.FillEllipse(b, area.Right - lw - dot - this.Px(8), area.Y + (titleH - dot) / 2, dot, dot);

        var card = new Rectangle(area.X, area.Y + titleH, area.Width, area.Height - titleH);
        DrawCard(g, card, Theme.Surface, Theme.Border, 14);

        var saved = g.Save();
        using (var clip = Theme.Round(card, this.Px(14))) g.SetClip(clip);

        int pad = this.Px(12), inner = card.Width - pad * 2, gg = this.Px(8);
        int gw = (inner - gg) / 2, y = card.Y + pad;
        bool roomy = card.Height >= this.Px(268);
        int gaugeH = this.Px(roomy ? 126 : 116);

        double ramPct = _data.TotalBytes > 0 ? _data.RamBytes * 100.0 / _data.TotalBytes : 0;
        DrawGauge(g, new Rectangle(card.X + pad, y, gw, gaugeH), _data.HasCpu ? _data.Cpu : 0,
            _data.HasCpu ? Pct(_data.Cpu) : "…", "CPU", $"dos {_data.Cores} núcleos", Theme.Accent);
        DrawGauge(g, new Rectangle(card.X + pad + gw + gg, y, gw, gaugeH), ramPct,
            FmtBytes(_data.RamBytes), "RAM", $"{Pct(ramPct)} de {FmtBytes(_data.TotalBytes)}",
            ramPct > 92 ? Theme.Bad : ramPct > 80 ? Theme.Warn : Theme.Accent);
        y += gaugeH + gg;

        if (roomy)
        {
            DrawSparkline(g, new Rectangle(card.X + pad, y, inner, this.Px(44)));
            y += this.Px(44) + gg;
        }

        Draw(g, "Para onde vai a memória", Theme.Small, Theme.Muted, R(card.X + pad, y, inner, this.Px(16)), FlagsLeft);
        y += this.Px(21);

        long total = Math.Max(1, _data.WebBytes + _data.AppBytes);
        int barH = this.Px(8);
        var bar = new Rectangle(card.X + pad, y, inner, barH);
        using (var path = Theme.Round(bar, barH / 2))
        {
            using (var back = new SolidBrush(Theme.Border)) g.FillPath(back, path);
            var inside = g.Save();
            g.SetClip(path);
            int webW = (int)(bar.Width * (_data.WebBytes / (double)total));
            using (var web = new SolidBrush(Theme.Accent)) g.FillRectangle(web, bar.X, bar.Y, webW, bar.Height);
            using (var app = new SolidBrush(ProgramColor)) g.FillRectangle(app, bar.X + webW, bar.Y, bar.Width - webW, bar.Height);
            g.Restore(inside);
        }
        y += barH + this.Px(9);

        DrawLegend(g, card.X + pad, y, inner, Theme.Accent, "Contas (WebView2)", FmtBytes(_data.WebBytes));
        DrawLegend(g, card.X + pad, y + this.Px(19), inner, ProgramColor, "Programa", FmtBytes(_data.AppBytes));

        g.Restore(saved);
    }

    private void DrawGauge(Graphics g, Rectangle r, double pct, string center, string label, string sub, Color color)
    {
        DrawCard(g, r, Theme.Field, Theme.Border, 12);

        int dia = Math.Min(r.Width - this.Px(24), this.Px(70));
        var box = new Rectangle(r.X + (r.Width - dia) / 2, r.Y + this.Px(10), dia, dia);
        int th = this.Px(7);
        var arc = Rectangle.Inflate(box, -th / 2, -th / 2);

        using (var track = new Pen(Theme.Border, th) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(track, arc, 135, 270);
        if (pct > 0.3)
        {
            float sweep = (float)Math.Max(4, 270 * Math.Min(100, pct) / 100);
            using var value = new Pen(color, th) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(value, arc, 135, sweep);
        }

        Font font = W(center, Theme.UiBold) <= dia - th * 2 ? Theme.UiBold : Theme.Small;
        Draw(g, center, font, Theme.Fg, box, FlagsCenter);
        Draw(g, label, Theme.UiBold, Theme.Fg, R(r.X, box.Bottom + this.Px(2), r.Width, this.Px(16)), FlagsCenter);
        Draw(g, sub, Theme.Small, Theme.Muted, R(r.X + 2, box.Bottom + this.Px(18), r.Width - 4, this.Px(15)), FlagsCenter);
    }

    private void DrawSparkline(Graphics g, Rectangle r)
    {
        DrawCard(g, r, Theme.Field, Theme.Border, 10);
        var history = _data.CpuHistory;
        if (history.Count < 2)
        {
            Draw(g, "coletando dados…", Theme.Small, Theme.Muted, r, FlagsCenter);
            return;
        }

        var area = Rectangle.Inflate(r, -this.Px(8), -this.Px(8));
        double max = Math.Clamp(history.Max() * 1.4, 10, 100);
        var points = new PointF[history.Count];
        for (int i = 0; i < history.Count; i++)
        {
            points[i] = new PointF(
                area.X + area.Width * i / (float)(history.Count - 1),
                area.Bottom - (float)(history[i] / max * area.Height));
        }

        var polygon = points.Concat(new[] { new PointF(area.Right, area.Bottom), new PointF(area.X, area.Bottom) }).ToArray();
        using (var fill = new SolidBrush(Color.FromArgb(46, Theme.Accent))) g.FillPolygon(fill, polygon);
        using (var line = new Pen(Theme.Accent, 1.6f) { LineJoin = LineJoin.Round }) g.DrawLines(line, points);
    }

    private void DrawLegend(Graphics g, int x, int y, int width, Color color, string name, string value)
    {
        int d = this.Px(8), rowH = this.Px(16);
        using (var b = new SolidBrush(color)) g.FillEllipse(b, x, y + (rowH - d) / 2, d, d);

        int vw = W(value, Theme.UiBold);
        Draw(g, name, Theme.Small, Theme.Muted, R(x + d + this.Px(7), y, width - d - vw - this.Px(16), rowH), FlagsLeft);
        Draw(g, value, Theme.UiBold, Theme.Fg, R(x + width - vw - 2, y, vw + 4, rowH), FlagsLeft);
    }

    // ---- direita: atividade

    private void DrawActivity(Graphics g, Rectangle area, int titleH)
    {
        int tw = W("Atividade", Theme.Brand);
        Draw(g, "Atividade", Theme.Brand, Theme.Fg, R(area.X, area.Y, tw + 4, titleH), FlagsLeft);

        var card = new Rectangle(area.X, area.Y + titleH, area.Width, area.Height - titleH);
        DrawCard(g, card, Theme.Surface, Theme.Border, 14);

        var saved = g.Save();
        using (var clip = Theme.Round(card, this.Px(14))) g.SetClip(clip);

        int pad = this.Px(14), rowH = this.Px(38);
        var list = _data.Activity;
        if (list.Count == 0)
        {
            Draw(g, "Nenhum evento ainda. Tudo tranquilo.", Theme.Small, Theme.Muted,
                Rectangle.Inflate(card, -pad, -pad), FlagsWrap);
        }
        else
        {
            int rows = Math.Max(1, (card.Height - pad) / rowH);
            using var sep = new Pen(Theme.Border);
            for (int i = 0; i < Math.Min(rows, list.Count); i++)
            {
                var entry = list[i];
                int y = card.Y + pad / 2 + i * rowH;
                int d = this.Px(8), x = card.X + pad;

                using (var dot = new SolidBrush(entry.Color)) g.FillEllipse(dot, x, y + this.Px(5) + (this.Px(18) - d) / 2, d, d);
                Draw(g, entry.Text, Theme.Ui, Theme.Fg, R(x + d + this.Px(8), y + this.Px(5), card.Width - pad * 2 - d - this.Px(8), this.Px(18)), FlagsLeft);
                Draw(g, entry.Time.ToLocalTime().ToString("HH:mm"), Theme.Small, Theme.Muted,
                    R(x + d + this.Px(8), y + this.Px(21), card.Width - pad * 2 - d - this.Px(8), this.Px(14)), FlagsLeft);

                if (i < Math.Min(rows, list.Count) - 1)
                    g.DrawLine(sep, x, y + rowH - 1, card.Right - pad, y + rowH - 1);
            }
        }

        g.Restore(saved);
    }
}
