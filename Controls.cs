using System.Drawing.Drawing2D;

namespace TTMon;

// Kontrolki rysowane wlasnorecznie w kolorach Ui.P. Wszystkie dzialaja tez z
// klawiatury (Tab + spacja/strzalki) i maja nazwy dla czytnikow ekranu.
public abstract class UiControl : Control
{
    protected bool Hovered { get; private set; }

    protected UiControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        TabStop = true;
        Cursor = Cursors.Hand;
    }

    protected int S(float px) => Ui.Scale(this, px);

    protected override void OnMouseEnter(EventArgs e) { Hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (CanSelect) Focus();
        base.OnMouseDown(e);
    }

    // Obwodka tylko przy obsludze z klawiatury, nie po kliknieciu mysza
    protected bool ShowFocus => Focused && ShowFocusCues;
}

public sealed class FlatButton : UiControl
{
    public bool Primary { get; set; }

    public FlatButton(string text)
    {
        Text = text;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = text;
    }

    public override Size GetPreferredSize(Size proposed) =>
        new(Ui.Width(Text, Ui.Text(this, 13, Primary)) + S(32), S(34));

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Ui.P;
        var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        if (Primary)
            Ui.FillRounded(e.Graphics, r, S(6), Enabled ? p.Action : p.Raise);
        else
        {
            if (Hovered && Enabled) Ui.FillRounded(e.Graphics, r, S(6), p.Raise);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Ui.Rounded(r, S(6));
            using var pen = new Pen(p.Track);
            e.Graphics.DrawPath(pen, path);
        }
        var color = !Enabled ? p.Muted : Primary ? p.ActionFg : p.Fg;
        Ui.Draw(e.Graphics, Text, Ui.Text(this, 13, Primary), ClientRectangle, color, Ui.Center);
        if (ShowFocus) Ui.FocusRing(e.Graphics, RectangleF.Inflate(r, -2, -2), S(5));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }
}

// Pozycja menu po lewej stronie okna glownego
public sealed class NavButton : UiControl
{
    private readonly string _icon;
    private bool _active, _marked;

    public NavButton(string text, string icon)
    {
        Text = text;
        _icon = icon;
        AccessibleRole = AccessibleRole.PageTab;
        AccessibleName = text;
    }

    public bool Active { get => _active; set { _active = value; Invalidate(); } }
    public bool Marked { get => _marked; set { if (_marked != value) { _marked = value; Invalidate(); } } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (_active || Hovered) Ui.FillRounded(g, new RectangleF(0, 0, Width, Height), S(6), Ui.P.Raise);
        var color = _active ? Ui.P.Fg : Ui.P.Muted;
        DrawIcon(g, new RectangleF(S(10), (Height - S(18)) / 2f, S(18), S(18)), color);
        Ui.Draw(g, Text, Ui.Text(this, 14), new Rectangle(S(38), 0, Width - S(56), Height), color);
        if (_marked) Ui.FillCircle(g, Width - S(14), Height / 2f, S(4), Ui.P.Mark);
        if (ShowFocus) Ui.FocusRing(g, new RectangleF(1, 1, Width - 2, Height - 2), S(6));
    }

    private void DrawIcon(Graphics g, RectangleF r, Color color)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(r.Width / 18f, r.Height / 18f);
        using var pen = new Pen(color, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (_icon)
        {
            case "overview":
                g.DrawLines(pen, new PointF[] { new(2, 12), new(5.5f, 7), new(8.5f, 10), new(12, 4), new(16, 10) });
                g.DrawLine(pen, 2, 15.5f, 16, 15.5f);
                break;
            case "sensors":
                foreach (var (y, x) in new[] { (4f, 6f), (9f, 12f), (14f, 8f) })
                {
                    g.DrawLine(pen, 3, y, 15, y);
                    g.DrawLine(pen, x, y - 1.5f, x, y + 1.5f);
                }
                break;
            case "settings":
                g.DrawEllipse(pen, 6.3f, 6.3f, 5.4f, 5.4f);
                for (int i = 0; i < 8; i++)
                {
                    var a = i * Math.PI / 4;
                    g.DrawLine(pen, 9 + (float)Math.Cos(a) * 5.2f, 9 + (float)Math.Sin(a) * 5.2f, 9 + (float)Math.Cos(a) * 7.2f, 9 + (float)Math.Sin(a) * 7.2f);
                }
                break;
            default:
                g.DrawEllipse(pen, 2, 2, 14, 14);
                g.DrawLine(pen, 9, 8.2f, 9, 12.4f);
                g.DrawLine(pen, 9, 5.5f, 9, 5.7f);
                break;
        }
        g.Restore(state);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }
}

// Rzad opcji. Zwykly: dokladnie jedna wybrana. Multi: kazda wlacza sie osobno.
public sealed class Segmented : UiControl
{
    private readonly string[] _items;
    private readonly bool[] _on;
    private int _cursor;

    public bool Multi { get; }
    public event Action<int>? Picked;

    public Segmented(string name, string[] items, bool multi = false)
    {
        _items = items;
        _on = new bool[items.Length];
        Multi = multi;
        AccessibleName = name;
        AccessibleRole = AccessibleRole.Grouping;
        UpdateDescription();
    }

    public void SetSelected(int index)
    {
        for (int i = 0; i < _on.Length; i++) _on[i] = i == index;
        _cursor = Math.Max(0, index);
        UpdateDescription();
        Invalidate();
    }

    public void SetOn(int index, bool on)
    {
        _on[index] = on;
        UpdateDescription();
        Invalidate();
    }

    private void UpdateDescription() =>
        AccessibleDescription = string.Join(", ", _items.Where((_, i) => _on[i]));

    private int ItemWidth(int i) => Ui.Width(_items[i], Ui.Text(this, 13)) + S(20);

    public override Size GetPreferredSize(Size proposed) =>
        new(_items.Select((_, i) => ItemWidth(i) + S(2)).Sum() + S(4), S(34));

    private IEnumerable<Rectangle> Cells()
    {
        int x = S(3);
        for (int i = 0; i < _items.Length; i++)
        {
            var w = ItemWidth(i);
            yield return new Rectangle(x, S(3), w, Height - S(6));
            x += w + S(2);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Ui.FillRounded(g, new RectangleF(0, 0, Width, Height), S(7), Ui.P.Raise);
        int i = 0;
        foreach (var cell in Cells())
        {
            if (_on[i]) Ui.FillRounded(g, cell, S(5), Ui.P.Pill);
            Ui.Draw(g, _items[i], Ui.Text(this, 13), cell, _on[i] ? Ui.P.Fg : Ui.P.Muted, Ui.Center);
            if (ShowFocus && i == _cursor) Ui.FocusRing(g, RectangleF.Inflate(cell, -1, -1), S(5));
            i++;
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = 0;
        foreach (var cell in Cells())
        {
            if (e.X >= cell.Left - S(1) && e.X < cell.Right + S(1)) { Pick(i); break; }
            i++;
        }
        base.OnMouseClick(e);
    }

    private void Pick(int i)
    {
        _cursor = i;
        if (Multi) SetOn(i, !_on[i]);
        else if (_on[i]) return;
        else SetSelected(i);
        Picked?.Invoke(i);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var step = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : 0;
        if (step != 0)
        {
            _cursor = Math.Clamp(_cursor + step, 0, _items.Length - 1);
            if (Multi) Invalidate(); else Pick(_cursor);
        }
        else if (e.KeyCode == Keys.Space) Pick(_cursor);
        base.OnKeyDown(e);
    }

    // Do testow: tekst zaznaczonych pozycji
    internal bool IsOn(int index) => _on[index];
}

public sealed class ToggleSwitch : UiControl
{
    private bool _checked;
    public event Action<bool>? Toggled;

    public ToggleSwitch(string name)
    {
        AccessibleName = name;
        AccessibleRole = AccessibleRole.CheckButton;
    }

    public bool Checked
    {
        get => _checked;
        set { _checked = value; AccessibleDescription = value ? "1" : "0"; Invalidate(); }
    }

    public override Size GetPreferredSize(Size proposed) => new(S(42), S(24));

    protected override void OnPaint(PaintEventArgs e)
    {
        Ui.FillRounded(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Height, !Enabled ? Ui.P.Track : _checked ? Ui.P.On : Ui.P.Off);
        var radius = Height / 2f - S(3);
        Ui.FillCircle(e.Graphics, _checked ? Width - 1 - S(3) - radius : S(3) + radius, (Height - 1) / 2f, radius, Enabled ? Color.White : Ui.P.Bg);
        if (ShowFocus) Ui.FocusRing(e.Graphics, new RectangleF(1, 1, Width - 3, Height - 3), Height);
    }

    protected override void OnClick(EventArgs e)
    {
        Checked = !Checked;
        Toggled?.Invoke(Checked);
        base.OnClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }
}

// Lista rozwijana: przycisk z biezaca wartoscia, opcje w menu
public sealed class DropButton : UiControl
{
    private readonly string[] _items;
    private int _index;
    public event Action<int>? Picked;

    public DropButton(string name, string[] items)
    {
        _items = items;
        AccessibleName = name;
        AccessibleRole = AccessibleRole.ComboBox;
    }

    public int SelectedIndex
    {
        get => _index;
        set { _index = Math.Clamp(value, 0, _items.Length - 1); AccessibleDescription = _items[_index]; Invalidate(); }
    }

    public override Size GetPreferredSize(Size proposed) =>
        new(Math.Min(S(230), _items.Max(t => Ui.Width(t, Ui.Text(this, 13))) + S(44)), S(34));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Ui.FillRounded(g, new RectangleF(0, 0, Width, Height), S(7), Hovered ? Ui.P.Track : Ui.P.Raise);
        Ui.Draw(g, _items[_index], Ui.Text(this, 13), new Rectangle(S(12), 0, Width - S(40), Height), Ui.P.Fg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Ui.P.Muted, S(1.5f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float cx = Width - S(17), cy = Height / 2f;
        g.DrawLines(pen, new PointF[] { new(cx - S(4), cy - S(2)), new(cx, cy + S(2)), new(cx + S(4), cy - S(2)) });
        if (ShowFocus) Ui.FocusRing(g, new RectangleF(1, 1, Width - 2, Height - 2), S(7));
    }

    protected override void OnClick(EventArgs e)
    {
        var menu = Ui.Menu(_items.Select((text, i) =>
        {
            var item = new ToolStripMenuItem(text.Replace("&", "&&")) { Checked = i == _index };
            item.Click += (_, _) => Pick(i);
            return (ToolStripItem)item;
        }).ToArray());
        menu.Font = Ui.Text(this, 13);
        // Zwolnic dopiero po obsluzeniu klikniecia, ktore zamknelo menu
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(this, new Point(0, Height + S(2)));
        base.OnClick(e);
    }

    private void Pick(int i)
    {
        if (i == _index) return;
        SelectedIndex = i;
        Picked?.Invoke(i);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) OnClick(EventArgs.Empty);
        else if (e.KeyCode == Keys.Up) Pick(Math.Max(0, _index - 1));
        else if (e.KeyCode == Keys.Down) Pick(Math.Min(_items.Length - 1, _index + 1));
        base.OnKeyDown(e);
    }
}

// Pasek z dwoma uchwytami: od ilu "chlodno", od ilu "goraco". Kolory paska
// pokazuja od razu, jaki kolor dostanie dana wartosc.
public sealed class RangeSlider : UiControl
{
    private readonly int _min, _max;
    private readonly string _unit;
    private int _low, _high, _drag = -1, _active;
    public event Action<int, int>? RangeChanged;

    public RangeSlider(string name, int min, int max, string unit)
    {
        Text = name;
        _min = min;
        _max = max;
        _unit = unit;
        AccessibleName = name;
        AccessibleRole = AccessibleRole.Slider;
    }

    public void SetRange(float low, float high)
    {
        _low = Math.Clamp((int)low, _min, _max - 1);
        _high = Math.Clamp((int)high, _low + 1, _max);
        AccessibleDescription = $"{_low} - {_high} {_unit}";
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposed) => new(S(300), S(48));

    private float TrackLeft => S(9);
    private float TrackWidth => Width - S(18);
    private float X(int value) => TrackLeft + (value - _min) / (float)(_max - _min) * TrackWidth;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var font = Ui.Text(this, 13);
        var top = new Rectangle(0, 0, Width, S(20));
        Ui.Draw(g, Text, font, top, Ui.P.Fg);
        Ui.Draw(g, Localization.Tr($"od {_low} do {_high} {_unit}", $"{_low} to {_high} {_unit}"), font, top, Ui.P.Muted, Ui.Right);

        var track = new RectangleF(TrackLeft, S(30), TrackWidth, S(10));
        using (var brush = new LinearGradientBrush(RectangleF.Inflate(track, 1, 0), Color.Black, Color.White, LinearGradientMode.Horizontal))
        {
            const int stops = 32;
            var blend = new ColorBlend(stops + 1);
            for (int i = 0; i <= stops; i++)
            {
                blend.Positions[i] = i / (float)stops;
                blend.Colors[i] = GradientPalette.Sample(GradientPalette.Normalize(_min + blend.Positions[i] * (_max - _min), _low, _high));
            }
            brush.InterpolationColors = blend;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Ui.Rounded(track, track.Height / 2);
            g.FillPath(brush, path);
        }

        for (int i = 0; i < 2; i++)
        {
            var x = X(i == 0 ? _low : _high);
            var cy = track.Top + track.Height / 2;
            Ui.FillCircle(g, x, cy, S(9), Ui.P.Bg);
            Ui.FillCircle(g, x, cy, S(7), ShowFocus && _active == i ? Ui.P.Mark : Ui.P.Fg);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        _drag = _active = Math.Abs(e.X - X(_low)) <= Math.Abs(e.X - X(_high)) ? 0 : 1;
        MoveThumb(_drag, ValueAt(e.X));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag >= 0) MoveThumb(_drag, ValueAt(e.X));
    }

    protected override void OnMouseUp(MouseEventArgs e) { _drag = -1; base.OnMouseUp(e); }

    private int ValueAt(int x) => (int)Math.Round(_min + (x - TrackLeft) / TrackWidth * (_max - _min));

    private void MoveThumb(int thumb, int value)
    {
        var (low, high) = (_low, _high);
        if (thumb == 0) low = Math.Clamp(value, _min, _high - 1);
        else high = Math.Clamp(value, _low + 1, _max);
        if (low == _low && high == _high) return;
        SetRange(low, high);
        RangeChanged?.Invoke(_low, _high);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var step = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : 0;
        if (step != 0) MoveThumb(_active, (_active == 0 ? _low : _high) + step);
        else if (e.KeyCode == Keys.Space) { _active = 1 - _active; Invalidate(); }
        base.OnKeyDown(e);
    }
}

// Pole tekstowe w zaokraglonej ramce (natywny TextBox w srodku)
public sealed class TextField : Control
{
    public TextBox Box { get; } = new() { BorderStyle = BorderStyle.None };

    public TextField(string name, string placeholder = "")
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Box.AccessibleName = name;
        Box.PlaceholderText = placeholder;
        Controls.Add(Box);
        ApplyTheme();
    }

    public void ApplyTheme()
    {
        Box.BackColor = Ui.P.Raise;
        Box.ForeColor = Ui.P.Fg;
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposed) => new(Ui.Scale(this, 200), Ui.Scale(this, 34));

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Box.Font = Ui.Text(this, 13);
        var pad = Ui.Scale(this, 12);
        Box.SetBounds(pad, (Height - Box.Height) / 2, Math.Max(10, Width - pad * 2), Box.Height);
    }

    protected override void OnClick(EventArgs e) { Box.Focus(); base.OnClick(e); }

    protected override void OnPaint(PaintEventArgs e) =>
        Ui.FillRounded(e.Graphics, new RectangleF(0, 0, Width, Height), Ui.Scale(this, 7), Ui.P.Raise);
}
