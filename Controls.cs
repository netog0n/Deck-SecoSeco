using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace DeckSecoSeco;

/// <summary>Base dos controles desenhados à mão: duplo buffer, sem foco e estado de mouse.</summary>
internal abstract class PaintControl : Control
{
    protected bool Hover { get; private set; }
    protected bool Pressed { get; private set; }

    protected PaintControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Font = Theme.Ui;
        BackColor = Theme.Bar;
    }

    protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover = false; Pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected static readonly Size Unbounded = new(int.MaxValue, int.MaxValue);
}

internal enum ChipStyle { Outline, Ghost, Primary, Danger }

/// <summary>Botão arredondado com ícone vetorial opcional. Outline = contorno, Ghost = sem fundo, Primary = verde.</summary>
internal sealed class ChipButton : PaintControl
{
    private const TextFormatFlags Measure = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

    private bool _active, _chevron;
    private IconKind _icon;
    private ChipStyle _style;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active
    {
        get => _active;
        set { if (_active != value) { _active = value; Invalidate(); } }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IconKind Icon
    {
        get => _icon;
        set { _icon = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Chevron
    {
        get => _chevron;
        set { _chevron = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ChipStyle Style
    {
        get => _style;
        set { _style = value; Invalidate(); }
    }

    public ChipButton()
    {
        Cursor = Cursors.Hand;
        Height = 32;
    }

    private int ContentWidth(string text)
    {
        int w = 0, icon = this.Px(15), gap = this.Px(7);
        if (_icon != IconKind.None) w += icon;
        if (!string.IsNullOrEmpty(text))
        {
            if (w > 0) w += gap;
            w += TextRenderer.MeasureText(text, Font, Unbounded, Measure).Width;
        }
        if (_chevron) w += this.Px(6) + this.Px(11);
        return w;
    }

    /// <summary>Largura necessária para exibir `text` neste botão.</summary>
    public int WidthFor(string text)
        => ContentWidth(text) + this.Px(string.IsNullOrEmpty(text) && !_chevron ? 20 : 30);

    public void Fit() => Width = WidthFor(Text);

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    private MouseButtons _lastButton = MouseButtons.Left;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _lastButton = e.Button;
        base.OnMouseDown(e);
    }

    // Só o botão esquerdo "clica": o direito é usado para alternar entre a conta e o painel.
    protected override void OnClick(EventArgs e)
    {
        if (_lastButton == MouseButtons.Left) base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Color fill = Color.Empty, line = Color.Empty, fg = Theme.Fg;
        switch (_style)
        {
            case ChipStyle.Primary:
                fill = Pressed ? Theme.AccentDark : Hover ? Theme.AccentHover : Theme.Accent;
                line = fill;
                fg = Theme.OnAccent;
                break;
            case ChipStyle.Danger:
                fill = Pressed || Hover ? Theme.SurfaceHover : Theme.Surface;
                line = Theme.Bad;
                fg = Theme.Bad;
                break;
            case ChipStyle.Ghost:
                if (_active) { fill = Theme.AccentBg; line = Theme.Accent; }
                else if (Pressed || Hover) fill = Theme.SurfaceHover;
                break;
            default:
                if (_active) { fill = Theme.AccentBg; line = Theme.Accent; }
                else
                {
                    fill = Pressed || Hover ? Theme.SurfaceHover : Theme.Surface;
                    line = Hover ? Theme.BorderStrong : Theme.Border;
                }
                break;
        }

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Theme.Round(r, this.Px(8)))
        {
            if (!fill.IsEmpty) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            if (!line.IsEmpty) using (var p = new Pen(line)) g.DrawPath(p, path);
        }

        Color iconColor = _style == ChipStyle.Primary ? fg : _active ? Theme.Accent : Hover ? Theme.Fg : Theme.Muted;
        int icon = this.Px(15), gap = this.Px(7), cy = Height / 2;
        int x = Math.Max(this.Px(6), (Width - ContentWidth(Text)) / 2);

        if (_icon != IconKind.None)
        {
            Icons.Draw(g, _icon, new RectangleF(x, cy - icon / 2f, icon, icon), iconColor);
            x += icon + gap;
        }
        if (!string.IsNullOrEmpty(Text))
        {
            int tw = TextRenderer.MeasureText(Text, Font, Unbounded, Measure).Width;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, tw + 4, Height), fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | Measure);
            x += tw;
        }
        if (_chevron)
        {
            x += this.Px(6);
            int c = this.Px(11);
            Icons.Draw(g, IconKind.Chevron, new RectangleF(x, cy - c / 2f, c, c), iconColor);
        }
    }
}

/// <summary>Quadrado "C1..C4" da barra lateral: foto ou cor, indicador de seleção e ponto de status.</summary>
internal sealed class AccountTile : PaintControl
{
    private bool _selected;
    private PaneState _state = PaneState.Loading;
    private Image? _tileImage;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Index { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Label { get; set; } = "C?";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowBar { get; set; } = true;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BaseColor { get; set; } = Theme.Accent;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set { if (_selected != value) { _selected = value; Invalidate(); } }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PaneState State
    {
        get => _state;
        set { if (_state != value) { _state = value; Invalidate(); } }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Image? TileImage
    {
        get => _tileImage;
        set { _tileImage?.Dispose(); _tileImage = value; Invalidate(); }
    }

    public AccountTile()
    {
        Cursor = Cursors.Hand;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tileImage?.Dispose();
        base.Dispose(disposing);
    }

    private static Color Lighten(Color c, int amount) => Color.FromArgb(
        Math.Min(255, c.R + amount), Math.Min(255, c.G + amount), Math.Min(255, c.B + amount));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int box = this.Px(42), radius = this.Px(12);
        var tile = new Rectangle((Width - box) / 2, (Height - box) / 2, box, box);

        using (var path = Theme.Round(tile, radius))
        using (var brush = new SolidBrush(Hover ? Lighten(BaseColor, 16) : BaseColor))
            g.FillPath(brush, path);

        if (_tileImage is not null)
        {
            var saved = g.Save();
            using (var clip = Theme.Round(tile, radius)) g.SetClip(clip);
            g.DrawImage(_tileImage, tile);
            if (Hover)    // a foto mantém as cores originais; só um leve brilho ao passar o mouse
                using (var glow = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                    g.FillRectangle(glow, tile);
            g.Restore(saved);
        }
        else
        {
            TextRenderer.DrawText(g, Label, Theme.UiBold, tile, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        if (_selected)
        {
            if (ShowBar)
            {
                int bw = this.Px(4), bh = this.Px(24);   // barra de seleção colada na borda esquerda
                using var bar = Theme.Round(new Rectangle(-bw, (Height - bh) / 2, bw * 2, bh), bw);
                using var barBrush = new SolidBrush(Theme.Accent);
                g.FillPath(barBrush, bar);
            }

            var ring = Rectangle.Inflate(tile, this.Px(3), this.Px(3));
            using var rp = Theme.Round(ring, radius + this.Px(3));
            using var pen = new Pen(Theme.Accent, Math.Max(2f, this.Px(2)));
            g.DrawPath(pen, rp);
        }

        int d = this.Px(11);
        var dot = new Rectangle(tile.Right - d + this.Px(3), tile.Bottom - d + this.Px(3), d, d);
        using (var halo = new SolidBrush(Theme.Bar)) g.FillEllipse(halo, Rectangle.Inflate(dot, 2, 2));
        using (var fill = new SolidBrush(Theme.StateColor(_state))) g.FillEllipse(fill, dot);
    }
}

/// <summary>Miniatura quadrada da conta (usada nos Ajustes).</summary>
internal sealed class Avatar : PaintControl
{
    private Image? _photo;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Label { get; set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BaseColor { get; set; } = Theme.Accent;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Image? Photo
    {
        get => _photo;
        set { _photo?.Dispose(); _photo = value; Invalidate(); }
    }

    public Avatar()
    {
        BackColor = Theme.Surface;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _photo?.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.Round(r, this.Px(8));
        using (var brush = new SolidBrush(BaseColor)) g.FillPath(brush, path);

        if (_photo is not null)
        {
            var saved = g.Save();
            g.SetClip(path);
            g.DrawImage(_photo, r);
            g.Restore(saved);
        }
        else
        {
            TextRenderer.DrawText(g, Label, Theme.UiBold, r, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}

/// <summary>Um indicador da barra superior: ponto ou ícone + valor + rótulo.</summary>
internal readonly record struct StatPill(Color? Dot, IconKind Icon, string Value, string Label, Color ValueColor);

/// <summary>Marca do programa à esquerda, seguida dos indicadores em "pílulas".</summary>
internal sealed class StatsBar : PaintControl
{
    private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
                                          TextFormatFlags.Left | TextFormatFlags.VerticalCenter;

    private IReadOnlyList<StatPill> _pills = Array.Empty<StatPill>();

    public void Set(IReadOnlyList<StatPill> pills)
    {
        _pills = pills;
        Invalidate();
    }

    private static int TextWidth(string text, Font font)
        => TextRenderer.MeasureText(text, font, Unbounded, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // ---- marca
        int mark = this.Px(30);
        Icons.DrawBrandMark(g, new RectangleF(0, (Height - mark) / 2f, mark, mark));
        int x = mark + this.Px(10);

        int deckW = TextWidth("Deck", Theme.Brand);
        TextRenderer.DrawText(g, "Deck", Theme.Brand, new Rectangle(x, 0, deckW + 4, Height), Theme.Fg, Flags);
        x += deckW + this.Px(5);
        int secoW = TextWidth("SecoSeco", Theme.Brand);
        TextRenderer.DrawText(g, "SecoSeco", Theme.Brand, new Rectangle(x, 0, secoW + 4, Height), Theme.Accent, Flags);
        x += secoW + this.Px(20);

        using (var pen = new Pen(Theme.Border))
            g.DrawLine(pen, x, (Height - this.Px(22)) / 2, x, (Height + this.Px(22)) / 2);
        x += this.Px(20);

        // ---- indicadores
        int pillH = this.Px(28), pad = this.Px(12), gap = this.Px(8), lead = this.Px(8) + this.Px(8);
        foreach (var pill in _pills)
        {
            bool hasLead = pill.Dot.HasValue || pill.Icon != IconKind.None;
            int valueW = TextWidth(pill.Value, Theme.UiBold), labelW = TextWidth(pill.Label, Theme.Ui);
            int w = pad * 2 + (hasLead ? lead : 0) + valueW + this.Px(6) + labelW;
            if (x + w > Width) break;

            var rc = new Rectangle(x, (Height - pillH) / 2, w, pillH);
            using (var path = Theme.Round(rc, this.Px(8)))
            {
                using (var fill = new SolidBrush(Theme.Surface)) g.FillPath(fill, path);
                using (var line = new Pen(Theme.Border)) g.DrawPath(line, path);
            }

            int cx = rc.X + pad;
            if (pill.Dot is Color dotColor)
            {
                int d = this.Px(8);
                using var b = new SolidBrush(dotColor);
                g.FillEllipse(b, cx, rc.Y + (pillH - d) / 2, d, d);
                cx += lead;
            }
            else if (pill.Icon != IconKind.None)
            {
                int s = this.Px(14);
                Icons.Draw(g, pill.Icon, new RectangleF(cx, rc.Y + (pillH - s) / 2f, s, s), Theme.Muted, 1.4f);
                cx += lead;
            }

            TextRenderer.DrawText(g, pill.Value, Theme.UiBold, new Rectangle(cx, rc.Y, valueW + 4, pillH), pill.ValueColor, Flags);
            cx += valueW + this.Px(6);
            TextRenderer.DrawText(g, pill.Label, Theme.Ui, new Rectangle(cx, rc.Y, labelW + 4, pillH), Theme.Muted, Flags);

            x += w + gap;
        }
    }
}

/// <summary>Interruptor liga/desliga.</summary>
internal sealed class ToggleSwitch : PaintControl
{
    private bool _checked;

    public event EventHandler? CheckedChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ToggleSwitch()
    {
        Cursor = Cursors.Hand;
        BackColor = Theme.Surface;
        Size = new Size(40, 22);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) Checked = !Checked;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var track = new Rectangle(0, 0, Width - 1, Height - 1);
        Color trackColor = _checked ? (Hover ? Theme.AccentHover : Theme.Accent) : (Hover ? Theme.BorderStrong : Theme.Border);
        using (var path = Theme.Round(track, Height / 2))
        using (var brush = new SolidBrush(trackColor))
            g.FillPath(brush, path);

        int m = Math.Max(2, Height / 7), d = Height - m * 2 - 1;
        int kx = _checked ? Width - 1 - m - d : m;
        using (var knob = new SolidBrush(_checked ? Color.White : Theme.Muted))
            g.FillEllipse(knob, kx, m, d, d);
    }
}

/// <summary>Escolha entre poucas opções lado a lado.</summary>
internal sealed class SegmentedControl : PaintControl
{
    private string[] _items = Array.Empty<string>();
    private int _selected;

    public event EventHandler? SelectedIndexChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] Items
    {
        get => _items;
        set { _items = value ?? Array.Empty<string>(); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            int v = _items.Length == 0 ? 0 : Math.Clamp(value, 0, _items.Length - 1);
            if (v == _selected) return;
            _selected = v;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public SegmentedControl()
    {
        Cursor = Cursors.Hand;
        BackColor = Theme.Surface;
        Height = 32;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _items.Length == 0) return;
        SelectedIndex = Math.Min(_items.Length - 1, e.X * _items.Length / Math.Max(1, Width));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Theme.Round(r, this.Px(8)))
        {
            using (var fill = new SolidBrush(Theme.Field)) g.FillPath(fill, path);
            using (var line = new Pen(Theme.Border)) g.DrawPath(line, path);
        }
        if (_items.Length == 0) return;

        float segW = (Width - 1) / (float)_items.Length;
        int inset = this.Px(2);
        for (int i = 0; i < _items.Length; i++)
        {
            var seg = new RectangleF(i * segW + inset, inset, segW - inset * 2, Height - 1 - inset * 2);
            bool on = i == _selected;
            if (on)
            {
                using var p = Theme.RoundF(seg, this.Px(6));
                using (var fill = new SolidBrush(Theme.AccentBg)) g.FillPath(fill, p);
                using (var line = new Pen(Theme.Accent)) g.DrawPath(line, p);
            }
            TextRenderer.DrawText(g, _items[i], Theme.Ui, Rectangle.Round(seg), on ? Theme.Fg : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }
}

/// <summary>Contador numérico com botões − e +.</summary>
internal sealed class Stepper : PaintControl
{
    private int _value, _min, _max = 100, _step = 1, _zone;
    private string _suffix = "";
    private string? _zeroText;

    public event EventHandler? ValueChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum { get => _min; set { _min = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum { get => _max; set { _max = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Increment { get => _step; set => _step = Math.Max(1, value); }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Suffix { get => _suffix; set { _suffix = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? ZeroText { get => _zeroText; set { _zeroText = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, _min, Math.Max(_min, _max));
            if (v == _value) return;
            _value = v;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public Stepper()
    {
        Cursor = Cursors.Hand;
        BackColor = Theme.Surface;
        Height = 32;
    }

    private int ZoneAt(int x) => x < Height ? -1 : x > Width - Height ? 1 : 0;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int z = ZoneAt(e.X);
        if (z != _zone) { _zone = z; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _zone = 0;
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        int z = ZoneAt(e.X);
        if (z != 0) Value += z * _step;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Value += e.Delta > 0 ? _step : -_step;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.Round(r, this.Px(8));
        using (var fill = new SolidBrush(Theme.Field)) g.FillPath(fill, path);

        var saved = g.Save();
        g.SetClip(path);
        if (_zone != 0)
        {
            var hot = _zone < 0 ? new Rectangle(0, 0, Height, Height) : new Rectangle(Width - Height, 0, Height, Height);
            using var hb = new SolidBrush(Theme.SurfaceHover);
            g.FillRectangle(hb, hot);
        }
        g.Restore(saved);
        using (var line = new Pen(Theme.Border)) g.DrawPath(line, path);

        using (var pen = new Pen(Theme.Fg, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            int h = this.Px(5), cy = Height / 2, cxL = Height / 2, cxR = Width - Height / 2;
            g.DrawLine(pen, cxL - h, cy, cxL + h, cy);              // −
            g.DrawLine(pen, cxR - h, cy, cxR + h, cy);              // +
            g.DrawLine(pen, cxR, cy - h, cxR, cy + h);
        }

        string text = _value == 0 && _zeroText is not null ? _zeroText : _value + _suffix;
        TextRenderer.DrawText(g, text, Theme.UiBold, new Rectangle(Height, 0, Math.Max(1, Width - Height * 2), Height), Theme.Fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

/// <summary>Campo de texto com borda arredondada e destaque verde ao receber foco.</summary>
internal sealed class FlatInput : Control
{
    private bool _focused;

    public TextBox Box { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Value
    {
        get => Box.Text;
        set => Box.Text = value;
    }

    public FlatInput()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        Font = Theme.Ui;

        Box = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Field,
            ForeColor = Theme.Fg,
            Font = Theme.Ui
        };
        Box.Enter += (_, _) => { _focused = true; Invalidate(); };
        Box.Leave += (_, _) => { _focused = false; Invalidate(); };
        Controls.Add(Box);
        Height = 32;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Box is null) return;      // o Resize pode disparar antes do TextBox existir
        Box.SetBounds(this.Px(10), Math.Max(0, (Height - Box.Height) / 2), Math.Max(10, Width - this.Px(20)), Box.Height);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Box.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.Round(r, this.Px(8));
        using (var fill = new SolidBrush(Theme.Field)) g.FillPath(fill, path);
        using (var line = new Pen(_focused ? Theme.Accent : Theme.Border)) g.DrawPath(line, path);
    }
}

/// <summary>Cartão com título, usado para agrupar opções nos Ajustes.</summary>
internal sealed class Card : Panel
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = "";

    public Card()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        Font = Theme.Ui;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Theme.Round(r, this.Px(12)))
        {
            using (var fill = new SolidBrush(Theme.Surface)) g.FillPath(fill, path);
            using (var line = new Pen(Theme.Border)) g.DrawPath(line, path);
        }

        if (!string.IsNullOrEmpty(Title))
            TextRenderer.DrawText(g, Title, Theme.UiBold, new Point(this.Px(16), this.Px(14)), Theme.Fg, TextFormatFlags.NoPadding);
    }
}
