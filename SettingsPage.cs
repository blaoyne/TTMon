namespace TTMon;

// Ustawienia. Kazda zmiana dziala od razu (ikona, wykresy, motyw), Zapisz
// utrwala ja na dysku, "Cofnij zmiany" albo zamkniecie okna wraca do zapisanych
// (AppSettings.BeginPreview/RevertPreview). Zmienione opcje maja kropke.
public sealed class SettingsPage : Control
{
    private readonly AppModel _model;
    private readonly Panel _scroll;
    private readonly SettingsBody _body;
    private readonly FlatButton _save, _undo;

    // Autostart to zadanie w Harmonogramie, nie pole w AppSettings: stan
    // sprawdzamy w tle (schtasks potrafi trwac sekunde), zmieniamy przy Zapisz
    private readonly ToggleSwitch _autostart;
    private bool? _autostartSaved;

    public event Action? Saved;

    private AppSettings Set => _model.Settings;

    public SettingsPage(AppModel model)
    {
        _model = model;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        AccessibleName = Localization.Tr("Ustawienia", "Settings");

        _save = new FlatButton(Localization.Tr("Zapisz", "Save")) { Primary = true };
        _save.Click += (_, _) => Save();
        _undo = new FlatButton(Localization.Tr("Cofnij zmiany", "Undo changes"));
        _undo.Click += (_, _) => Undo();
        _autostart = new ToggleSwitch(Localization.Tr("Uruchamiaj z Windows", "Start with Windows")) { Enabled = false };
        _autostart.Toggled += _ => UpdateState();

        _body = new SettingsBody(model);
        _scroll = new Panel { AutoScroll = true };
        _scroll.Controls.Add(_body);
        Controls.AddRange(new Control[] { _scroll, _undo, _save });
        BuildBody();
        UpdateState();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_autostartSaved == null) _ = LoadAutostartAsync();
    }

    private async Task LoadAutostartAsync()
    {
        var enabled = await Task.Run(AutostartManager.IsEnabled);
        if (IsDisposed) return;
        _autostartSaved = enabled;
        _autostart.Checked = enabled;
        _autostart.Enabled = true;
        UpdateState();
    }

    // ---- Zawartosc ---------------------------------------------------------

    private void BuildBody()
    {
        string Tr(string pl, string en) => Localization.Tr(pl, en);
        var auto = Tr("Automatycznie", "Automatic");

        // ---- lewa kolumna
        _body.Header(0, Tr("Ikona w trayu", "Tray icon"));
        _body.Full(0, new IconPreview(_model));
        _body.Row(0, Tr("Pokazuje", "Shows"), Choice(new[] { "CPU", "GPU", "VRM", "WAN" }, () => (int)Set.IconSource!, i => Set.IconSource = (IconSource)i), nameof(AppSettings.IconSource));
        _body.Row(0, Tr("Styl", "Style"), Choice(new[] { Tr("Kolorowa cyfra", "Colored digits"), Tr("Kolorowe tło", "Colored background") }, () => (int)Set.IconColorMode, i => Set.IconColorMode = (IconColorMode)i), nameof(AppSettings.IconColorMode));
        _body.Row(0, Tr("Czcionka", "Font"), Drop(new[] { "Segoe UI", "Bahnschrift", "Dosis", "JetBrains Mono", "Fira Code Mono", "Envy Code R Mono", "Terminess Mono", "MesloLGL Mono", "Hurmit Mono" }, () => (int)Set.TrayFont, i => Set.TrayFont = (TrayFontChoice)i), nameof(AppSettings.TrayFont));
        _body.Row(0, Tr("Rozmiar", "Size"), Choice(new[] { Tr("Mały", "Small"), Tr("Średni", "Medium"), Tr("Duży", "Large") }, () => (int)Set.IconSize, i => Set.IconSize = (IconSizeLevel)i), nameof(AppSettings.IconSize));
        _outline = Switch(() => Set.IconOutline, v => Set.IconOutline = v);
        _plate = Switch(() => Set.IconBackgroundPlate, v => Set.IconBackgroundPlate = v);
        _body.Row(0, Tr("Kontur wokół cyfr", "Outline around digits"), _outline, nameof(AppSettings.IconOutline));
        _body.Row(0, Tr("Jasne tło pod cyframi", "Light plate under digits"), _plate, nameof(AppSettings.IconBackgroundPlate));

        var tooltip = new Segmented(Tr("W dymku nad ikoną", "In the icon tooltip"), new[] { "CPU", "GPU", "VRM", Tr("Wentylator", "Fan"), Tr("Obciążenie", "Load"), Tr("Sieć", "Network") }, multi: true);
        var flags = new (Func<bool> Get, Action<bool> Put)[]
        {
            (() => Set.ShowCpu, v => Set.ShowCpu = v), (() => Set.ShowGpu, v => Set.ShowGpu = v), (() => Set.ShowVrm, v => Set.ShowVrm = v),
            (() => Set.ShowCpuFan, v => Set.ShowCpuFan = v), (() => Set.ShowCpuLoad, v => Set.ShowCpuLoad = v),
            (() => Set.ShowNetworkThroughput, v => Set.ShowNetworkThroughput = v),
        };
        _loaders.Add(() => { for (int i = 0; i < flags.Length; i++) tooltip.SetOn(i, flags[i].Get()); });
        tooltip.Picked += i => { flags[i].Put(tooltip.IsOn(i)); Changed(); };
        _body.Caption(0, Tr("W dymku nad ikoną", "In the icon tooltip"), nameof(AppSettings.ShowCpu), nameof(AppSettings.ShowGpu), nameof(AppSettings.ShowVrm),
            nameof(AppSettings.ShowCpuFan), nameof(AppSettings.ShowCpuLoad), nameof(AppSettings.ShowNetworkThroughput));
        _body.Full(0, tooltip, stretch: false);

        _body.Header(0, Tr("Kiedy robi się gorąco", "When things get hot"));
        var temp = new RangeSlider(Tr("Temperatura", "Temperature"), 0, 120, "\u00b0C");
        temp.RangeChanged += (low, high) => { Set.TempGradientMinC = low; Set.TempGradientMaxC = high; Changed(); };
        _loaders.Add(() => temp.SetRange(Set.TempGradientMinC, Set.TempGradientMaxC));
        _body.Full(0, temp);
        var wan = new RangeSlider(Tr("Opóźnienie WAN", "WAN latency"), 0, Math.Max(300, Set.WanGradientMaxMs), "ms");
        wan.RangeChanged += (low, high) => { Set.WanGradientMinMs = low; Set.WanGradientMaxMs = high; Changed(); };
        _loaders.Add(() => wan.SetRange(Set.WanGradientMinMs, Set.WanGradientMaxMs));
        _body.Full(0, wan);

        // ---- prawa kolumna
        _body.Header(1, Tr("Wygląd", "Appearance"));
        _body.Row(1, Tr("Motyw", "Theme"), Choice(new[] { Tr("Ciemny", "Dark"), Tr("Jasny", "Light") }, () => Set.DarkMode ? 0 : 1, i => Set.DarkMode = i == 0), nameof(AppSettings.DarkMode));
        _body.Row(1, Tr("Kolory", "Colors"), Choice(new[] { Tr("Klasyczne", "Classic"), "Ocean", Tr("Ogień", "Fire"), Tr("Szare", "Gray") }, () => (int)Set.GradientPreset, i => Set.GradientPreset = (GradientPreset)i), nameof(AppSettings.GradientPreset));
        _body.Row(1, Tr("Język (po zapisaniu)", "Language (after saving)"), Choice(new[] { "Polski", "English" }, () => (int)Set.Language, i => Set.Language = (AppLanguage)i), nameof(AppSettings.Language));

        _body.Header(1, Tr("Mini okienko", "Mini window"));
        _body.Row(1, Tr("Zawsze na wierzchu", "Always on top"), Switch(() => Set.DetailsAlwaysOnTop, v => Set.DetailsAlwaysOnTop = v), nameof(AppSettings.DetailsAlwaysOnTop));
        _body.Row(1, Tr("Przyklej do", "Stick to"), Choice(new[] { Tr("Brak", "None"), Tr("Lewa", "Left"), Tr("Prawa", "Right"), Tr("Góra", "Top"), Tr("Dół", "Bottom") }, () => (int)Set.DetailsWindowEdgeStick, i => Set.DetailsWindowEdgeStick = (WindowEdgeStick)i), nameof(AppSettings.DetailsWindowEdgeStick));
        int[] opacity = { 100, 90, 80, 65, 50 };
        _body.Row(1, Tr("Krycie", "Opacity"), Choice(opacity.Select(o => $"{o}%").ToArray(), () => Nearest(opacity, Set.DetailsOpacityPercent), i => Set.DetailsOpacityPercent = opacity[i]), nameof(AppSettings.DetailsOpacityPercent));

        _body.Header(1, Tr("Pomiary", "Measurements"));
        _body.Row(1, Tr("Mierz opóźnienie WAN", "Measure WAN latency"), Switch(() => Set.ShowWan, v => Set.ShowWan = v), nameof(AppSettings.ShowWan));
        var host = new TextField(Tr("Serwer do pomiaru WAN", "WAN server"), "1.1.1.1");
        var typing = new System.Windows.Forms.Timer { Interval = 700 }; // nie pingujemy kazdej wpisanej litery
        typing.Tick += (_, _) => CommitHost();
        host.Box.TextChanged += (_, _) => { if (!_loading) { typing.Stop(); typing.Start(); } };
        host.Box.Leave += (_, _) => CommitHost();
        host.Disposed += (_, _) => typing.Dispose();
        void CommitHost()
        {
            typing.Stop();
            var text = host.Box.Text.Trim();
            if (text.Length == 0) text = "1.1.1.1";
            if (text == Set.WanPingHost) return;
            Set.WanPingHost = text;
            Changed();
        }
        _loaders.Add(() => host.Box.Text = Set.WanPingHost);
        _commitPending = CommitHost;
        _body.Row(1, Tr("Serwer", "Server"), host, nameof(AppSettings.WanPingHost));

        var adapters = _model.NetworkAdapters();
        if (Set.NetworkAdapterName is string saved && !adapters.Contains(saved)) adapters.Insert(0, saved); // chwilowo odlaczona
        _body.Row(1, Tr("Karta sieciowa", "Network adapter"), Drop(adapters.Prepend(auto).ToArray(), () => Set.NetworkAdapterName == null ? 0 : adapters.IndexOf(Set.NetworkAdapterName) + 1, i => Set.NetworkAdapterName = i == 0 ? null : adapters[i - 1]), nameof(AppSettings.NetworkAdapterName));
        _body.Row(1, Tr("Prędkość sieci", "Network speed"), Choice(new[] { "MB/s", "Mb/s" }, () => (int)Set.NetworkSpeedUnit, i => Set.NetworkSpeedUnit = (NetworkSpeedUnit)i), nameof(AppSettings.NetworkSpeedUnit));
        _body.Row(1, Tr("Procesor", "Processor"), Drop(new[] { auto, "Intel", "AMD" }, () => (int)Set.PreferredCpuVendor, i => Set.PreferredCpuVendor = (CpuVendorPreference)i), nameof(AppSettings.PreferredCpuVendor));
        var gpus = new[] { GpuVendorPreference.Auto, GpuVendorPreference.Intel, GpuVendorPreference.Amd, GpuVendorPreference.Nvidia };
        _body.Row(1, Tr("Karta graficzna", "Graphics card"), Drop(new[] { auto, "Intel", "AMD", "NVIDIA" }, () => Array.IndexOf(gpus, Set.PreferredGpuVendor), i => Set.PreferredGpuVendor = gpus[i]), nameof(AppSettings.PreferredGpuVendor));

        _body.Header(0, "Program");
        _body.Row(0, Tr("Uruchamiaj z Windows", "Start with Windows"), _autostart, () => AutostartChanged);
        _body.Row(0, Tr("Ekran powitalny", "Splash screen"), Switch(() => Set.ShowSplash, v => Set.ShowSplash = v), nameof(AppSettings.ShowSplash));
        _body.Row(0, Tr("Pamiętaj wykresy po restarcie", "Keep charts after a restart"), Switch(() => Set.SaveHistory, v => Set.SaveHistory = v), nameof(AppSettings.SaveHistory));
        _body.Row(0, Tr("Zapisuj odczyty do pliku CSV", "Log readings to a CSV file"), Switch(() => Set.EnableLogging, v => Set.EnableLogging = v), nameof(AppSettings.EnableLogging));

        LoadValues();
    }

    // Dzialaja tylko przy stylu "Kolorowa cyfra"
    private ToggleSwitch? _outline, _plate;

    private readonly List<Action> _loaders = new();
    private bool _loading;
    private Action _commitPending = () => { };

    private void LoadValues()
    {
        _loading = true;
        foreach (var load in _loaders) load();
        _loading = false;
    }

    private Segmented Choice(string[] items, Func<int> get, Action<int> put)
    {
        var c = new Segmented("", items);
        c.Picked += i => { put(i); Changed(); };
        _loaders.Add(() => c.SetSelected(get()));
        return c;
    }

    private DropButton Drop(string[] items, Func<int> get, Action<int> put)
    {
        var c = new DropButton("", items);
        c.Picked += i => { put(i); Changed(); };
        _loaders.Add(() => c.SelectedIndex = get());
        return c;
    }

    private ToggleSwitch Switch(Func<bool> get, Action<bool> put)
    {
        var c = new ToggleSwitch("");
        c.Toggled += v => { put(v); Changed(); };
        _loaders.Add(() => c.Checked = get());
        return c;
    }

    private static int Nearest(int[] values, int wanted) =>
        Array.IndexOf(values, values.MinBy(v => Math.Abs(v - wanted)));

    // ---- Zapis i cofanie -----------------------------------------------------

    private bool AutostartChanged => _autostartSaved is bool saved && _autostart.Checked != saved;
    public int ChangeCount => Set.ChangedCount + (AutostartChanged ? 1 : 0);

    private void Changed()
    {
        _model.NotifySettingsChanged();
        UpdateState();
    }

    public event Action? StateChanged;

    private void UpdateState()
    {
        _save.Enabled = _undo.Enabled = ChangeCount > 0;
        _outline!.Enabled = _plate!.Enabled = Set.IconColorMode == IconColorMode.ColoredText;
        _body.Invalidate(true);
        Invalidate();
        StateChanged?.Invoke();
    }

    private void Save()
    {
        _commitPending();
        if (AutostartChanged)
        {
            Cursor = Cursors.WaitCursor;
            var ok = AutostartManager.SetEnabled(_autostart.Checked);
            Cursor = Cursors.Default;
            if (ok) _autostartSaved = _autostart.Checked;
            else MessageBox.Show(this, Localization.Tr("Nie udało się zmienić autostartu. Szczegóły są w logu (Info).", "Could not change autostart. See the log (Info)."), AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        Set.CommitPreview();
        var saved = Set.Save();
        Set.BeginPreview();
        if (!saved)
            MessageBox.Show(this, Localization.Tr("Nie udało się zapisać ustawień. Szczegóły są w logu (Info).", "Could not save the settings. See the log (Info)."), AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        UpdateState();
        Saved?.Invoke();
    }

    private void Undo()
    {
        Set.RevertPreview();
        Set.BeginPreview();
        if (_autostartSaved is bool saved) _autostart.Checked = saved;
        LoadValues();
        Changed();
    }

    // ---- Uklad i wyglad --------------------------------------------------------

    private int S(float px) => Ui.Scale(this, px);
    private int FooterHeight => S(62);

    public void ApplyTheme()
    {
        _scroll.BackColor = _body.BackColor = Ui.P.Bg;
        foreach (var field in _body.Controls.OfType<TextField>()) field.ApplyTheme();
        Ui.StyleScrollbars(_scroll);
    }

    public void RefreshView() => _body.Invalidate(true);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_scroll == null) return;
        _scroll.SetBounds(0, S(64), Width, Math.Max(S(50), Height - S(64) - FooterHeight));
        _body.Arrange(_scroll.ClientSize.Width);
        // Gdy pojawil sie pionowy suwak, miejsca jest mniej niz przed chwila
        if (_body.Width != _scroll.ClientSize.Width) _body.Arrange(_scroll.ClientSize.Width);

        var save = _save.GetPreferredSize(Size.Empty);
        var undo = _undo.GetPreferredSize(Size.Empty);
        int y = Height - FooterHeight + (FooterHeight - save.Height) / 2;
        _save.SetBounds(Width - S(28) - save.Width, y, save.Width, save.Height);
        _undo.SetBounds(_save.Left - S(10) - undo.Width, y, undo.Width, undo.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Ui.Draw(g, Localization.Tr("Ustawienia", "Settings"), Ui.Number(this, 24), new Rectangle(S(28), S(16), Width, S(36)), Ui.P.Fg);
        int y = Height - FooterHeight;
        using var pen = new Pen(Ui.P.Line);
        g.DrawLine(pen, 0, y, Width, y);
        var n = ChangeCount;
        Ui.Draw(g, n == 0 ? Localization.Tr("Zmiany widać od razu, zapis je utrwala.", "Changes show right away, saving keeps them.")
            : Localization.Tr($"Niezapisane zmiany: {n}", $"Unsaved changes: {n}"),
            Ui.Text(this, 13), new Rectangle(S(28), y, _undo.Left - S(40), FooterHeight), n == 0 ? Ui.P.Muted : Ui.P.Mark);
    }

    internal SettingsBody Body => _body;
}

// Przewijana zawartosc: dwie kolumny (jedna, gdy okno waskie) z naglowkami i
// wierszami "etykieta - kontrolka". Etykiety i kropki zmian rysuje sama.
public sealed class SettingsBody : Control
{
    private sealed class Item
    {
        public int Column;
        public string? Header, Label;
        public Control? Input;
        public bool Stretch;
        public Func<bool>? Changed;
        public Rectangle Bounds;
    }

    private readonly AppModel _model;
    private readonly List<Item> _items = new();

    public SettingsBody(AppModel model)
    {
        _model = model;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    private Func<bool> AnyChanged(string[] properties) => () => properties.Any(_model.Settings.IsChanged);

    public void Header(int column, string text) => _items.Add(new Item { Column = column, Header = text });
    public void Caption(int column, string text, params string[] properties) => _items.Add(new Item { Column = column, Label = text, Changed = AnyChanged(properties) });
    public void Row(int column, string label, Control input, params string[] properties) => Row(column, label, input, AnyChanged(properties));

    public void Row(int column, string label, Control input, Func<bool> changed)
    {
        if (string.IsNullOrEmpty(input.AccessibleName)) input.AccessibleName = label;
        _items.Add(new Item { Column = column, Label = label, Input = input, Changed = changed });
        Controls.Add(input);
    }

    public void Full(int column, Control input, bool stretch = true)
    {
        _items.Add(new Item { Column = column, Input = input, Stretch = stretch });
        Controls.Add(input);
    }

    private int S(float px) => Ui.Scale(this, px);

    public void Arrange(int width)
    {
        int margin = S(28), gap = S(48);
        bool two = width >= S(820);
        int columnW = two ? (width - margin * 2 - gap) / 2 : Math.Min(width - margin * 2, S(460));
        var y = new int[2];

        foreach (var item in _items.OrderBy(i => i.Column))
        {
            int c = two ? item.Column : 0, x = margin + c * (columnW + gap);
            if (item.Header != null)
            {
                if (y[c] > 0) y[c] += S(16);
                item.Bounds = new Rectangle(x, y[c], columnW, S(28));
                y[c] += S(34);
                continue;
            }

            var size = item.Input?.GetPreferredSize(Size.Empty) ?? Size.Empty;
            int rowH = item.Label != null && item.Input == null ? S(26) : Math.Max(size.Height, item.Label != null ? S(34) : 0);
            item.Bounds = new Rectangle(x, y[c], columnW, rowH);
            if (item.Input != null)
            {
                int w = item.Label == null ? (item.Stretch ? columnW : Math.Min(size.Width, columnW)) : Math.Min(size.Width, columnW);
                item.Input.SetBounds(item.Label == null ? x : x + columnW - w, y[c] + (rowH - size.Height) / 2, w, size.Height);
            }
            y[c] += rowH + S(7);
        }
        Size = new Size(width, Math.Max(y[0], y[1]) + S(16));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        foreach (var item in _items)
        {
            if (item.Header != null)
                Ui.Draw(g, item.Header, Ui.Text(this, 15, bold: true), item.Bounds, Ui.P.Fg);
            else if (item.Label != null)
            {
                var font = Ui.Text(this, 13);
                Ui.Draw(g, item.Label, font, item.Bounds, Ui.P.Fg);
                if (item.Changed?.Invoke() == true)
                    Ui.FillCircle(g, item.Bounds.X + Ui.Width(item.Label, font) + S(10), item.Bounds.Y + item.Bounds.Height / 2f, S(4), Ui.P.Mark);
            }
        }
    }
}

// Ikona dokladnie taka jak w trayu, na ciemnym i jasnym pasku zadan
public sealed class IconPreview : Control
{
    private readonly AppModel _model;

    public IconPreview(AppModel model)
    {
        _model = model;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        AccessibleName = Localization.Tr("Podgląd ikony", "Icon preview");
    }

    public override Size GetPreferredSize(Size proposed) => new(Ui.Scale(this, 300), Ui.Scale(this, 72));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var s = _model.Settings;
        var (text, color) = _model.Icon();
        if (text == "--") (text, color) = ("52", GradientPalette.Sample(GradientPalette.Normalize(52, s.TempGradientMinC, s.TempGradientMaxC)));

        g.Clear(BackColor);
        using var clip = Ui.Rounded(new RectangleF(0, 0, Width, Height), Ui.Scale(this, 8));
        g.SetClip(clip);
        using (var dark = new SolidBrush(ColorTranslator.FromHtml("#0E1113"))) g.FillRectangle(dark, 0, 0, Width / 2, Height);
        using (var light = new SolidBrush(ColorTranslator.FromHtml("#DDE3E8"))) g.FillRectangle(light, Width / 2, 0, Width - Width / 2, Height);

        // Po lewej na kazdym polu rozmiar rzeczywisty, po prawej powiekszenie
        int real = Ui.Scale(this, 16), big = Ui.Scale(this, 40);
        using var bitmap = TrayIconRenderer.RenderBitmap(text, color, s.IconSize, s.TrayFont, s.IconOutline, s.IconBackgroundPlate, s.IconColorMode);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        for (int half = 0; half < 2; half++)
        {
            int cx = Width / 4 + half * (Width / 2), gap = Ui.Scale(this, 20), x = cx - (real + gap + big) / 2;
            g.DrawImage(bitmap, new Rectangle(x, (Height - real) / 2, real, real));
            g.DrawImage(bitmap, new Rectangle(x + real + gap, (Height - big) / 2, big, big));
        }
    }
}
