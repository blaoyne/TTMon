using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace TTMon;

// Wyglad: kolory obu motywow, czcionki i drobne funkcje rysujace. Zasada
// projektu: kolor niosa DANE (skala chlodno-goraco), a okno pozostaje neutralne.
public sealed record Palette(
    Color Bg, Color Side, Color Raise, Color Line, Color Fg, Color Muted,
    Color Track, Color Pill, Color Action, Color ActionFg, Color Mark, Color On, Color Off);

public static class Ui
{
    private static Color C(string hex) => ColorTranslator.FromHtml(hex);

    private static readonly Palette Dark = new(
        Bg: C("#1D2125"), Side: C("#16191C"), Raise: C("#282D32"), Line: C("#31373D"),
        Fg: C("#E9ECEE"), Muted: C("#9CA6AE"), Track: C("#3B434A"), Pill: C("#434B53"),
        Action: C("#E9ECEE"), ActionFg: C("#16191C"), Mark: C("#E0A12E"), On: C("#2F7D53"), Off: C("#5A646D"));

    private static readonly Palette Light = new(
        Bg: C("#F7F8F8"), Side: C("#E9ECEE"), Raise: C("#E6E9EB"), Line: C("#D5DADE"),
        Fg: C("#1C2126"), Muted: C("#56616A"), Track: C("#CCD3D8"), Pill: C("#FFFFFF"),
        Action: C("#1C2126"), ActionFg: C("#FFFFFF"), Mark: C("#A35F00"), On: C("#2F7D53"), Off: C("#8A959D"));

    public static bool IsDark { get; private set; }
    public static Palette P { get; private set; } = Light;

    public static void SetTheme(bool dark)
    {
        IsDark = dark;
        P = dark ? Dark : Light;
    }

    // ---- Czcionki: rozmiar w pikselach przy 100%, przeliczany na DPI okna.
    // Wspolne i trzymane do konca - kontrolki nie zwalniaja swoich czcionek.
    private static readonly Dictionary<(bool Num, int Px, bool Bold), Font> Fonts = new();

    // Bahnschrift (wbudowana w Windows 10/11) ma cyfry jak na przyrzadach
    // pomiarowych i stala szerokosc cyfr; gdy jej nie ma, zostaje Segoe UI.
    private static readonly string NumberFamily =
        FontFamily.Families.Any(f => f.Name == "Bahnschrift") ? "Bahnschrift" : "Segoe UI";

    public static Font Text(Control c, float px, bool bold = false) => GetFont(false, c, px, bold);
    public static Font Number(Control c, float px, bool bold = false) => GetFont(true, c, px, bold);

    private static Font GetFont(bool number, Control c, float px, bool bold)
    {
        var key = (number, Scale(c, px), bold);
        if (!Fonts.TryGetValue(key, out var font))
            Fonts[key] = font = new Font(number ? NumberFamily : "Segoe UI", key.Item2, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        return font;
    }

    public static int Scale(Control c, float px) => (int)Math.Round(px * c.DeviceDpi / 96f);

    // ---- Rysowanie ---------------------------------------------------------

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics g, RectangleF r, float radius, Color color)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Rounded(r, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
        g.SmoothingMode = old;
    }

    public static void FillCircle(Graphics g, float cx, float cy, float radius, Color color)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, cx - radius, cy - radius, radius * 2, radius * 2);
        g.SmoothingMode = old;
    }

    public static void FocusRing(Graphics g, RectangleF r, float radius)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Rounded(r, radius);
        using var pen = new Pen(P.Muted, 1.5f);
        g.DrawPath(pen, path);
        g.SmoothingMode = old;
    }

    public const TextFormatFlags Left = TextFormatFlags.Left | Common;
    public const TextFormatFlags Right = TextFormatFlags.Right | Common;
    public const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | Common;
    private const TextFormatFlags Common = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
        | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

    public static void Draw(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags = Left) =>
        TextRenderer.DrawText(g, text, font, r, color, flags);

    public static int Width(string text, Font font) =>
        TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;

    // ---- Windows: pasek tytulu, zaokraglone rogi, ciemne suwaki ------------

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    // Starsze wersje Windows ignoruja nieznane atrybuty - wtedy zostaje zwykly pasek
    public static void StyleWindow(Form form, Color caption)
    {
        try
        {
            int dark = IsDark ? 1 : 0;
            if (DwmSetWindowAttribute(form.Handle, 20, ref dark, 4) != 0)
                DwmSetWindowAttribute(form.Handle, 19, ref dark, 4);   // Windows 10 sprzed 20H1
            int color = ColorTranslator.ToWin32(caption);
            DwmSetWindowAttribute(form.Handle, 35, ref color, 4);      // kolor paska, Windows 11
            int round = 2;
            DwmSetWindowAttribute(form.Handle, 33, ref round, 4);      // zaokraglone rogi, Windows 11
        }
        catch (Exception ex)
        {
            AppLog.Error("Ui.StyleWindow", ex);
        }
    }

    public static void StyleScrollbars(Control control)
    {
        try { SetWindowTheme(control.Handle, IsDark ? "DarkMode_Explorer" : "Explorer", null); }
        catch { /* zostaje domyslny suwak */ }
    }

    // ---- Menu kontekstowe w kolorach motywu ----------------------------------

    public static ContextMenuStrip Menu(params ToolStripItem[] items)
    {
        var menu = new ContextMenuStrip();
        menu.Items.AddRange(items);
        StyleMenu(menu);
        return menu;
    }

    public static void StyleMenu(ContextMenuStrip menu)
    {
        menu.Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false };
        menu.BackColor = P.Raise;
        menu.ForeColor = P.Fg;
        foreach (ToolStripItem item in menu.Items) item.ForeColor = P.Fg;
    }

    private sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => P.Raise;
        public override Color ImageMarginGradientBegin => P.Raise;
        public override Color ImageMarginGradientMiddle => P.Raise;
        public override Color ImageMarginGradientEnd => P.Raise;
        public override Color MenuBorder => P.Line;
        public override Color MenuItemBorder => P.Track;
        public override Color MenuItemSelected => P.Track;
        public override Color SeparatorDark => P.Track;
        public override Color SeparatorLight => P.Raise;
        public override Color CheckBackground => P.Track;
        public override Color CheckSelectedBackground => P.Pill;
    }
}
