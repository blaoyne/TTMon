using System.Drawing.Drawing2D;

namespace TTMon;

// Podglad: jeden pas na czujnik, wszystkie na WSPOLNEJ osi czasu. Kursor na
// dowolnym wykresie pokazuje wartosci wszystkich czujnikow z tej samej chwili.
// Kolejnosc zmienia sie przeciagnieciem pasa za nazwe (albo z menu pod prawym
// klawiszem).
public sealed class OverviewPage : ScrollableControl
{
    public static readonly int[] Ranges = { 3, 10, 30, 24 * 60, 7 * 24 * 60 }; // minuty

    private static string RangeText(int minutes) =>
        minutes < 60 ? $"{minutes} min"
        : minutes == 24 * 60 ? Localization.Tr("24 godz.", "24 h") : Localization.Tr("7 dni", "7 days");

    private readonly AppModel _model;
    private readonly Segmented _range;
    private readonly FlatButton _goToSensors;
    private float? _hover;       // pozycja kursora na osi czasu, 0..1
    private int _dragLane = -1;
    private bool _dragMoved;

    public event Action? SensorsRequested;

    public OverviewPage(AppModel model)
    {
        _model = model;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        AutoScroll = true;
        AccessibleName = Localization.Tr("Podgląd", "Overview");

        _range = new Segmented(Localization.Tr("Zakres czasu", "Time range"), Ranges.Select(RangeText).ToArray());
        _range.SetSelected(Array.IndexOf(Ranges, model.Settings.OverviewMinutes));
        _range.Picked += i =>
        {
            _model.Settings.OverviewMinutes = Ranges[i];
            _model.Settings.Save();
            Invalidate();
        };
        Controls.Add(_range);

        _goToSensors = new FlatButton(Localization.Tr("Wybierz czujniki", "Choose sensors")) { Primary = true };
        _goToSensors.Click += (_, _) => SensorsRequested?.Invoke();
        Controls.Add(_goToSensors);
    }

    private int S(float px) => Ui.Scale(this, px);
    private List<string> Pins => _model.Settings.PinnedSensors;

    private int HeaderHeight => S(66);
    private int AxisHeight => S(34);
    private int LaneHeight => Pins.Count == 0 ? 0
        : Math.Clamp((ClientSize.Height - HeaderHeight - AxisHeight - S(8)) / Pins.Count, S(64), S(96));

    // Kolumny: nazwa | wartosc | wykres | min/srednia/maks
    private (int NameX, int ValueX, int ChartX, int ChartW, int StatsX, int StatsW) Columns()
    {
        int left = S(28), right = ClientSize.Width - S(28), statsW = S(92), gap = S(14);
        int nameW = Math.Clamp(ClientSize.Width / 5, S(120), S(220)), valueW = S(124);
        int valueX = left + nameW + gap, chartX = valueX + valueW + gap, statsX = right - statsW;
        return (left, valueX, chartX, Math.Max(S(40), statsX - gap - chartX), statsX, statsW);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        if (_goToSensors == null) return; // AutoScroll uklada kontrolke juz w konstruktorze
        var size = _range.GetPreferredSize(Size.Empty);
        _range.SetBounds(ClientSize.Width - S(28) - size.Width, S(18) + AutoScrollPosition.Y, size.Width, size.Height);
        _range.Visible = Pins.Count > 0;

        var button = _goToSensors.GetPreferredSize(Size.Empty);
        _goToSensors.SetBounds(S(28), S(124), button.Width, button.Height);
        _goToSensors.Visible = Pins.Count == 0;

        var needed = HeaderHeight + LaneHeight * Pins.Count + AxisHeight;
        AutoScrollMinSize = new Size(0, Pins.Count > 0 && needed > ClientSize.Height ? needed : 0);
        base.OnLayout(e);
    }

    public void RefreshView()
    {
        PerformLayout();
        Invalidate();
    }

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); PerformLayout(); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        int scroll = AutoScrollPosition.Y;
        var minutes = _model.Settings.OverviewMinutes;
        var window = TimeSpan.FromMinutes(minutes);
        var title = new Rectangle(S(28), S(16) + scroll, S(420), S(36));

        if (Pins.Count == 0)
        {
            Ui.Draw(g, Localization.Tr("Podgląd", "Overview"), Ui.Number(this, 24), title, Ui.P.Fg);
            Ui.Draw(g, Localization.Tr("Oznacz gwiazdką czujniki, które chcesz tu widzieć.", "Star the sensors you want to see here."),
                Ui.Text(this, 14), new Rectangle(S(28), S(80), ClientSize.Width - S(56), S(28)), Ui.P.Muted);
            return;
        }

        var ago = _hover is float h ? TimeSpan.FromSeconds((1 - h) * window.TotalSeconds) : TimeSpan.Zero;
        Ui.Draw(g, AgoText(ago, window), Ui.Number(this, 24), title, Ui.P.Fg);

        var c = Columns();
        int laneH = LaneHeight, y = HeaderHeight + scroll;
        using var line = new Pen(Ui.P.Line);
        for (int i = 0; i < Pins.Count; i++, y += laneH)
        {
            if (y + laneH < 0 || y > ClientSize.Height) continue;
            DrawLane(g, Pins[i], y, laneH, c, window, ago, line, dragged: i == _dragLane && _dragMoved);
        }
        g.DrawLine(line, c.NameX, y, c.StatsX + c.StatsW, y);

        var axis = new Rectangle(c.ChartX, y + S(6), c.ChartW, S(18));
        var small = Ui.Text(this, 12);
        if (ChartPainter.IsLong(window))
        {
            var now = DateTime.UtcNow;
            var lastX = int.MinValue / 2;
            foreach (var (utc, label) in ChartPainter.Ticks(window))
            {
                var x = c.ChartX + (int)((1 - (now - utc) / window) * c.ChartW);
                // Podpis przy samej krawedzi nie miesci sie albo wchodzi na "teraz"
                if (x < c.ChartX + S(16) || x > c.ChartX + c.ChartW - S(58) || x - lastX < S(44)) continue;
                lastX = x;
                Ui.Draw(g, label, small, new Rectangle(x - S(30), axis.Y, S(60), axis.Height), Ui.P.Muted, Ui.Center);
            }
        }
        else
        {
            Ui.Draw(g, $"-{minutes} min", small, axis, Ui.P.Muted);
            Ui.Draw(g, minutes == 3 ? "-90 s" : $"-{minutes / 2} min", small, axis, Ui.P.Muted, Ui.Center);
        }
        Ui.Draw(g, Localization.Tr("teraz", "now"), small, axis, Ui.P.Muted, Ui.Right);

        if (_hover is float hover)
        {
            using var cross = new Pen(Color.FromArgb(150, Ui.P.Fg));
            var x = c.ChartX + (int)(hover * c.ChartW);
            g.DrawLine(cross, x, HeaderHeight + scroll, x, y);
        }
    }

    private void DrawLane(Graphics g, string key, int y, int laneH, (int NameX, int ValueX, int ChartX, int ChartW, int StatsX, int StatsW) c,
        TimeSpan window, TimeSpan ago, Pen line, bool dragged)
    {
        if (dragged)
            Ui.FillRounded(g, new RectangleF(c.NameX - S(12), y + 1, c.StatsX + c.StatsW - c.NameX + S(24), laneH - 1), S(6), Ui.P.Raise);
        else
            g.DrawLine(line, c.NameX, y, c.StatsX + c.StatsW, y);

        var (name, unit) = AppModel.Split(key);
        var chart = new RectangleF(c.ChartX, y + S(10), c.ChartW, laneH - S(20));
        var stats = ChartPainter.Draw(g, chart, _model, key, window, S(2), area: true);

        float? value = ago == TimeSpan.Zero ? Current(key) : ChartPainter.ValueAt(_model, key, DateTime.UtcNow - ago, window);
        var dot = value is float d && stats.HasData ? _model.ColorOf(key, d, stats.Min, stats.Max) : Ui.P.Track;
        Ui.FillCircle(g, c.NameX + S(5), y + laneH / 2f, S(4.5f), dot);
        TextRenderer.DrawText(g, name, Ui.Text(this, 14), new Rectangle(c.NameX + S(19), y + S(4), c.ValueX - c.NameX - S(27), laneH - S(8)), Ui.P.Fg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        var big = Ui.Number(this, 34);
        var text = value is float v ? _model.Format(v, unit) : "\u2013";
        var width = Ui.Width(text, big);
        Ui.Draw(g, text, big, new Rectangle(c.ValueX, y, width + S(2), laneH), value == null ? Ui.P.Muted : Ui.P.Fg);
        if (value != null)
            Ui.Draw(g, _model.DisplayUnit(unit), Ui.Number(this, 15), new Rectangle(c.ValueX + width + S(5), y + S(6), S(50), laneH), Ui.P.Muted);

        if (!stats.HasData) return;
        var font = Ui.Text(this, 12);
        int row = S(17), top = y + (laneH - row * 3) / 2;
        foreach (var (label, number) in new[] { (Localization.Tr("maks.", "max"), stats.Max), (Localization.Tr("śr.", "avg"), stats.Avg), (Localization.Tr("min.", "min"), stats.Min) })
        {
            var r = new Rectangle(c.StatsX, top, c.StatsW, row);
            Ui.Draw(g, label, font, r, Ui.P.Muted);
            Ui.Draw(g, _model.Format(number, unit), font, r, Ui.P.Fg, Ui.Right);
            top += row;
        }
    }

    // Biezaca wartosc bierzemy z ostatniej probki; czujnik, ktory zniknal,
    // pokazuje kreske zamiast ostatniej znanej liczby
    private float? Current(string key) =>
        _model.History.Samples.Count > 0 && _model.History.Samples[^1].Values.TryGetValue(key, out var v) ? v : null;

    private static string AgoText(TimeSpan ago, TimeSpan window)
    {
        if (ChartPainter.IsLong(window) && ago > TimeSpan.Zero)
        {
            var t = DateTime.Now - ago;
            return t.Date == DateTime.Today ? Localization.Tr($"Dziś, {t:HH:mm}", $"Today, {t:HH:mm}")
                : t.Date == DateTime.Today.AddDays(-1) ? Localization.Tr($"Wczoraj, {t:HH:mm}", $"Yesterday, {t:HH:mm}")
                : $"{t.Day}.{t.Month:00}, {t:HH:mm}";
        }
        int s = (int)ago.TotalSeconds;
        if (s < 1) return Localization.Tr("Teraz", "Now");
        var text = s < 60 ? $"{s} s" : $"{s / 60} min {s % 60:00} s";
        return Localization.Tr($"{text} temu", $"{text} ago");
    }

    // ---- Mysz ------------------------------------------------------------

    private int LaneAt(int y)
    {
        var offset = y - HeaderHeight - AutoScrollPosition.Y;
        if (offset < 0 || LaneHeight == 0) return -1;
        var i = offset / LaneHeight;
        return i < Pins.Count ? i : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragLane >= 0)
        {
            var target = LaneAt(Math.Clamp(e.Y, HeaderHeight, Math.Max(HeaderHeight, HeaderHeight + LaneHeight * Pins.Count - 1)));
            if (target >= 0 && target != _dragLane)
            {
                _dragMoved = true;
                var from = _dragLane;
                _dragLane = target;
                _model.MovePin(from, target, save: false);
            }
            return;
        }

        var c = Columns();
        var lane = LaneAt(e.Y);
        bool onChart = lane >= 0 && e.X >= c.ChartX && e.X <= c.ChartX + c.ChartW;
        float? hover = onChart ? (e.X - c.ChartX) / (float)c.ChartW : null;
        Cursor = onChart ? Cursors.Cross : lane >= 0 && e.X < c.ChartX ? Cursors.SizeNS : Cursors.Default;
        if (hover != _hover) { _hover = hover; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover != null) { _hover = null; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && e.X < Columns().ChartX) { _dragLane = LaneAt(e.Y); _dragMoved = false; }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragLane >= 0 && _dragMoved) _model.MovePin(0, 0, save: true);
        _dragLane = -1;
        Invalidate();

        if (e.Button == MouseButtons.Right && LaneAt(e.Y) is >= 0 and var lane) ShowLaneMenu(lane, e.Location);
    }

    private void ShowLaneMenu(int lane, Point at)
    {
        var up = new ToolStripMenuItem(Localization.Tr("Przesuń w górę", "Move up"), null, (_, _) => _model.MovePin(lane, lane - 1, true)) { Enabled = lane > 0 };
        var down = new ToolStripMenuItem(Localization.Tr("Przesuń w dół", "Move down"), null, (_, _) => _model.MovePin(lane, lane + 1, true)) { Enabled = lane < Pins.Count - 1 };
        var key = Pins[lane];
        var remove = new ToolStripMenuItem(Localization.Tr("Usuń z podglądu", "Remove from overview"), null, (_, _) => _model.TogglePin(key));
        var menu = Ui.Menu(up, down, new ToolStripSeparator(), remove);
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(this, at);
    }

    internal void SetHoverForTest(float? hover) { _hover = hover; Invalidate(); }
}
