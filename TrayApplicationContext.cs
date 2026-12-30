using Microsoft.Win32;

namespace TTMon;

// Serce aplikacji: ikona w trayu, timer odczytow i otwieranie okien. Dane i
// ustawienia trzyma AppModel, okna tylko je pokazuja.
public sealed class TrayApplicationContext : ApplicationContext
{
    private readonly AppSettings _settings;
    private readonly AppModel _model;
    private readonly SensorReader _sensorReader;
    private readonly WanMonitor _wanMonitor = new();
    private readonly NotifyIcon _trayIcon;
    private readonly System.Windows.Forms.Timer _timer;

    // Kazde okno istnieje najwyzej raz - kolejne klikniecie je aktywuje
    private MainForm? _main;
    private WidgetForm? _widget;

    public TrayApplicationContext()
    {
        _settings = AppSettings.Load();
        Localization.CurrentLanguage = _settings.Language;
        GradientPalette.CurrentPreset = _settings.GradientPreset;
        Ui.SetTheme(_settings.DarkMode);

        _sensorReader = new SensorReader(_settings);
        if (!_settings.SetupCompleted)
        {
            using var wizard = new SetupWizardForm(_sensorReader, _settings);
            wizard.ShowDialog();
        }

        _model = new AppModel(_settings) { NetworkAdapters = _sensorReader.GetNetworkAdapterNames };
        (_model.CpuName, _model.GpuName) = _sensorReader.GetHardwareNames();
        _model.SettingsChanged += OnSettingsChanged;
        _model.LoadHistory();

        // Samo-naprawa autostartu: biezaca sciezka .exe i ustawienia zadania
        AutostartManager.RepairInBackground();

        if (_settings.ShowSplash && BrandingImage.Load() is Image splash)
            new SplashForm(splash).Show();

        _trayIcon = new NotifyIcon
        {
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip(),
            Icon = TrayIconRenderer.Render("...", Color.Gray, _settings.IconSize, _settings.TrayFont, _settings.IconOutline, _settings.IconBackgroundPlate, _settings.IconColorMode),
            Text = AppInfo.AppName,
        };
        _trayIcon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ToggleWidget(); };
        BuildMenu();

        _timer = new System.Windows.Forms.Timer { Interval = _settings.RefreshIntervalMs };
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionEnding += OnSessionEnding;

        if (SessionGuard.PreviousSessionCrashed)
        {
            _trayIcon.BalloonTipClicked += (_, _) => AppLog.OpenFolder();
            _trayIcon.ShowBalloonTip(10000, AppInfo.AppName, Localization.Tr("Poprzednim razem TTMon zakończył się niespodziewanie. Kliknij, aby otworzyć folder z logami.", "TTMon ended unexpectedly last time. Click to open the log folder."), ToolTipIcon.Warning);
        }

        // Pierwszy odczyt od razu, bez czekania na pierwszy tick timera
        _ = RefreshAsync();
    }

    // ---- Menu i okna -------------------------------------------------------

    private void BuildMenu()
    {
        var menu = _trayIcon.ContextMenuStrip!;
        menu.Items.Clear();
        ToolStripMenuItem Item(string text, Action action) => new(text, null, (_, _) => action());
        menu.Items.Add(Item(Localization.Tr("Mini okienko", "Mini window"), ToggleWidget));
        var open = Item(Localization.Tr("Otwórz TTMon", "Open TTMon"), () => OpenMain(MainPage.Overview));
        open.Font = new Font(menu.Font, FontStyle.Bold);
        menu.Items.Add(open);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item(Localization.Tr("Czujniki", "Sensors"), () => OpenMain(MainPage.Sensors)));
        menu.Items.Add(Item(Localization.Tr("Ustawienia", "Settings"), () => OpenMain(MainPage.Settings)));
        menu.Items.Add(Item("Info", () => OpenMain(MainPage.Info)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item(Localization.Tr("Zakończ", "Exit"), Exit));
        Ui.StyleMenu(menu);
    }

    private void OpenMain(MainPage page)
    {
        if (_main is { IsDisposed: false })
        {
            if (_main.WindowState == FormWindowState.Minimized) _main.WindowState = FormWindowState.Normal;
            _main.Show(page);
            _main.Activate();
            return;
        }

        var form = new MainForm(_model, page);
        form.FormClosed += (_, _) => { if (_main == form) _main = null; };
        form.SettingsSaved += OnSettingsSaved;
        _main = form;
        form.Show();
        form.Activate();
    }

    private void ToggleWidget()
    {
        if (_widget is { IsDisposed: false })
        {
            _widget.Close();
            return;
        }
        var form = new WidgetForm(_model);
        form.FormClosed += (_, _) => { if (_widget == form) _widget = null; };
        form.MainRequested += () => OpenMain(MainPage.Overview);
        _widget = form;
        form.Show();
        form.Activate();
    }

    // Zmiana "na zywo" na stronie Ustawienia albo jej cofniecie
    private void OnSettingsChanged()
    {
        GradientPalette.CurrentPreset = _settings.GradientPreset;
        if (_settings.DarkMode != Ui.IsDark)
        {
            Ui.SetTheme(_settings.DarkMode);
            Ui.StyleMenu(_trayIcon.ContextMenuStrip!);
        }
        UpdateTrayIcon();
    }

    private void OnSettingsSaved()
    {
        if (_settings.Language == Localization.CurrentLanguage) return;

        // Teksty sa wpisane w kontrolki przy budowie, wiec nowy jezyk = nowe okna
        Localization.CurrentLanguage = _settings.Language;
        BuildMenu();
        UpdateTrayIcon();
        _main?.BeginInvoke(() =>
        {
            var page = _main.Page;
            _main.Close();
            OpenMain(page);
            if (_widget != null) { ToggleWidget(); ToggleWidget(); }
        });
    }

    // ---- Odczyty -------------------------------------------------------------

    // Zabezpieczenie przed nakladaniem sie odswiezen: odczyt sprzetu + ping WAN
    // moga razem trwac dluzej niz RefreshIntervalMs.
    private bool _refreshInProgress;
    private bool _exiting;
    private bool _keysMigrated;
    private DateTime _refreshStarted;

    // Do tej chwili nie dotykamy sprzetu: tuz po wybudzeniu sterowniki dopiero
    // wstaja i odczyt w tym momencie to proszenie sie o blad w sterowniku.
    // Zdarzenie zasilania przychodzi na innym watku, stad Interlocked.
    private long _pausedUntilTicks;

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
        {
            AppLog.Info("usypianie - wstrzymuje odczyty");
            // Z terminem, nie "na zawsze": zdarzenie wybudzenia czasem nie przychodzi
            Interlocked.Exchange(ref _pausedUntilTicks, DateTime.UtcNow.AddMinutes(2).Ticks);
        }
        else if (e.Mode == PowerModes.Resume)
        {
            AppLog.Info("wybudzenie - wznawiam odczyty za 10 s");
            Interlocked.Exchange(ref _pausedUntilTicks, DateTime.UtcNow.AddSeconds(10).Ticks);
        }
    }

    // Wylogowanie/zamkniecie systemu: dopisz ostatnia, niepelna minute wykresow
    private void OnSessionEnding(object sender, SessionEndingEventArgs e) => _model.Store.Close(_settings.SaveHistory);

    private async Task RefreshAsync()
    {
        if (_exiting || DateTime.UtcNow.Ticks < Interlocked.Read(ref _pausedUntilTicks)) return;
        if (_refreshInProgress)
        {
            if (DateTime.UtcNow - _refreshStarted > TimeSpan.FromSeconds(30))
                AppLog.Error("odswiezanie", new TimeoutException("odczyt sprzetu trwa ponad 30 s - sterownik wisi?"));
            return;
        }
        _refreshInProgress = true;
        _refreshStarted = DateTime.UtcNow;

        try
        {
            // Odczyt sprzetu jest wolny i blokujacy (setki ms), wiec idzie na
            // watku roboczym; na watek UI wraca gotowy wynik.
            var sensorsTask = Task.Run(() => _sensorReader.ReadAll());
            var wanTask = _model.MeasuresWan ? _wanMonitor.MeasureLatencyMsAsync(_settings.WanPingHost) : null;

            var (snapshot, sensors) = await sensorsTask;
            int? wan = wanTask != null ? await wanTask : null;
            if (_exiting) return;

            if (!_keysMigrated)
            {
                _keysMigrated = true;
                _settings.MigrateUnitlessKeys(sensors);
            }

            _model.Push(snapshot, sensors, wan);

            if (_settings.EnableLogging)
                ReadingsLogger.Log(DateTime.Now, snapshot.CpuTempC, snapshot.GpuTempC, snapshot.VrmTempC, wan);

            UpdateTrayIcon();
        }
        catch (Exception ex)
        {
            // Pojedynczy nieudany odczyt nie moze wywalic calej appki - przy
            // najblizszym ticku probujemy od nowa.
            AppLog.Error("odswiezanie", ex);
        }
        finally
        {
            _refreshInProgress = false;
            SessionGuard.Heartbeat();
        }
    }

    // ---- Ikona -------------------------------------------------------------

    private void UpdateTrayIcon()
    {
        if (_exiting) return;
        var (text, color) = _model.Icon();
        var old = _trayIcon.Icon;
        _trayIcon.Icon = TrayIconRenderer.Render(text, color, _settings.IconSize, _settings.TrayFont, _settings.IconOutline, _settings.IconBackgroundPlate, _settings.IconColorMode);
        TrayIconRenderer.ReleaseIcon(old);
        _trayIcon.Text = BuildTooltip();
    }

    // Twardy limit NotifyIcon.Text w .NET 6+
    private const int MaxTooltipLength = 127;

    private string BuildTooltip()
    {
        // Kolejnosc celowa: gdy tekst sie nie miesci, znikaja cale wpisy od konca
        var s = _model.Snapshot;
        var parts = new List<string>();
        if (_settings.ShowCpu) parts.Add($"CPU: {(s.CpuTempC is float c ? $"{c:0}\u00b0C" : "n/a")}");
        if (_settings.ShowGpu) parts.Add($"GPU: {(s.GpuTempC is float g ? $"{g:0}\u00b0C" : "n/a")}");
        if (_settings.ShowVrm) parts.Add($"VRM: {(s.VrmTempC is float v ? $"{v:0}\u00b0C" : "n/a")}");
        if (_model.MeasuresWan) parts.Add($"WAN: {(_model.WanMs is int ms ? $"{ms} ms" : Localization.Tr("brak", "n/a"))}");
        if (_settings.ShowCpuFan) parts.Add($"FAN: {(s.CpuFanRpm is float f ? $"{f:0} RPM" : "n/a")}");
        if (_settings.ShowCpuLoad) parts.Add($"{Localization.Tr("Użycie CPU", "CPU usage")}: {(s.CpuLoadPercent is float l ? $"{l:0}%" : "n/a")}");
        if (_settings.ShowNetworkThroughput)
            parts.Add($"\u2193 {Speed(s.NetDownloadBps)}  \u2191 {Speed(s.NetUploadBps)}");

        while (parts.Count > 0 && string.Join("  |  ", parts).Length > MaxTooltipLength)
            parts.RemoveAt(parts.Count - 1);
        return parts.Count > 0 ? string.Join("  |  ", parts) : AppInfo.AppName;
    }

    private string Speed(float? bps) => bps is float v ? $"{_model.Format(v, "B/s")} {_model.DisplayUnit("B/s")}" : "n/a";

    private void Exit()
    {
        _exiting = true;
        _timer.Stop();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionEnding -= OnSessionEnding;
        _model.Store.Close(_settings.SaveHistory);

        // Najpierw okna (zapisuja pozycje i cofaja niezapisane ustawienia), dopiero
        // potem to, z czego korzystaja
        foreach (var form in Application.OpenForms.Cast<Form>().ToList())
            form.Close();

        _trayIcon.Visible = false;
        var icon = _trayIcon.Icon;
        _trayIcon.Icon = null;
        TrayIconRenderer.ReleaseIcon(icon);
        _trayIcon.Dispose();
        _sensorReader.Dispose();
        ExitThread();
    }
}
