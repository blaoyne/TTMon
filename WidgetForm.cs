using System.Runtime.InteropServices;

namespace TTMon;

// Mini okienko na pulpit: te same czujniki i kolejnosc co w Podgladzie, bez
// ramki. Przesuwa sie chwytajac gdziekolwiek, szerokosc zmienia za boczne
// krawedzie (szerzej = dluzsza historia), dwuklik otwiera okno glowne. Kursor nad
// wykresem pokazuje wartosci z tamtej chwili.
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

    private void OnDataChanged() => Redraw();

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
        Redraw();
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

    // ---- Rysowanie -------------------------------------------------------
    // Wykresy powstaja raz na odczyt i czekaja w bitmapie. Ruch myszy dorysowuje
    // na niej tylko liczby, kreske i dymek, wiec nie zacina sie nawet przy
    // kilkudziesieciu czujnikach.

    private Bitmap? _charts;
    private bool _chartsStale = true;
    private DateTime _chartsTime;                    // "teraz" na prawej krawedzi
    private ChartPainter.Result[] _results = Array.Empty<ChartPainter.Result>();
    private Point? _cursor;                          // kursor nad wykresem

    private TimeSpan Window => TimeSpan.FromMinutes(Math.Clamp(3.0 * Width / S(BaseWidth), 1, 30));
    private int Pad => S(16);
    private int StatsWidth => S(34);

    private (Rectangle Text, RectangleF Plot) RowBounds(int i)
    {
        float row = (Height - S(10)) / (float)Pins.Count;
        int top = S(5) + (int)(row * i), h = (int)row, leftW = S(108), x = Pad + leftW + S(10);
        return (new Rectangle(Pad, top, leftW, h), new RectangleF(x, top + S(10), Width - Pad - x - StatsWidth - S(6), h - S(20)));
    }

    private void Redraw() { _chartsStale = true; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (Pins.Count == 0)
        {
            g.Clear(BackColor);
            TextRenderer.DrawText(g, Localization.Tr("Kliknij dwa razy i oznacz gwiazdką czujniki do pokazania.", "Double-click and star the sensors to show."),
                Ui.Text(this, 13), Rectangle.Inflate(ClientRectangle, -Pad, -S(8)), Ui.P.Muted, TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        else
        {
            if (_chartsStale || _charts == null || _charts.Size != ClientSize || _results.Length != Pins.Count) RenderCharts(g);
            g.DrawImageUnscaled(_charts!, 0, 0);

            // Kursor nad wykresem: wszystkie liczby pokazuja te sama chwile
            var plot = RowBounds(0).Plot;
            DateTime? when = _cursor is Point p ? _chartsTime - Window * ((plot.Right - p.X) / plot.Width) : null;
            var sample = when is DateTime t ? ChartPainter.SampleAt(_model, t)
                : _model.History.Samples.Count > 0 ? _model.History.Samples[^1] : null;
            for (int i = 0; i < Pins.Count; i++) DrawNumber(g, Pins[i], RowBounds(i).Text, sample);
            if (_cursor is Point cursor) DrawCursor(g, cursor, when!.Value, sample);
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

    // Wszystko, co nie zalezy od kursora: siatka, linie, nazwy, maks. i min.
    private void RenderCharts(Graphics screen)
    {
        if (_charts == null || _charts.Size != ClientSize)
        {
            _charts?.Dispose();
            // Bez kanalu alfa - tekst GDI by go zerowal
            _charts = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            _charts.SetResolution(screen.DpiX, screen.DpiY);
        }
        _chartsStale = false;
        _chartsTime = DateTime.UtcNow;
        _results = new ChartPainter.Result[Pins.Count];

        using var g = Graphics.FromImage(_charts);
        g.Clear(BackColor);
        using var line = new Pen(Ui.P.Line);
        var small = Ui.Text(this, 11);
        for (int i = 0; i < Pins.Count; i++)
        {
            var (name, unit) = AppModel.Split(Pins[i]);
            var (text, plot) = RowBounds(i);
            if (i > 0) g.DrawLine(line, Pad, text.Top, Width - Pad, text.Top);

            var (compact, y, nameH, _) = TextLayout(text);
            Ui.Draw(g, name, Ui.Text(this, compact ? 11 : 12), new Rectangle(text.X, y, text.Width, nameH), Ui.P.Muted);

            var stats = _results[i] = ChartPainter.Draw(g, plot, _model, Pins[i], Window, 1.5f * DeviceDpi / 96f, area: true);
            if (!stats.HasData) continue;
            // Maks. i min. przy prawej krawedzi, na wysokosci gory i dolu wykresu
            int lineH = S(14), x0 = (int)plot.Right + S(6);
            Ui.Draw(g, _model.Format(stats.Max, unit), small, new Rectangle(x0, (int)plot.Top - S(3), StatsWidth, lineH), Ui.P.Muted, Ui.Right);
            Ui.Draw(g, _model.Format(stats.Min, unit), small, new Rectangle(x0, (int)plot.Bottom - lineH + S(3), StatsWidth, lineH), Ui.P.Muted, Ui.Right);
        }
    }

    private (bool Compact, int Y, int NameH, int NumberH) TextLayout(Rectangle text)
    {
        bool compact = text.Height < S(54);
        int nameH = S(compact ? 15 : 17), numberH = S(compact ? 22 : 30);
        return (compact, text.Y + (text.Height - nameH - numberH) / 2, nameH, numberH);
    }

    private void DrawNumber(Graphics g, string key, Rectangle text, HistorySample? sample)
    {
        var unit = AppModel.Split(key).Unit;
        var (compact, y, nameH, numberH) = TextLayout(text);
        float? value = sample != null && sample.Values.TryGetValue(key, out var v) ? v : null;
        var font = Ui.Number(this, compact ? 19 : 26);
        var number = value is float x ? _model.Format(x, unit) : "\u2013";
        var w = Ui.Width(number, font);
        Ui.Draw(g, number, font, new Rectangle(text.X, y + nameH, w + S(2), numberH), Ui.P.Fg);
        if (value != null)
            Ui.Draw(g, _model.DisplayUnit(unit), Ui.Number(this, 13), new Rectangle(text.X + w + S(4), y + nameH + S(compact ? 2 : 4), S(48), numberH), Ui.P.Muted);
    }

    // Pionowa kreska przez wszystkie wykresy, kropki na liniach i dymek z
    // wartoscia oraz godzina przy wykresie pod kursorem
    private void DrawCursor(Graphics g, Point cursor, DateTime when, HistorySample? sample)
    {
        var first = RowBounds(0).Plot;
        // Kreska przeskakuje do prawdziwej probki, wiec kropka lezy na linii
        float x = sample == null ? cursor.X
            : Math.Clamp(first.Right - (float)((_chartsTime - sample.Timestamp) / Window) * first.Width, first.Left, first.Right);
        using var pen = new Pen(Ui.P.Muted);
        g.DrawLine(pen, (int)x, (int)first.Top, (int)x, (int)RowBounds(Pins.Count - 1).Plot.Bottom);

        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var dot = new SolidBrush(Ui.P.Fg);
        float r = 2.5f * DeviceDpi / 96f;
        for (int i = 0; i < Pins.Count; i++)
        {
            if (sample == null || !sample.Values.TryGetValue(Pins[i], out var v) || !_results[i].HasData) continue;
            var plot = RowBounds(i).Plot;
            var y = Math.Clamp(_results[i].Y(plot, v), plot.Top, plot.Bottom);
            g.FillEllipse(dot, x - r, y - r, 2 * r, 2 * r);
        }

        int row = Math.Clamp((int)((cursor.Y - S(5)) / ((Height - S(10)) / (float)Pins.Count)), 0, Pins.Count - 1);
        var unit = AppModel.Split(Pins[row]).Unit;
        var value = sample != null && sample.Values.TryGetValue(Pins[row], out var rv)
            ? $"{_model.Format(rv, unit)} {_model.DisplayUnit(unit)}".TrimEnd()
            : Localization.Tr("brak danych", "no data");
        var time = (sample?.Timestamp ?? when).ToLocalTime().ToString("HH:mm:ss");
        var (valueFont, timeFont) = (Ui.Number(this, 14), Ui.Text(this, 11));
        int valueW = Ui.Width(value, valueFont) + S(2), timeW = Ui.Width(time, timeFont) + S(2);
        int w = S(8) + valueW + S(8) + timeW + S(8), h = S(24), gap = S(10);

        var rowPlot = RowBounds(row).Plot;
        // Po prawej stronie kreski, dopoki sie miesci - po lewej sa liczby
        int left = (int)x + gap + w <= Width - S(4) ? (int)x + gap : (int)x - gap - w;
        left = Math.Clamp(left, S(4), Math.Max(S(4), Width - w - S(4)));
        int top = Math.Clamp((int)(rowPlot.Top + (rowPlot.Height - h) / 2), S(2), Math.Max(S(2), Height - h - S(2)));
        var bubble = new Rectangle(left, top, w, h);
        Ui.FillRounded(g, Rectangle.Inflate(bubble, 1, 1), S(6), Ui.P.Muted);
        Ui.FillRounded(g, bubble, S(5), Ui.P.Raise);
        Ui.Draw(g, value, valueFont, new Rectangle(left + S(8), top, valueW, h), Ui.P.Fg);
        Ui.Draw(g, time, timeFont, new Rectangle(left + S(16) + valueW, top, timeW, h), Ui.P.Muted);
    }

    internal void SetCursorForTest(Point? at) { _cursor = at; Invalidate(); }
    internal RectangleF PlotForTest(int row) => RowBounds(row).Plot;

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
        _cursor = null; // przy przesuwaniu okna dymek by tylko przeszkadzal
        Invalidate();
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
        Point? cursor = null;
        if (!onClose && Pins.Count > 0)
        {
            var plot = RowBounds(0).Plot;
            if (e.X >= plot.Left && e.X <= plot.Right) cursor = e.Location;
        }
        if (_hovered && onClose == _hoverClose && cursor == _cursor) return;
        (_hovered, _hoverClose, _cursor) = (true, onClose, cursor);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = _hoverClose = false; _cursor = null; Invalidate(); }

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
        _charts?.Dispose();
        _charts = null;
    }
}
