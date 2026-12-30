using System.Drawing.Drawing2D;

namespace TTMon;

// Wszystkie czujniki, pogrupowane wedlug urzadzen. Gwiazdka dodaje do podgladu
// (zastapila osobne okno z dwiema listami), prawy klawisz ukrywa.
public sealed class SensorsPage : Control
{
    private readonly AppModel _model;
    private readonly TextField _search;
    private readonly Segmented _hidden;
    private readonly SensorList _list;

    public SensorsPage(AppModel model)
    {
        _model = model;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        AccessibleName = Localization.Tr("Czujniki", "Sensors");

        _search = new TextField(Localization.Tr("Szukaj czujnika", "Search sensors"), Localization.Tr("Szukaj", "Search"));
        _search.Box.TextChanged += (_, _) => _list!.SetFilter(_search.Box.Text, _hidden!.IsOn(0));
        _hidden = new Segmented(Localization.Tr("Ukryte czujniki", "Hidden sensors"), new[] { Localization.Tr("Pokaż ukryte", "Show hidden") }, multi: true);
        _hidden.Picked += _ => _list!.SetFilter(_search.Box.Text, _hidden.IsOn(0));
        _list = new SensorList(model);
        Controls.AddRange(new Control[] { _search, _hidden, _list });
    }

    private int S(float px) => Ui.Scale(this, px);
    private int FooterHeight => S(42);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var chip = _hidden.GetPreferredSize(Size.Empty);
        int right = Width - S(28), searchW = Math.Min(S(260), Width / 3);
        _search.SetBounds(right - searchW, S(18), searchW, S(34));
        _hidden.SetBounds(right - searchW - S(10) - chip.Width, S(18), chip.Width, chip.Height);
        _list.SetBounds(0, S(92), Width, Math.Max(S(50), Height - S(92) - FooterHeight));
    }

    public void RefreshView()
    {
        _list.Rebuild();
        Invalidate();
    }

    public void ApplyTheme()
    {
        _search.ApplyTheme();
        Ui.StyleScrollbars(_list);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Ui.Draw(g, Localization.Tr("Czujniki", "Sensors"), Ui.Number(this, 24), new Rectangle(S(28), S(16), S(200), S(36)), Ui.P.Fg);

        var c = _list.Columns();
        var font = Ui.Text(this, 12);
        var row = new Rectangle(0, S(66), 0, S(20));
        void Head(string text, int x, int w, TextFormatFlags flags) => Ui.Draw(g, text, font, row with { X = x, Width = w }, Ui.P.Muted, flags);
        Head(Localization.Tr("Nazwa", "Name"), c.NameX, c.NameW, Ui.Left);
        Head(Localization.Tr("Teraz", "Now"), c.NowX, c.NowW, Ui.Right);
        Head(Localization.Tr("Zakres z 30 min", "Range, 30 min"), c.RangeX, c.RangeW, Ui.Center);
        Head(Localization.Tr("Średnia", "Average"), c.AvgX, c.AvgW, Ui.Right);

        var y = Height - FooterHeight;
        using var pen = new Pen(Ui.P.Line);
        g.DrawLine(pen, 0, y, Width, y);
        var count = _model.Settings.PinnedSensors.Count;
        var hint = Localization.Tr($"Gwiazdka dodaje czujnik do podglądu, prawy klawisz go ukrywa. W podglądzie: {count}",
            $"The star adds a sensor to the overview, right-click hides it. In overview: {count}");
        Ui.Draw(g, hint, Ui.Text(this, 13), new Rectangle(S(28), y, Width - S(56), FooterHeight), Ui.P.Muted);
    }
}

public sealed class SensorList : ScrollableControl
{
    private sealed record Row(string? Header, string Key, string Label, string Unit, float? Value, bool Hidden);

    private readonly AppModel _model;
    private List<Row> _rows = new();
    private string _filter = "";
    private bool _showHidden;
    private int _selected = -1, _hoverRow = -1;

    public SensorList(AppModel model)
    {
        _model = model;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        AutoScroll = true;
        AccessibleRole = AccessibleRole.List;
        AccessibleName = Localization.Tr("Lista czujników", "Sensor list");
    }

    private int S(float px) => Ui.Scale(this, px);
    private int RowHeight => S(31);

    public (int NameX, int NameW, int NowX, int NowW, int RangeX, int RangeW, int AvgX, int AvgW) Columns()
    {
        int left = S(28), right = Width - S(28) - SystemInformation.VerticalScrollBarWidth, gap = S(14);
        int avgW = S(84), nowW = S(110), rangeW = Math.Clamp(Width / 4, S(170), S(300));
        int avgX = right - avgW, rangeX = avgX - gap - rangeW, nowX = rangeX - gap - nowW, nameX = left + S(40);
        return (nameX, Math.Max(S(60), nowX - gap - nameX), nowX, nowW, rangeX, rangeW, avgX, avgW);
    }

    public void SetFilter(string filter, bool showHidden)
    {
        _filter = filter.Trim();
        _showHidden = showHidden;
        _selected = -1;
        Rebuild();
    }

    public void Rebuild()
    {
        var selectedKey = _selected >= 0 && _selected < _rows.Count ? _rows[_selected].Key : null;
        var rows = new List<Row>();

        var groups = _model.Sensors.GroupBy(s => s.Group)
            .Select(g => (Name: g.Key, Items: g.Select(s => (s.Key, s.Label, s.Unit, s.Value))));
        if (_model.MeasuresWan)
            groups = groups.Prepend(("Internet", new[] { (AppModel.WanKey, Localization.Tr("Opóźnienie WAN", "WAN latency"), "ms", (float?)_model.WanMs) }.AsEnumerable()));

        foreach (var (name, items) in groups)
        {
            var visible = items
                .Select(s => new Row(null, s.Item1, s.Item2, s.Item3, s.Item4, _model.Settings.HiddenSensors.Contains(s.Item1)))
                .Where(r => (_showHidden || !r.Hidden)
                            && (_filter.Length == 0 || $"{name} {r.Label} {r.Unit}".Contains(_filter, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (visible.Count == 0) continue;
            rows.Add(new Row(name, "", "", "", null, false));
            rows.AddRange(visible);
        }

        _rows = rows;
        _selected = selectedKey == null ? -1 : _rows.FindIndex(r => r.Header == null && r.Key == selectedKey);
        var size = new Size(0, _rows.Count * RowHeight + S(8));
        if (AutoScrollMinSize != size) AutoScrollMinSize = size;
        Invalidate();
    }

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var c = Columns();
        var stats = _model.History.Stats;
        var font = Ui.Text(this, 13);
        var small = Ui.Text(this, 12);
        using var line = new Pen(Ui.P.Line);

        if (_rows.Count == 0)
        {
            Ui.Draw(g, _model.Sensors.Count == 0 ? Localization.Tr("Czekam na pierwszy odczyt.", "Waiting for the first reading.")
                : Localization.Tr("Nic nie pasuje do wyszukiwania.", "Nothing matches the search."), font, new Rectangle(S(28), S(10), Width - S(56), S(30)), Ui.P.Muted);
            return;
        }

        int first = Math.Max(0, -AutoScrollPosition.Y / RowHeight);
        for (int i = first; i < _rows.Count; i++)
        {
            int y = AutoScrollPosition.Y + i * RowHeight;
            if (y > Height) break;
            var row = _rows[i];

            if (row.Header != null)
            {
                g.DrawLine(line, S(28), y, c.AvgX + c.AvgW, y);
                Ui.Draw(g, row.Header, Ui.Text(this, 13, bold: true), new Rectangle(S(28), y + S(2), Width - S(80), RowHeight), Ui.P.Fg);
                continue;
            }

            if (i == _hoverRow || (i == _selected && Focused))
                Ui.FillRounded(g, new RectangleF(S(20), y, c.AvgX + c.AvgW - S(12), RowHeight), S(5), Ui.P.Raise);

            var pinned = _model.IsPinned(row.Key);
            DrawStar(g, S(28) + S(15), y + RowHeight / 2f, pinned);

            var color = row.Hidden ? Ui.P.Muted : Ui.P.Fg;
            Ui.Draw(g, row.Label, font, new Rectangle(c.NameX, y, c.NameW, RowHeight), color);
            var now = row.Value is float v ? $"{_model.Format(v, row.Unit)} {_model.DisplayUnit(row.Unit)}" : "\u2013";
            Ui.Draw(g, now, Ui.Number(this, 15), new Rectangle(c.NowX, y, c.NowW, RowHeight), row.Value == null ? Ui.P.Muted : color, Ui.Right);

            if (!stats.TryGetValue(row.Key, out var st)) continue;
            int side = S(52);
            Ui.Draw(g, _model.Format(st.Min, row.Unit), small, new Rectangle(c.RangeX, y, side, RowHeight), Ui.P.Muted, Ui.Right);
            Ui.Draw(g, _model.Format(st.Max, row.Unit), small, new Rectangle(c.RangeX + c.RangeW - side, y, side, RowHeight), Ui.P.Muted);
            float trackX = c.RangeX + side + S(8), trackW = c.RangeW - 2 * (side + S(8)), cy = y + RowHeight / 2f;
            Ui.FillRounded(g, new RectangleF(trackX, cy - S(2), trackW, S(4)), S(2), Ui.P.Track);
            if (row.Value is float value)
            {
                var t = st.Max > st.Min ? Math.Clamp((value - st.Min) / (st.Max - st.Min), 0, 1) : 0.5f;
                Ui.FillRounded(g, new RectangleF(trackX + t * trackW - S(2), cy - S(6), S(4), S(12)), S(2), _model.ColorOf(row.Key, value, st.Min, st.Max));
            }
            Ui.Draw(g, _model.Format(st.Avg, row.Unit), small, new Rectangle(c.AvgX, y, c.AvgW, RowHeight), Ui.P.Muted, Ui.Right);
        }
    }

    private void DrawStar(Graphics g, float cx, float cy, bool filled)
    {
        var points = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            var radius = i % 2 == 0 ? S(7) : S(7) * 0.45f;
            var angle = -Math.PI / 2 + i * Math.PI / 5;
            points[i] = new PointF(cx + (float)Math.Cos(angle) * radius, cy + (float)Math.Sin(angle) * radius);
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (filled)
        {
            using var brush = new SolidBrush(Ui.P.Mark);
            g.FillPolygon(brush, points);
        }
        using var pen = new Pen(filled ? Ui.P.Mark : Ui.P.Muted, S(1.3f)) { LineJoin = LineJoin.Round };
        g.DrawPolygon(pen, points);
        g.SmoothingMode = SmoothingMode.Default;
    }

    private int RowAt(int y)
    {
        var i = (y - AutoScrollPosition.Y) / RowHeight;
        return i >= 0 && i < _rows.Count && _rows[i].Header == null ? i : -1;
    }

    private bool OnStar(Point p) => p.X >= S(24) && p.X < S(28) + S(34);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var row = RowAt(e.Y);
        Cursor = row >= 0 && OnStar(e.Location) ? Cursors.Hand : Cursors.Default;
        if (row != _hoverRow) { _hoverRow = row; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hoverRow = -1; Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        _selected = RowAt(e.Y);
        if (_selected < 0) return;
        var row = _rows[_selected];
        if (e.Button == MouseButtons.Left && OnStar(e.Location)) _model.TogglePin(row.Key);
        else if (e.Button == MouseButtons.Right) ShowMenu(row, e.Location);
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        var i = RowAt(e.Y);
        if (e.Button == MouseButtons.Left && i >= 0 && !OnStar(e.Location)) _model.TogglePin(_rows[i].Key);
    }

    private void ShowMenu(Row row, Point at)
    {
        var pin = new ToolStripMenuItem(_model.IsPinned(row.Key) ? Localization.Tr("Usuń z podglądu", "Remove from overview") : Localization.Tr("Dodaj do podglądu", "Add to overview"),
            null, (_, _) => _model.TogglePin(row.Key));
        var hide = new ToolStripMenuItem(row.Hidden ? Localization.Tr("Przestań ukrywać", "Unhide") : Localization.Tr("Ukryj na liście", "Hide from list"),
            null, (_, _) => _model.ToggleHidden(row.Key));
        var menu = Ui.Menu(pin, hide);
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(this, at);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int step = e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.Down ? 1 : 0;
        if (step != 0)
        {
            int i = _selected + step;
            while (i >= 0 && i < _rows.Count && _rows[i].Header != null) i += step;
            if (i < 0 || i >= _rows.Count) return;
            _selected = i;
            int top = i * RowHeight, view = -AutoScrollPosition.Y;
            if (top < view + RowHeight) AutoScrollPosition = new Point(0, Math.Max(0, top - RowHeight));
            else if (top + RowHeight > view + ClientSize.Height) AutoScrollPosition = new Point(0, top + RowHeight - ClientSize.Height);
            Invalidate();
        }
        else if (e.KeyCode == Keys.Space && _selected >= 0) _model.TogglePin(_rows[_selected].Key);
    }

    internal int RowCount => _rows.Count;
}
