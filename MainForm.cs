namespace TTMon;

public enum MainPage { Overview, Sensors, Settings, Info }

// Jedno okno z menu po lewej. Zastapilo osobne okna Sensory, Wybor sensorow,
// Ustawienia i Info.
public sealed class MainForm : Form
{
    private readonly AppModel _model;
    private readonly SidePanel _side;
    private readonly Dictionary<MainPage, NavButton> _nav = new();
    private readonly OverviewPage _overview;
    private readonly SensorsPage _sensors;
    private readonly SettingsPage _settings;
    private readonly InfoPage _info;
    private readonly AdminNotice? _notice;
    private bool _themeDark;

    public MainPage Page { get; private set; }

    // Ustawienia zapisane - TrayApplicationContext przebudowuje okno, jesli
    // zmienil sie jezyk
    public event Action? SettingsSaved;

    public MainForm(AppModel model, MainPage page)
    {
        _model = model;
        model.Settings.BeginPreview();

        Text = AppInfo.AppName;
        AutoScaleMode = AutoScaleMode.None; // skalowanie do DPI robi Ui.Scale
        KeyPreview = true;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(S(820), S(540));
        ClientSize = new Size(S(1080), S(720));
        if (model.Settings.MainWindowBounds is [var x, var y, var w, var h]
            && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(x + 40, y, Math.Max(1, w - 80), 30))))
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(x, y, w, h);
        }
        Icon = AppIconLoader.Load() ?? Icon;

        _overview = new OverviewPage(model);
        _overview.SensorsRequested += () => Show(MainPage.Sensors);
        _sensors = new SensorsPage(model);
        _settings = new SettingsPage(model);
        _settings.Saved += () => SettingsSaved?.Invoke();
        _info = new InfoPage(model);
        _side = new SidePanel(model);

        foreach (var (p, text, icon) in new[]
        {
            (MainPage.Overview, Localization.Tr("Podgląd", "Overview"), "overview"),
            (MainPage.Sensors, Localization.Tr("Czujniki", "Sensors"), "sensors"),
            (MainPage.Settings, Localization.Tr("Ustawienia", "Settings"), "settings"),
            (MainPage.Info, "Info", "info"),
        })
        {
            var button = new NavButton(text, icon);
            button.Click += (_, _) => Show(p);
            _nav[p] = button;
            _side.Controls.Add(button);
        }
        _settings.StateChanged += () => _nav[MainPage.Settings].Marked = _settings.ChangeCount > 0;

        Controls.AddRange(new Control[] { _side, _overview, _sensors, _settings, _info });
        if (!AppInfo.IsElevated)
        {
            _notice = new AdminNotice();
            Controls.Add(_notice);
        }

        ApplyTheme();
        Show(page);
        model.DataChanged += OnDataChanged;
        model.SettingsChanged += OnSettingsChanged;
        HandleCreated += (_, _) => ApplyTheme();
    }

    private int S(float px) => Ui.Scale(this, px);

    private Control PageControl(MainPage page) => page switch
    {
        MainPage.Sensors => _sensors,
        MainPage.Settings => _settings,
        MainPage.Info => _info,
        _ => _overview,
    };

    public void Show(MainPage page)
    {
        Page = page;
        foreach (var (p, button) in _nav)
        {
            button.Active = p == page;
            PageControl(p).Visible = p == page;
        }
        RefreshPage();
    }

    private void RefreshPage()
    {
        switch (Page)
        {
            case MainPage.Overview: _overview.RefreshView(); break;
            case MainPage.Sensors: _sensors.RefreshView(); break;
            case MainPage.Settings: _settings.RefreshView(); break;
        }
    }

    private void OnDataChanged()
    {
        if (!Visible || WindowState == FormWindowState.Minimized) return;
        _side.Invalidate();
        RefreshPage();
    }

    private void OnSettingsChanged()
    {
        if (_themeDark != Ui.IsDark) ApplyTheme();
        RefreshPage();
    }

    private void ApplyTheme()
    {
        _themeDark = Ui.IsDark;
        BackColor = Ui.P.Bg;
        ForeColor = Ui.P.Fg;
        _side.BackColor = Ui.P.Side;
        foreach (var page in new Control[] { _overview, _sensors, _settings, _info }) page.BackColor = Ui.P.Bg;
        _sensors.ApplyTheme();
        _settings.ApplyTheme();
        Ui.StyleScrollbars(_overview);
        if (IsHandleCreated) Ui.StyleWindow(this, Ui.P.Side);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_side == null) return; // pierwsze ukladanie idzie jeszcze z konstruktora Form
        int side = S(184), notice = _notice != null ? S(34) : 0;
        _side.SetBounds(0, 0, side, ClientSize.Height);
        int top = S(20) + S(48);
        foreach (var button in _nav.Values)
        {
            button.SetBounds(S(12), top, side - S(24), S(38));
            top += S(42);
        }
        var area = new Rectangle(side, 0, Math.Max(1, ClientSize.Width - side), Math.Max(1, ClientSize.Height - notice));
        foreach (var page in new Control[] { _overview, _sensors, _settings, _info }) page.Bounds = area;
        _notice?.SetBounds(side, area.Bottom, area.Width, notice);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        MinimumSize = new Size(S(820), S(540));
        PerformLayout();
        Invalidate(true);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Close();
        else if (e.Control && e.KeyCode is >= Keys.D1 and <= Keys.D4) Show((MainPage)(e.KeyCode - Keys.D1));
        base.OnKeyDown(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _model.DataChanged -= OnDataChanged;
        _model.SettingsChanged -= OnSettingsChanged;

        // Niezapisane zmiany wracaja do poprzednich wartosci
        bool reverted = _model.Settings.ChangedCount > 0;
        _model.Settings.RevertPreview();
        if (reverted) _model.NotifySettingsChanged();

        var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        _model.Settings.MainWindowBounds = new[] { b.X, b.Y, b.Width, b.Height };
        _model.Settings.Save();
        base.OnFormClosed(e);
    }

    internal SettingsPage SettingsForTest => _settings;
    internal OverviewPage OverviewForTest => _overview;
}

// Lewa czesc okna: nazwa programu, przyciski (dodaje je MainForm) i sprzet
public sealed class SidePanel : Control
{
    private readonly AppModel _model;
    private readonly double? _ramGb = SystemInfo.GetTotalRamGb();
    private readonly Icon? _logo = AppIconLoader.Load();

    public SidePanel(AppModel model)
    {
        _model = model;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _logo?.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int S(float px) => Ui.Scale(this, px);
        var g = e.Graphics;
        g.Clear(BackColor);
        if (_logo != null) g.DrawIcon(_logo, new Rectangle(S(20), S(20), S(24), S(24)));
        Ui.Draw(g, AppInfo.AppName, Ui.Number(this, 19), new Rectangle(S(52), S(18), Width - S(60), S(28)), Ui.P.Fg);

        var up = DateTime.Now - _model.Started;
        var uptime = up.TotalDays >= 1 ? Localization.Tr($"{(int)up.TotalDays} d {up.Hours} godz.", $"{(int)up.TotalDays} d {up.Hours} h")
            : up.TotalHours >= 1 ? Localization.Tr($"{up.Hours} godz. {up.Minutes} min", $"{up.Hours} h {up.Minutes} min") : $"{up.Minutes} min";
        var lines = new[]
        {
            Short(_model.CpuName), Short(_model.GpuName), _ramGb is double ram ? $"{ram:0} GB RAM" : null,
            Localization.Tr($"działa {uptime}", $"up {uptime}"),
        }.Where(l => l != null).ToArray();
        var y = Height - S(16) - lines.Length * S(18);
        foreach (var text in lines)
        {
            Ui.Draw(g, text!, Ui.Text(this, 12), new Rectangle(S(20), y, Width - S(32), S(18)), Ui.P.Muted);
            y += S(18);
        }
    }

    // "Intel Core i5-6600K" -> "Core i5-6600K": producent nic tu nie wnosi, a zajmuje miejsce
    private static string? Short(string? name) => name?.Replace("Intel ", "").Replace("AMD ", "").Replace("NVIDIA ", "");
}

public sealed class AdminNotice : Control
{
    public AdminNotice()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        AccessibleName = Message;
    }

    private static string Message => Localization.Tr("Bez uprawnień administratora: temperatura CPU i wentylatory są niedostępne.",
        "Without administrator rights CPU temperature and fans are not available.");

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Ui.P.Raise);
        Ui.Draw(e.Graphics, Message, Ui.Text(this, 13), new Rectangle(Ui.Scale(this, 28), 0, Width - Ui.Scale(this, 56), Height), Ui.P.Mark);
    }
}

public sealed class InfoPage : Control
{
    private readonly AppModel _model;
    private readonly FlatButton _logs;

    public InfoPage(AppModel model)
    {
        _model = model;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        AccessibleName = "Info";
        _logs = new FlatButton(Localization.Tr("Otwórz folder z logami", "Open log folder"));
        _logs.Click += (_, _) => AppLog.OpenFolder();
        Controls.Add(_logs);
    }

    private int S(float px) => Ui.Scale(this, px);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var size = _logs.GetPreferredSize(Size.Empty);
        _logs.SetBounds(S(28), S(458), size.Width, size.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Ui.Draw(g, "Info", Ui.Number(this, 24), new Rectangle(S(28), S(16), Width, S(36)), Ui.P.Fg);

        if (BrandingImage.Load() is Image image)
        {
            int w = S(340), h = w * image.Height / image.Width;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(image, new Rectangle(S(28), S(72), w, h));
        }

        int y = S(282);
        Ui.Draw(g, $"{AppInfo.AppName} {AppInfo.Version}", Ui.Text(this, 15, bold: true), new Rectangle(S(28), y, Width, S(26)), Ui.P.Fg);
        y += S(30);
        var unknown = Localization.Tr("nie wykryto", "not detected");
        foreach (var (label, value) in new[]
        {
            (Localization.Tr("Autor", "Author"), AppInfo.Author),
            (Localization.Tr("Kompilacja", "Build"), AppInfo.BuildDate.ToString("yyyy-MM-dd HH:mm")),
            (Localization.Tr("Procesor", "Processor"), _model.CpuName ?? unknown),
            (Localization.Tr("Grafika", "Graphics"), _model.GpuName ?? unknown),
            (Localization.Tr("Pamięć", "Memory"), SystemInfo.GetTotalRamGb() is double gb ? $"{gb:0} GB" : unknown),
        })
        {
            Ui.Draw(g, label, Ui.Text(this, 13), new Rectangle(S(28), y, S(110), S(24)), Ui.P.Muted);
            Ui.Draw(g, value, Ui.Text(this, 13), new Rectangle(S(142), y, Width - S(170), S(24)), Ui.P.Fg);
            y += S(24);
        }
    }
}
