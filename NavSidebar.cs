using System.Drawing.Drawing2D;

namespace DeckSecoSeco;

internal sealed record NavGame(string Id, string Name, int Online, int Total, Color Color, bool Active);

/// <summary>Linha "Twitch" da seção FARMING: texto à direita (ex.: "assistindo 2") e cor dele.</summary>
internal sealed record NavFarm(string Sub, Color SubColor, bool Active);

/// <summary>
/// Menu da esquerda: "Início", a lista "Meus jogos" com o botão + e, abaixo do jogo selecionado,
/// os quadrados das contas dele (os mesmos AccountTile, com foto e menu de clique direito).
/// </summary>
internal sealed class NavSidebar : PaintControl
{
    private readonly List<(Rectangle Rect, string Id)> _hits = new();
    private readonly List<(NavGame Game, Rectangle Rect)> _gameRects = new();

    private IReadOnlyList<NavGame> _games = Array.Empty<NavGame>();
    private AccountTile[] _tiles = Array.Empty<AccountTile>();
    private bool _homeActive;
    private int _tileCount;
    private string? _hoverId;
    private Rectangle _homeRect, _headerRect, _plusRect, _farmHeader, _farmRect;
    private NavFarm? _farm;

    public event Action? HomeClicked;
    public event Action? AddClicked;
    public event Action<string>? GameClicked;
    public event Action<string, Point>? GameRightClicked;
    public event Action? BlankRightClicked;
    public event Action? FarmClicked;

    public NavSidebar()
    {
        BackColor = Theme.Bar;
    }

    /// <summary>Os quadrados viram filhos do menu; ele os posiciona sob o jogo selecionado.</summary>
    public void AttachTiles(AccountTile[] tiles)
    {
        _tiles = tiles;
        foreach (var tile in tiles)
        {
            tile.ShowBar = false;
            tile.Visible = false;
            Controls.Add(tile);
        }
    }

    public void SetModel(IReadOnlyList<NavGame> games, bool homeActive, int tileCount, NavFarm? farm = null)
    {
        _games = games;
        _homeActive = homeActive;
        _tileCount = tileCount;
        _farm = farm;
        Relayout();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Relayout();
    }

    /// <summary>Calcula as áreas clicáveis e posiciona os quadrados das contas.</summary>
    public void Relayout()
    {
        _hits.Clear();
        _gameRects.Clear();

        int pad = this.Px(12), w = Math.Max(10, Width - pad * 2), y = this.Px(14);

        _homeRect = new Rectangle(pad, y, w, this.Px(38));
        _hits.Add((_homeRect, "home"));
        y = _homeRect.Bottom + this.Px(20);

        _headerRect = new Rectangle(pad + this.Px(6), y, w - this.Px(6), this.Px(22));
        _plusRect = new Rectangle(Width - pad - this.Px(22), y, this.Px(22), this.Px(22));
        _hits.Add((_plusRect, "add"));
        y = _headerRect.Bottom + this.Px(6);

        int tile = this.Px(48);
        int perRow = Math.Max(1, w / tile);
        bool placed = false;

        foreach (var game in _games)
        {
            var rect = new Rectangle(pad, y, w, this.Px(42));
            _gameRects.Add((game, rect));
            _hits.Add((rect, "g:" + game.Id));
            y = rect.Bottom + this.Px(4);

            if (!game.Active) continue;
            placed = true;
            int rows = (_tileCount + perRow - 1) / perRow;
            for (int i = 0; i < _tiles.Length; i++)
            {
                var t = _tiles[i];
                if (i < _tileCount)
                {
                    t.SetBounds(pad + (i % perRow) * tile, y + (i / perRow) * tile, tile, tile);
                    t.Visible = true;
                }
                else
                {
                    t.Visible = false;
                }
            }
            y += rows * tile + this.Px(8);
        }

        if (!placed)
            foreach (var t in _tiles) t.Visible = false;

        // seção FARMING, logo abaixo dos jogos
        _farmHeader = Rectangle.Empty;
        _farmRect = Rectangle.Empty;
        if (_farm is not null)
        {
            y += this.Px(10);
            _farmHeader = new Rectangle(pad + this.Px(6), y, w - this.Px(6), this.Px(22));
            y = _farmHeader.Bottom + this.Px(6);
            _farmRect = new Rectangle(pad, y, w, this.Px(42));
            _hits.Add((_farmRect, "farm"));
        }
    }

    // ------------------------------------------------------------------ mouse

    private string? HitAt(Point p)
    {
        foreach (var (rect, id) in _hits)
            if (rect.Contains(p)) return id;
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        string? id = HitAt(e.Location);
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
        if (e.Button != MouseButtons.Left) return;

        string? id = HitAt(e.Location);
        if (id == "home") HomeClicked?.Invoke();
        else if (id == "add") AddClicked?.Invoke();
        else if (id == "farm") FarmClicked?.Invoke();
        else if (id is not null && id.StartsWith("g:", StringComparison.Ordinal)) GameClicked?.Invoke(id[2..]);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Right) return;

        string? id = HitAt(e.Location);
        if (id is not null && id.StartsWith("g:", StringComparison.Ordinal))
            GameRightClicked?.Invoke(id[2..], PointToScreen(e.Location));
        else
            BlankRightClicked?.Invoke();
    }

    // ------------------------------------------------------------------ pintura

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var line = new Pen(Theme.Border))
            g.DrawLine(line, Width - 1, 0, Width - 1, Height);

        const TextFormatFlags left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                     TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

        // ---- Início
        DrawRow(g, _homeRect, _homeActive, _hoverId == "home");
        int ic = this.Px(16);
        Icons.Draw(g, IconKind.Home, new RectangleF(_homeRect.X + this.Px(12), _homeRect.Y + (_homeRect.Height - ic) / 2f, ic, ic),
            _homeActive ? Theme.Accent : Theme.Muted, 1.5f);
        TextRenderer.DrawText(g, "Início", Theme.UiBold,
            new Rectangle(_homeRect.X + this.Px(38), _homeRect.Y, Math.Max(1, _homeRect.Width - this.Px(48)), _homeRect.Height),
            Theme.Fg, left);

        // ---- cabeçalho "Meus jogos" + botão +
        TextRenderer.DrawText(g, "MEUS JOGOS", Theme.Small,
            new Rectangle(_headerRect.X, _headerRect.Y, Math.Max(1, _headerRect.Width - this.Px(28)), _headerRect.Height),
            Theme.Muted, left);

        bool plusHot = _hoverId == "add";
        using (var path = Theme.Round(_plusRect, this.Px(6)))
        {
            if (plusHot)
            {
                using var fill = new SolidBrush(Theme.SurfaceHover);
                g.FillPath(fill, path);
            }
            using var border = new Pen(plusHot ? Theme.Accent : Theme.Border);
            g.DrawPath(border, path);
        }
        using (var plus = new Pen(plusHot ? Theme.Accent : Theme.Muted, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            float cx = _plusRect.X + _plusRect.Width / 2f, cy = _plusRect.Y + _plusRect.Height / 2f, h = this.Px(5);
            g.DrawLine(plus, cx - h, cy, cx + h, cy);
            g.DrawLine(plus, cx, cy - h, cx, cy + h);
        }

        // ---- jogos
        foreach (var (game, rect) in _gameRects)
        {
            bool hot = _hoverId == "g:" + game.Id;
            DrawRow(g, rect, game.Active, hot);

            int av = this.Px(26);
            var avatar = new Rectangle(rect.X + this.Px(8), rect.Y + (rect.Height - av) / 2, av, av);
            using (var path = Theme.Round(avatar, this.Px(8)))
            using (var brush = new SolidBrush(game.Color))
                g.FillPath(brush, path);
            string initial = game.Name.Length > 0 ? game.Name[..1].ToUpperInvariant() : "?";
            TextRenderer.DrawText(g, initial, Theme.UiBold, avatar, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            string count = $"{game.Online}/{game.Total}";
            int cw = TextRenderer.MeasureText(count, Theme.Small, Unbounded, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            Color countColor = game.Total > 0 && game.Online == game.Total ? Theme.Ok : game.Online == 0 ? Theme.Bad : Theme.Warn;
            TextRenderer.DrawText(g, count, Theme.Small,
                new Rectangle(rect.Right - this.Px(10) - cw, rect.Y, cw + 4, rect.Height), countColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

            int nameX = avatar.Right + this.Px(10);
            TextRenderer.DrawText(g, game.Name, Theme.UiBold,
                new Rectangle(nameX, rect.Y, Math.Max(1, rect.Right - this.Px(10) - cw - this.Px(8) - nameX), rect.Height),
                Theme.Fg, left);
        }

        // ---- farming
        if (_farm is not null && !_farmRect.IsEmpty)
        {
            TextRenderer.DrawText(g, "FARMING", Theme.Small,
                new Rectangle(_farmHeader.X, _farmHeader.Y, Math.Max(1, _farmHeader.Width), _farmHeader.Height),
                Theme.Muted, left);

            DrawRow(g, _farmRect, _farm.Active, _hoverId == "farm");

            int fav = this.Px(26);
            var favRect = new Rectangle(_farmRect.X + this.Px(8), _farmRect.Y + (_farmRect.Height - fav) / 2, fav, fav);
            using (var path = Theme.Round(favRect, this.Px(8)))
            using (var brush = new SolidBrush(Color.FromArgb(145, 70, 255)))
                g.FillPath(brush, path);
            TextRenderer.DrawText(g, "T", Theme.UiBold, favRect, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int subW = TextRenderer.MeasureText(_farm.Sub, Theme.Small, Unbounded,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            TextRenderer.DrawText(g, _farm.Sub, Theme.Small,
                new Rectangle(_farmRect.Right - this.Px(10) - subW, _farmRect.Y, subW + 4, _farmRect.Height), _farm.SubColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

            int favNameX = favRect.Right + this.Px(10);
            TextRenderer.DrawText(g, "Twitch", Theme.UiBold,
                new Rectangle(favNameX, _farmRect.Y, Math.Max(1, _farmRect.Right - this.Px(10) - subW - this.Px(8) - favNameX), _farmRect.Height),
                Theme.Fg, left);
        }
    }

    private void DrawRow(Graphics g, Rectangle r, bool active, bool hot)
    {
        if (!active && !hot) return;
        using var path = Theme.Round(r, this.Px(10));
        using (var fill = new SolidBrush(active ? Theme.AccentBg : Theme.SurfaceHover)) g.FillPath(fill, path);
        if (active)
            using (var line = new Pen(Theme.Accent)) g.DrawPath(line, path);
    }
}
