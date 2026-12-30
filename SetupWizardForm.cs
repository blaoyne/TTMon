namespace TTMon;

// Pierwsze uruchomienie: co pokazywac. Wybor trafia do podgladu (gwiazdki) i do
// dymku nad ikona; wszystko da sie pozniej zmienic w oknie glownym.
public sealed class SetupWizardForm : Form
{
    private readonly SensorReader _reader;
    private readonly AppSettings _settings;
    private readonly List<(string Label, ToggleSwitch Switch)> _rows = new();
    private readonly ToggleSwitch _cpu, _gpu, _wan, _load, _fan, _vrm, _network;
    private readonly FlatButton _finish;
    private bool _finished;

    public SetupWizardForm(SensorReader reader, AppSettings settings)
    {
        _reader = reader;
        _settings = settings;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

        Text = AppInfo.AppName;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Ui.P.Bg;
        Icon = AppIconLoader.Load() ?? Icon;

        _cpu = Add(Localization.Tr("Temperatura procesora", "CPU temperature"), true);
        _gpu = Add(Localization.Tr("Temperatura karty graficznej", "GPU temperature"), true);
        _load = Add(Localization.Tr("Obciążenie procesora", "CPU load"), true);
        _fan = Add(Localization.Tr("Obroty wentylatora CPU", "CPU fan speed"), false);
        _vrm = Add(Localization.Tr("Temperatura VRM", "VRM temperature"), false);
        _network = Add(Localization.Tr("Prędkość sieci", "Network speed"), false);
        _wan = Add(Localization.Tr("Opóźnienie WAN", "WAN latency"), true);

        _finish = new FlatButton(Localization.Tr("Gotowe", "Done")) { Primary = true };
        _finish.Click += (_, _) => Close();
        Controls.Add(_finish);

        ClientSize = new Size(S(420), S(118) + _rows.Count * S(40) + S(70));
        HandleCreated += (_, _) => Ui.StyleWindow(this, Ui.P.Bg);
        // Zamkniecie krzyzykiem dziala tak samo jak "Gotowe"
        FormClosing += (_, _) => Finish();
    }

    private int S(float px) => Ui.Scale(this, px);

    private ToggleSwitch Add(string label, bool on)
    {
        var s = new ToggleSwitch(label) { Checked = on };
        _rows.Add((label, s));
        Controls.Add(s);
        return s;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_finish == null) return;
        int y = S(118);
        foreach (var (_, s) in _rows)
        {
            var size = s.GetPreferredSize(Size.Empty);
            s.SetBounds(ClientSize.Width - S(28) - size.Width, y + (S(40) - size.Height) / 2, size.Width, size.Height);
            y += S(40);
        }
        var b = _finish.GetPreferredSize(Size.Empty);
        _finish.SetBounds(ClientSize.Width - S(28) - b.Width, ClientSize.Height - S(20) - b.Height, b.Width, b.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Ui.Draw(g, Localization.Tr("Co pokazywać?", "What should TTMon show?"), Ui.Number(this, 24), new Rectangle(S(28), S(20), ClientSize.Width - S(56), S(36)), Ui.P.Fg);
        TextRenderer.DrawText(g, Localization.Tr("Resztę czujników znajdziesz później w oknie TTMon, na stronie Czujniki.", "You will find the other sensors later in the TTMon window, on the Sensors page."),
            Ui.Text(this, 13), new Rectangle(S(28), S(62), ClientSize.Width - S(56), S(44)), Ui.P.Muted, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        int y = S(118);
        using var line = new Pen(Ui.P.Line);
        foreach (var (label, _) in _rows)
        {
            g.DrawLine(line, S(28), y, ClientSize.Width - S(28), y);
            Ui.Draw(g, label, Ui.Text(this, 14), new Rectangle(S(28), y, ClientSize.Width - S(110), S(40)), Ui.P.Fg);
            y += S(40);
        }
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;

        _settings.ShowCpu = _cpu.Checked;
        _settings.ShowGpu = _gpu.Checked;
        _settings.ShowWan = _wan.Checked;
        _settings.ShowVrm = _vrm.Checked;
        _settings.ShowCpuFan = _fan.Checked;
        _settings.ShowCpuLoad = _load.Checked;
        _settings.ShowNetworkThroughput = _network.Checked;
        _settings.IconSource = _cpu.Checked || !_gpu.Checked ? IconSource.Cpu : IconSource.Gpu;

        var available = _reader.GetAllSensors().Select(s => s.Key).ToHashSet();
        var (cpuKey, gpuKey) = _reader.GetCuratedTempKeys();
        void Pin(bool wanted, string? key)
        {
            if (wanted && key != null && available.Contains(key) && !_settings.PinnedSensors.Contains(key)) _settings.PinnedSensors.Add(key);
        }

        Pin(_cpu.Checked, cpuKey);
        Pin(_gpu.Checked, gpuKey);
        Pin(_load.Checked, SensorReader.Key("CPU Total", "%"));
        Pin(_fan.Checked, SensorReader.Key("CPU Fan", "RPM"));
        Pin(_vrm.Checked, SensorReader.Key("VRM MOS", "\u00b0C"));
        if (_reader.GetBusiestAdapter() is string nic)
        {
            Pin(_network.Checked, SensorReader.Key($"{nic}: Download Speed", "B/s"));
            Pin(_network.Checked, SensorReader.Key($"{nic}: Upload Speed", "B/s"));
        }
        if (_wan.Checked && !_settings.PinnedSensors.Contains(AppModel.WanKey)) _settings.PinnedSensors.Add(AppModel.WanKey);

        _settings.WanPinMigrated = true;
        _settings.SetupCompleted = true;
        _settings.Save();
    }

    internal void FinishForTest() => Finish();
}
