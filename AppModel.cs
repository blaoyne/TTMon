namespace TTMon;

// Wspolny stan calej appki, z ktorego czytaja wszystkie okna: ustawienia,
// ostatni odczyt i historia. Zmienia go tylko TrayApplicationContext (nowe
// dane) i strona Ustawienia (ustawienia) - zawsze na watku UI. Okna nie maja
// wlasnych timerow, odswiezaja sie na zdarzenia.
public sealed class AppModel
{
    // Wpis WAN na liscie PinnedSensors i w historii - to nie czujnik sprzetowy,
    // ale w podgladzie zachowuje sie tak samo jak pozostale
    public const string WanKey = "WAN";

    public AppModel(AppSettings settings) => Settings = settings;

    public AppSettings Settings { get; }
    public HistoryBuffer History { get; } = new();   // pelne probki, 30 min
    public HistoryStore Store { get; } = new();      // minutowe, 7 dni, zapisywane na dysk
    public SensorSnapshot Snapshot { get; private set; } = new();
    public IReadOnlyList<SensorInfo> Sensors { get; private set; } = Array.Empty<SensorInfo>();
    public int? WanMs { get; private set; }
    public DateTime Started { get; } = DateTime.Now;

    public string? CpuName { get; set; }
    public string? GpuName { get; set; }
    public Func<List<string>> NetworkAdapters { get; set; } = () => new();

    public event Action? DataChanged;
    public event Action? SettingsChanged;

    public bool MeasuresWan => Settings.ShowWan || Settings.IconSource == IconSource.Wan;

    public void Push(SensorSnapshot snapshot, IReadOnlyList<SensorInfo> sensors, int? wanMs)
    {
        Snapshot = snapshot;
        Sensors = sensors;
        WanMs = wanMs;

        var values = new Dictionary<string, float>(sensors.Count + 1);
        foreach (var s in sensors)
            if (s.Value is float v) values.TryAdd(s.Key, v);
        if (wanMs is int ms) values[WanKey] = ms;
        var now = DateTime.UtcNow;
        History.Add(new HistorySample(now, values));
        Store.Add(now, values, Settings.PinnedSensors, Settings.SaveHistory);

        DataChanged?.Invoke();
    }

    // Na starcie: wykresy sprzed restartu, takze te krotkie
    public void LoadHistory()
    {
        if (!Settings.SaveHistory) return;
        Store.Load();
        foreach (var sample in Store.RecentAsSamples(HistoryBuffer.MaxRetention)) History.Add(sample);
    }

    public void NotifySettingsChanged() => SettingsChanged?.Invoke();

    // ---- Podglad (gwiazdki) ----------------------------------------------

    public bool IsPinned(string key) => Settings.PinnedSensors.Contains(key);

    public void TogglePin(string key)
    {
        if (!Settings.PinnedSensors.Remove(key)) Settings.PinnedSensors.Add(key);
        Settings.Save();
        NotifySettingsChanged();
    }

    public void MovePin(int from, int to, bool save)
    {
        var pins = Settings.PinnedSensors;
        if (from != to && from >= 0 && from < pins.Count && to >= 0 && to < pins.Count)
        {
            var key = pins[from];
            pins.RemoveAt(from);
            pins.Insert(to, key);
            NotifySettingsChanged();
        }
        if (save) Settings.Save();
    }

    public void ToggleHidden(string key)
    {
        if (!Settings.HiddenSensors.Remove(key)) Settings.HiddenSensors.Add(key);
        Settings.Save();
        NotifySettingsChanged();
    }

    // ---- Nazwy, jednostki, kolory ----------------------------------------

    // Klucz ma postac "Nazwa (Jednostka)"; WAN jest wyjatkiem
    public static (string Name, string Unit) Split(string key)
    {
        if (key == WanKey) return (WanKey, "ms");
        var start = key.LastIndexOf(" (", StringComparison.Ordinal);
        return start > 0 && key.EndsWith(')') ? (key[..start], key[(start + 2)..^1]) : (key, "");
    }

    public string DisplayUnit(string unit) =>
        unit != "B/s" ? unit : Settings.NetworkSpeedUnit == NetworkSpeedUnit.MBps ? "MB/s" : "Mb/s";

    // Liczba bez jednostki, z dokladnoscia dobrana do wielkosci
    public string Format(float value, string unit)
    {
        if (unit == "B/s")
            value = Settings.NetworkSpeedUnit == NetworkSpeedUnit.MBps ? value / 1048576f : value * 8 / 1048576f;

        return unit switch
        {
            "V" => value.ToString("0.00"),
            "\u00b0C" or "%" or "RPM" or "ms" or "MHz" => value.ToString("0"),
            _ => value.ToString(Math.Abs(value) >= 100 ? "0" : "0.0"),
        };
    }

    // Zakres "chlodno - goraco" dla danego czujnika. Temperatury i WAN wedlug
    // progow z Ustawien, procenty 0-100, reszta wedlug tego, co widac w danych.
    public (float Low, float High) ColorRange(string key, float observedMin, float observedMax)
    {
        var (name, unit) = Split(key);
        if (key == WanKey) return (Settings.WanGradientMinMs, Settings.WanGradientMaxMs);
        // "Distance to TjMax": tu im mniej, tym gorecej - progi temperatury nie pasuja
        if (unit == "\u00b0C" && !name.Contains("Distance", StringComparison.OrdinalIgnoreCase))
            return (Settings.TempGradientMinC, Settings.TempGradientMaxC);
        if (unit == "%") return (0f, 100f);
        return observedMax > observedMin ? (observedMin, observedMax) : (observedMin, observedMin + 1f);
    }

    public Color ColorOf(string key, float value, float observedMin, float observedMax)
    {
        var (low, high) = ColorRange(key, observedMin, observedMax);
        return GradientPalette.Sample(GradientPalette.Normalize(value, low, high));
    }

    // Tekst i kolor ikony w trayu (oraz jej podgladu w Ustawieniach)
    public (string Text, Color Color) Icon()
    {
        var s = Settings;
        float? value = s.IconSource switch
        {
            IconSource.Gpu => Snapshot.GpuTempC,
            IconSource.Vrm => Snapshot.VrmTempC,
            IconSource.Wan => WanMs,
            _ => Snapshot.CpuTempC,
        };
        if (value is not float v) return ("--", Color.Gray);

        var (low, high) = s.IconSource == IconSource.Wan
            ? (s.WanGradientMinMs, (float)s.WanGradientMaxMs)
            : (s.TempGradientMinC, s.TempGradientMaxC);
        return (MathF.Round(v).ToString("0"), GradientPalette.Sample(GradientPalette.Normalize(v, low, high)));
    }
}
