using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DeckSecoSeco;

internal static class Theme
{
    // ---- paleta: neutros esverdeados bem escuros + um único verde de destaque
    public static readonly Color Bg = Color.FromArgb(11, 18, 15);
    public static readonly Color Bar = Color.FromArgb(15, 24, 20);
    public static readonly Color Surface = Color.FromArgb(21, 33, 28);
    public static readonly Color SurfaceHover = Color.FromArgb(29, 46, 39);
    public static readonly Color Field = Color.FromArgb(10, 17, 14);
    public static readonly Color Border = Color.FromArgb(34, 52, 44);
    public static readonly Color BorderStrong = Color.FromArgb(54, 80, 68);
    public static readonly Color Fg = Color.FromArgb(230, 237, 233);
    public static readonly Color Muted = Color.FromArgb(138, 157, 147);
    public static readonly Color Accent = Color.FromArgb(46, 189, 106);
    public static readonly Color AccentHover = Color.FromArgb(66, 208, 126);
    public static readonly Color AccentDark = Color.FromArgb(30, 150, 84);
    public static readonly Color AccentBg = Color.FromArgb(20, 58, 40);
    public static readonly Color OnAccent = Color.FromArgb(5, 26, 15);
    public static readonly Color Ok = Accent;
    public static readonly Color Warn = Color.FromArgb(240, 176, 48);
    public static readonly Color Bad = Color.FromArgb(239, 83, 80);

    // Cor de fundo dos quadrados C1..C4 quando não há foto.
    public static readonly Color[] Accounts =
    [
        Color.FromArgb(45, 125, 75),
        Color.FromArgb(57, 145, 86),
        Color.FromArgb(70, 165, 100),
        Color.FromArgb(36, 105, 63)
    ];

    // ---- tipografia: Segoe UI Variable (Windows 11) com queda para Segoe UI
    private static readonly string Family = Pick("Segoe UI Variable Text", "Segoe UI");
    private static readonly string FamilySemi = Pick("Segoe UI Semibold", Family);

    public static readonly Font Ui = new(Family, 9f);
    public static readonly Font UiBold = MakeSemi(9f);
    public static readonly Font Small = new(Family, 8.25f);
    public static readonly Font Brand = MakeSemi(13f);
    public static readonly Font Title = MakeSemi(15f);
    public static readonly Font Big = MakeSemi(17f);
    public static readonly Font Huge = MakeSemi(23f);

    private static string Pick(string preferred, string fallback)
    {
        try
        {
            using var f = new FontFamily(preferred);
            return preferred;
        }
        catch (ArgumentException)
        {
            return fallback;
        }
    }

    private static Font MakeSemi(float size)
        => new(FamilySemi, size, FamilySemi == Family ? FontStyle.Bold : FontStyle.Regular);

    // ---- barra de título escura, na mesma cor da barra superior
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    public static void ApplyDarkTitleBar(Form form)
    {
        if (!OperatingSystem.IsWindows() || !form.IsHandleCreated) return;
        try
        {
            int dark = 1;
            int caption = ToColorRef(Bar);
            int text = ToColorRef(Fg);
            int border = ToColorRef(Border);
            DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int));     // modo escuro
            DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));  // cor da barra (Windows 11)
            DwmSetWindowAttribute(form.Handle, 36, ref text, sizeof(int));     // cor do texto
            DwmSetWindowAttribute(form.Handle, 34, ref border, sizeof(int));   // cor da borda
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private static int ToColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    public static Color StateColor(PaneState s) => s switch
    {
        PaneState.Online => Ok,
        PaneState.Down => Bad,
        _ => Warn
    };

    /// <summary>Converte pixels de 96 DPI para o DPI atual do controle.</summary>
    public static int Px(this Control c, int value) => (int)Math.Round(value * c.DeviceDpi / 96.0);

    public static GraphicsPath Round(Rectangle r, int radius) => RoundF(r, radius);

    public static GraphicsPath RoundF(RectangleF r, float radius)
    {
        float d = Math.Max(1f, radius * 2f);
        d = Math.Min(d, Math.Min(r.Width, r.Height));
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>Tooltips no mesmo estilo escuro do programa.</summary>
    public static void StyleToolTip(ToolTip tip)
    {
        tip.OwnerDraw = true;
        tip.Popup += (_, e) =>
        {
            string text = (e.AssociatedControl is null ? null : tip.GetToolTip(e.AssociatedControl)) ?? "";
            var size = TextRenderer.MeasureText(text, Ui, new Size(320, 0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            e.ToolTipSize = new Size(size.Width + 22, size.Height + 16);
        };
        tip.Draw += (_, e) =>
        {
            var box = new Rectangle(0, 0, e.Bounds.Width, e.Bounds.Height);
            using (var fill = new SolidBrush(Surface)) e.Graphics.FillRectangle(fill, box);
            using (var line = new Pen(BorderStrong)) e.Graphics.DrawRectangle(line, 0, 0, box.Width - 1, box.Height - 1);
            TextRenderer.DrawText(e.Graphics, e.ToolTipText, Ui, Rectangle.Inflate(box, -11, -8), Fg,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        };
    }
}

/// <summary>Cores escuras para menus de contexto.</summary>
internal sealed class DarkColors : ProfessionalColorTable
{
    public override Color MenuItemSelected => Theme.SurfaceHover;
    public override Color MenuItemSelectedGradientBegin => Theme.SurfaceHover;
    public override Color MenuItemSelectedGradientEnd => Theme.SurfaceHover;
    public override Color MenuItemBorder => Theme.SurfaceHover;
    public override Color MenuBorder => Theme.BorderStrong;
    public override Color ToolStripDropDownBackground => Theme.Surface;
    public override Color ImageMarginGradientBegin => Theme.Surface;
    public override Color ImageMarginGradientMiddle => Theme.Surface;
    public override Color ImageMarginGradientEnd => Theme.Surface;
    public override Color CheckBackground => Theme.AccentBg;
    public override Color CheckSelectedBackground => Theme.AccentBg;
    public override Color CheckPressedBackground => Theme.AccentBg;
    public override Color SeparatorDark => Theme.Border;
    public override Color SeparatorLight => Theme.Border;
}
