using System.Runtime.InteropServices;

namespace TTMon;

// Mini okienko na pulpit: te same czujniki i kolejnosc co w Podgladzie, bez
// ramki. Przesuwa sie chwytajac gdziekolwiek, szerokosc zmienia za boczne
// krawedzie (szerzej = dluzsza historia), dwuklik otwiera okno glowne.
public sealed class WidgetForm : Form
{
    private const float BaseWidth = 300;

    private readonly AppModel _model;
    private bool _themeDark;
    private bool _hovered, _hoverClose;

    public event Action? MainRequested;

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    public WidgetForm(AppModel model)
    {
        _model = model;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Text = Localization.Tr("TTMon – mini okienko", "TTMon – mini window");
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Icon = AppIconLoader.Load() ?? Icon;

        Size = new Size(Math.Max(MinWidth, model.Settings.DetailsWindowWidth ?? S(BaseWidth)), WantedHeight());
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        Location = model.Settings.DetailsWindowX is int x && model.Settings.DetailsWindowY is int y
            ? new Point(x, y)
            : new Point(area.Right - Width - S(16), area.Bottom - Height - S(16));

        ApplySettings();
        model.DataChanged += OnDataChanged;
        model.SettingsChanged += ApplySettings;
        HandleCreated += (_, _) => Ui.StyleWindow(this, Ui.P.Bg);
        Load += (_, _) => PlaceOnScreen();
    }

    private int S(float px) => Ui.Scale(this, px);
    private int MinWidth => S(220);
    private int CloseSize => S(26);
    private Rectangle CloseBounds => new(Width - CloseSize - S(4), S(4), CloseSize, CloseSize);
    private List<string> Pins => _model.Settings.PinnedSensors;

    // Nie pokazuj okienka w Alt+Tab
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x80; return p; }
    }

    private int WantedHeight()
    {
        if (Pins.Count == 0) return S(96);
        var area = Screen.FromControl(this).WorkingArea;
        int row = Math.Clamp((area.Height - S(24)) / Pins.Count, S(38), S(64));
        return Math.Min(area.Height, row * Pins.Count + S(10));
    }

    private void OnDataChanged() => Invalidate();

    private void ApplySettings()
    {
        var s = _model.Settings;
        TopMost = s.DetailsAlwaysOnTop;
        Opacity = Math.Clamp(s.DetailsOpacityPercent, 40, 100) / 100.0;
        BackColor = Ui.P.Bg;
        if (_themeDark != Ui.IsDark || !IsHandleCreated)
        {
            _themeDark = Ui.IsDark;
            if (IsHandleCreated) Ui.StyleWindow(this, Ui.P.Bg);
        }
        if (Height != WantedHeight()) Height = WantedHeight();
        if (IsHandleCreated) PlaceOnScreen();
        Invalidate();
    }

    // Przyklejenie do krawedzi i pilnowanie, zeby okienko nie zostalo poza
    // ekranem (odlaczony monitor). Wolane po przesunieciu, nie w jego trakcie.
    private void PlaceOnScreen()
    {
        var area = Screen.FromRectangle(Bounds).WorkingArea;
        int gap = S(6), x = Left, y = Top;
        switch (_model.Settings.DetailsWindowEdgeStick)
        {
            case WindowEdgeStick.Left: x = area.Left + gap; break;
            case WindowEdgeStick.Right: x = area.Right - Width - gap; break;
            case WindowEdgeStick.Top: y = area.Top + gap; break;
            case WindowEdgeStick.Bottom: y = area.Bottom - Height - gap; break;
        }
        x = Math.Max(area.Left, Math.Min(x, area.Right - Width));
        y = Math.Max(area.Top, Math.Min(y, area.Bottom - Height));
        if (Location != new Point(x, y)) Location = new Point(x, y);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        int pad = S(16);

        if (Pins.Count == 0)
            TextRenderer.DrawText(g, Localization.Tr("Kliknij dwa razy i oznacz gwiazdką czujniki do pokazania.", "Double-click and star the sensors to show."),
                Ui.Text(this, 13), Rectangle.Inflate(ClientRectangle, -pad, -S(8)), Ui.P.Muted, TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        else
        {
            float row = (Height - S(10)) / (float)Pins.Count;
            var window = TimeSpan.FromMinutes(Math.Clamp(3.0 * Width / S(BaseWidth), 1, 30));
            int leftW = S(108);
            using var line = new Pen(Ui.P.Line);
            for (int i = 0; i < Pins.Count; i++)
            {
                int top = S(5) + (int)(row * i), h = (int)row;
                if (i > 0) g.DrawLine(line, pad, top, Width - pad, top);
                DrawRow(g, Pins[i], new Rectangle(pad, top, leftW, h), new RectangleF(pad + leftW + S(10), top + S(10), Width - pad * 2 - leftW - S(10), h - S(20)), window);
            }
        }

        if (!_hovered) return;
        var close = CloseBounds;
        Ui.FillRounded(g, close, S(5), _hoverClose ? Ui.P.Track : Ui.P.Raise);
        using var pen = new Pen(Ui.P.Fg, S(1.4f));
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var c = Rectangle.Inflate(close, -S(9), -S(9));
        g.DrawLine(pen, c.Left, c.Top, c.Right, c.Bottom);
        g.DrawLine(pen, c.Right, c.Top, c.Left, c.Bottom);
    }

    private void DrawRow(Graphics g, string key, Rectangle text, RectangleF chart, TimeSpan window)
    {
        var (name, unit) = AppModel.Split(key);
        bool compact = text.Height < S(54);
        int nameH = S(compact ? 15 : 17), numberH = S(compact ? 22 : 30), y = text.Y + (text.Height - nameH - numberH) / 2;
        Ui.Draw(g, name, Ui.Text(this, compact ? 11 : 12), new Rectangle(text.X, y, text.Width, nameH), Ui.P.Muted);

        float? value = _model.History.Samples.Count > 0 && _model.History.Samples[^1].Values.TryGetValue(key, out var v) ? v : null;
        var font = Ui.Number(this, compact ? 19 : 26);
        var number = value is float x ? _model.Format(x, unit) : "\u2013";
        var w = Ui.Width(number, font);
        Ui.Draw(g, number, font, new Rectangle(text.X, y + nameH, w + S(2), numberH), Ui.P.Fg);
        if (value != null)
            Ui.Draw(g, _model.DisplayUnit(unit), Ui.Number(this, 13), new Rectangle(text.X + w + S(4), y + nameH + S(compact ? 2 : 4), S(48), numberH), Ui.P.Muted);

        // Maks. i min. z widocznego odcinka, przy prawej krawedzi na wysokosci
        // gory i dolu wykresu
        int statsW = S(34);
        chart.Width -= statsW + S(6);
        var stats = ChartPainter.Draw(g, chart, _model, key, window, 1.5f * DeviceDpi / 96f, area: true);
        if (!stats.HasData) return;
        var small = Ui.Text(this, 11);
        int lineH = S(14), x0 = (int)chart.Right + S(6);
        Ui.Draw(g, _model.Format(stats.Max, unit), small, new Rectangle(x0, (int)chart.Top - S(3), statsW, lineH), Ui.P.Muted, Ui.Right);
        Ui.Draw(g, _model.Format(stats.Min, unit), small, new Rectangle(x0, (int)chart.Bottom - lineH + S(3), statsW, lineH), Ui.P.Muted, Ui.Right);
    }

    // ---- Mysz i klawiatura -----------------------------------------------

    private const int WM_NCHITTEST = 0x84, WM_NCLBUTTONDOWN = 0xA1, WM_EXITSIZEMOVE = 0x232, WM_GETMINMAXINFO = 0x24;
    private const int HTCAPTION = 2, HTLEFT = 10, HTRIGHT = 11;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WM_NCHITTEST)
        {
            // Pasy przy bocznych krawedziach zmieniaja szerokosc
            var x = PointToClient(new Point((short)(m.LParam.ToInt64() & 0xFFFF), (short)((m.LParam.ToInt64() >> 16) & 0xFFFF))).X;
            if (x < S(6)) m.Result = HTLEFT;
            else if (x >= Width - S(6)) m.Result = HTRIGHT;
        }
        else if (m.Msg == WM_EXITSIZEMOVE)
        {
            PlaceOnScreen();
            SavePlacement();
        }
    }

    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified) =>
        base.SetBoundsCore(x, y, _model == null ? width : Math.Max(MinWidth, width), height, specified);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || CloseBounds.Contains(e.Location)) return;
        // Dwuklik musimy rozpoznac sami: przesuwanie okna przejmuje klikniecia
        if (e.Clicks == 2) { MainRequested?.Invoke(); return; }
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, IntPtr.Zero);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && CloseBounds.Contains(e.Location)) Close();
        else if (e.Button == MouseButtons.Right) ShowMenu(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var onClose = CloseBounds.Contains(e.Location);
        if (!_hovered || onClose != _hoverClose) { _hovered = true; _hoverClose = onClose; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = _hoverClose = false; Invalidate(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Close();
        else if (e.KeyCode == Keys.Enter) MainRequested?.Invoke();
        base.OnKeyDown(e);
    }

    private void ShowMenu(Point at)
    {
        var s = _model.Settings;
        var open = new ToolStripMenuItem(Localization.Tr("Otwórz TTMon", "Open TTMon"), null, (_, _) => MainRequested?.Invoke());
        var top = new ToolStripMenuItem(Localization.Tr("Zawsze na wierzchu", "Always on top"), null, (_, _) =>
        {
            s.SaveNow(() => s.DetailsAlwaysOnTop = !s.DetailsAlwaysOnTop);
            _model.NotifySettingsChanged();
        }) { Checked = s.DetailsAlwaysOnTop };
        var close = new ToolStripMenuItem(Localization.Tr("Zamknij okienko", "Close mini window"), null, (_, _) => Close());
        var menu = Ui.Menu(open, top, new ToolStripSeparator(), close);
        menu.Closed += (_, _) => { if (IsHandleCreated) BeginInvoke(menu.Dispose); };
        menu.Show(this, at);
    }

    private void SavePlacement()
    {
        _model.Settings.DetailsWindowX = Left;
        _model.Settings.DetailsWindowY = Top;
        _model.Settings.DetailsWindowWidth = Width;
        _model.Settings.Save();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _model.DataChanged -= OnDataChanged;
        _model.SettingsChanged -= ApplySettings;
        SavePlacement();
        base.OnFormClosed(e);
    }
}
