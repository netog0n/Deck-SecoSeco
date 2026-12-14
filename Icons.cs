using System.Drawing.Drawing2D;

namespace DeckSecoSeco;

internal enum IconKind { None, Grid, Main, Full, Refresh, Settings, Chevron, Clock, Pulse, Home, Target }

/// <summary>
/// Ícones desenhados em vetor (não dependem de fonte de símbolos, então ficam iguais em qualquer Windows
/// e nítidos em qualquer DPI).
/// </summary>
internal static class Icons
{
    public static void Draw(Graphics g, IconKind kind, RectangleF b, Color color, float stroke = 1.5f)
    {
        if (kind == IconKind.None) return;

        var previous = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, stroke)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        float x = b.X, y = b.Y, w = b.Width, h = b.Height;
        float inset = stroke / 2f;

        switch (kind)
        {
            case IconKind.Grid:
            {
                float gap = w * 0.16f, cell = (w - gap) / 2f;
                for (int row = 0; row < 2; row++)
                    for (int col = 0; col < 2; col++)
                        DrawRound(g, pen, new RectangleF(
                            x + col * (cell + gap) + inset, y + row * (cell + gap) + inset,
                            cell - stroke, cell - stroke));
                break;
            }

            case IconKind.Main:
            {
                float gap = w * 0.14f, bigW = w * 0.58f, smallW = w - bigW - gap, smallH = (h - 2 * gap) / 3f;
                DrawRound(g, pen, new RectangleF(x + inset, y + inset, bigW - stroke, h - stroke));
                for (int i = 0; i < 3; i++)
                    DrawRound(g, pen, new RectangleF(
                        x + bigW + gap + inset, y + i * (smallH + gap) + inset, smallW - stroke, smallH - stroke));
                break;
            }

            case IconKind.Full:
            {
                float l = w * 0.34f, i2 = inset;
                g.DrawLines(pen, new[] { new PointF(x + i2, y + l), new PointF(x + i2, y + i2), new PointF(x + l, y + i2) });
                g.DrawLines(pen, new[] { new PointF(x + w - l, y + i2), new PointF(x + w - i2, y + i2), new PointF(x + w - i2, y + l) });
                g.DrawLines(pen, new[] { new PointF(x + w - i2, y + h - l), new PointF(x + w - i2, y + h - i2), new PointF(x + w - l, y + h - i2) });
                g.DrawLines(pen, new[] { new PointF(x + l, y + h - i2), new PointF(x + i2, y + h - i2), new PointF(x + i2, y + h - l) });
                break;
            }

            case IconKind.Refresh:
            {
                var rc = new RectangleF(x + w * 0.14f, y + h * 0.14f, w * 0.72f, h * 0.72f);
                g.DrawArc(pen, rc, 40f, 280f);

                float cx = rc.X + rc.Width / 2f, cy = rc.Y + rc.Height / 2f, r = rc.Width / 2f;
                double th = 320.0 * Math.PI / 180.0;                         // fim do arco
                var tip = new PointF(cx + r * (float)Math.Cos(th), cy + r * (float)Math.Sin(th));
                double tx = -Math.Sin(th), ty = Math.Cos(th);                // sentido do movimento
                float len = w * 0.30f;
                foreach (double rot in new[] { 2.6, -2.6 })                  // abre o "V" da seta para trás
                {
                    double cs = Math.Cos(rot), sn = Math.Sin(rot);
                    float dx = (float)(tx * cs - ty * sn) * len, dy = (float)(tx * sn + ty * cs) * len;
                    g.DrawLine(pen, tip, new PointF(tip.X + dx, tip.Y + dy));
                }
                break;
            }

            case IconKind.Settings:
            {
                float cx = x + w / 2f, cy = y + h / 2f, outer = w * 0.5f, inner = w * 0.37f;
                var pts = new List<PointF>();
                for (int i = 0; i < 8; i++)
                {
                    double c = i * Math.PI / 4.0;
                    double[] ang = { c - 0.30, c - 0.17, c + 0.17, c + 0.30 };
                    float[] rad = { inner, outer, outer, inner };
                    for (int k = 0; k < 4; k++)
                        pts.Add(new PointF(cx + rad[k] * (float)Math.Cos(ang[k]), cy + rad[k] * (float)Math.Sin(ang[k])));
                }
                using var gear = new GraphicsPath(FillMode.Alternate);
                gear.AddPolygon(pts.ToArray());
                float hole = w * 0.17f;
                gear.AddEllipse(cx - hole, cy - hole, hole * 2f, hole * 2f);
                using var fill = new SolidBrush(color);
                g.FillPath(fill, gear);
                break;
            }

            case IconKind.Home:
                g.DrawLines(pen, new[]
                {
                    new PointF(x + w * 0.08f, y + h * 0.50f),
                    new PointF(x + w * 0.50f, y + h * 0.12f),
                    new PointF(x + w * 0.92f, y + h * 0.50f)
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(x + w * 0.20f, y + h * 0.42f),
                    new PointF(x + w * 0.20f, y + h * 0.88f),
                    new PointF(x + w * 0.80f, y + h * 0.88f),
                    new PointF(x + w * 0.80f, y + h * 0.42f)
                });
                break;

            case IconKind.Target:
            {
                g.DrawEllipse(pen, x + inset, y + inset, w - stroke, h - stroke);
                float cx = x + w / 2f, cy = y + h / 2f, r = w * 0.14f;
                g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawLine(pen, cx, y, cx, y + h * 0.20f);
                g.DrawLine(pen, cx, y + h, cx, y + h * 0.80f);
                g.DrawLine(pen, x, cy, x + w * 0.20f, cy);
                g.DrawLine(pen, x + w, cy, x + w * 0.80f, cy);
                break;
            }

            case IconKind.Chevron:
                g.DrawLines(pen, new[]
                {
                    new PointF(x + w * 0.20f, y + h * 0.38f),
                    new PointF(x + w * 0.50f, y + h * 0.66f),
                    new PointF(x + w * 0.80f, y + h * 0.38f)
                });
                break;

            case IconKind.Clock:
            {
                g.DrawEllipse(pen, x + inset, y + inset, w - stroke, h - stroke);
                float cx = x + w / 2f, cy = y + h / 2f;
                g.DrawLines(pen, new[]
                {
                    new PointF(cx, cy - h * 0.26f), new PointF(cx, cy), new PointF(cx + w * 0.18f, cy + h * 0.10f)
                });
                break;
            }

            case IconKind.Pulse:
                g.DrawLines(pen, new[]
                {
                    new PointF(x, y + h * 0.52f),
                    new PointF(x + w * 0.25f, y + h * 0.52f),
                    new PointF(x + w * 0.40f, y + h * 0.15f),
                    new PointF(x + w * 0.60f, y + h * 0.85f),
                    new PointF(x + w * 0.75f, y + h * 0.52f),
                    new PointF(x + w, y + h * 0.52f)
                });
                break;
        }

        g.SmoothingMode = previous;
    }

    private static void DrawRound(Graphics g, Pen pen, RectangleF r)
    {
        using var path = Theme.RoundF(r, 1.6f);
        g.DrawPath(pen, path);
    }

    /// <summary>Marca do programa: quadrado verde com 4 "janelas" (as 4 contas).</summary>
    public static void DrawBrandMark(Graphics g, RectangleF r)
    {
        var previous = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var path = Theme.RoundF(r, r.Width * 0.28f))
        using (var brush = new LinearGradientBrush(r, Theme.AccentHover, Theme.AccentDark, 45f))
            g.FillPath(brush, path);

        float pad = r.Width * 0.25f, gap = r.Width * 0.08f, cell = (r.Width - 2 * pad - gap) / 2f;
        using var white = new SolidBrush(Color.FromArgb(240, 255, 255, 255));
        for (int row = 0; row < 2; row++)
            for (int col = 0; col < 2; col++)
            {
                var rc = new RectangleF(r.X + pad + col * (cell + gap), r.Y + pad + row * (cell + gap), cell, cell);
                using var p = Theme.RoundF(rc, cell * 0.28f);
                g.FillPath(white, p);
            }

        g.SmoothingMode = previous;
    }
}
