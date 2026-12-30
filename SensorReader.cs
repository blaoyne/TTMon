using LibreHardwareMonitor.Hardware;

namespace TTMon;

// Jeden czujnik z ostatniego odczytu. Group = urzadzenie (naglowek na liscie
// czujnikow), Label = nazwa bez powtorzonego przedrostka urzadzenia.
public sealed record SensorInfo(string Group, string Name, float? Value, string Unit)
{
    public string Key { get; } = SensorReader.Key(Name, Unit);
    public string Label => Name.StartsWith(Group + ": ", StringComparison.Ordinal) ? Name[(Group.Length + 2)..] : Name;
}

public sealed class SensorSnapshot
{
    public float? CpuTempC { get; init; }
    public float? GpuTempC { get; init; }
    public float? VrmTempC { get; init; }
    public float? CpuFanRpm { get; init; }
    public float? CpuLoadPercent { get; init; }
    public float? NetUploadBps { get; init; }
    public float? NetDownloadBps { get; init; }
}

// Cienka warstwa nad LibreHardwareMonitorLib. Otwiera dostep do sprzetu raz,
// przy kazdym odczycie tylko aktualizuje wartosci (Open() jest kosztowne,
// Update() jest tanie - stad rozdzielenie).
public sealed class SensorReader : IDisposable
{
    private readonly Computer _computer;
    private readonly AppSettings _settings;

    // Computer/IHardware z LibreHardwareMonitorLib NIE sa thread-safe, a odczyt
    // sprzetu (hardware.Update()) potrafi trwac dziesiatki-setki ms (rejestry
    // MSR CPU, sterowniki GPU, SuperIO). Dlatego: (1) caly dostep do _computer
    // jest pod jednym lockiem, (2) TrayApplicationContext robi odczyt na watku
    // roboczym (ReadAll), a (3) okna (podglad, sensory) czytaja tylko GOTOWY
    // cache z ostatniego odczytu (GetAllSensors) - zero dotykania sprzetu z
    // watku UI. Poprzednio kazdy wiersz okna podgladu wolal Update() calego
    // sprzetu co sekunde NA WATKU UI - stad przycinanie przy przesuwaniu okna.
    private readonly object _hardwareLock = new();
    private List<SensorInfo>? _cachedSensors;

    // Urzadzenia (CPU/GPU/plyta) nie zmieniaja sie w trakcie pracy - liste
    // bierzemy raz. Dzieki temu nazwy sa dostepne bez czekania na _hardwareLock.
    private readonly List<IHardware> _hardware = new();
    private readonly NicReader _nicReader = new();
    private volatile IReadOnlyList<NicReader.Nic> _nics = Array.Empty<NicReader.Nic>();
    private bool _disposed;

    public SensorReader(AppSettings settings)
    {
        _settings = settings;
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMotherboardEnabled = true,
            IsMemoryEnabled = false,
            IsStorageEnabled = false,
            IsNetworkEnabled = false, // swiadomie: patrz NicReader (wywalka calego procesu przy zmianie sieci)
        };

        SessionGuard.Mark("otwieranie sprzetu");
        try
        {
            _computer.Open();
        }
        catch (Exception ex)
        {
            // Bez sensorow appka wciaz pokazuje WAN i siec
            AppLog.Error("otwarcie LibreHardwareMonitor", ex);
        }
        _hardware.AddRange(_computer.Hardware); // takze to, co zdazylo sie otworzyc przed bledem

        foreach (var hardware in _hardware)
        {
            AppLog.Info($"sprzet: {hardware.HardwareType} - {hardware.Name}");
            DisableLibraryHistory(hardware);
        }

        try { _nics = _nicReader.Read(); }
        catch (Exception ex) { AppLog.Error("odczyt kart sieciowych", ex); }
    }

    // Biblioteka sama gromadzi historie KAZDEGO czujnika z ostatnich 24 h.
    // Mamy wlasna (HistoryBuffer), wiec to tylko pamiec rosnaca przez cala dobe.
    private static void DisableLibraryHistory(IHardware hardware)
    {
        foreach (var sensor in hardware.Sensors) sensor.ValuesTimeWindow = TimeSpan.Zero;
        foreach (var sub in hardware.SubHardware) DisableLibraryHistory(sub);
    }

    // Klucze sa te same przy kazdym odczycie, a historia trzyma ich setki
    // tysiecy - wspolny egzemplarz tekstu zamiast nowego co 2 s.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, string), string> KeyCache = new();

    // Klucz czujnika uzywany w calej appce: "Nazwa (Jednostka)"
    public static string Key(string name, string unit) =>
        KeyCache.GetOrAdd((name, unit), static k => $"{k.Item1} ({k.Item2})");

    // Jeden pelny odczyt: aktualizuje sprzet RAZ (Update kazdego urzadzenia i
    // jego pod-urzadzen) i z tych samych swiezych danych buduje zarowno
    // snapshot dla ikony/tooltipa, jak i pelna liste czujnikow dla okien.
    // Wolane z watku roboczego (Task.Run) przez TrayApplicationContext.
    public (SensorSnapshot Snapshot, List<SensorInfo> Sensors) ReadAll()
    {
        lock (_hardwareLock)
        {
            if (_disposed) return (new SensorSnapshot(), new());
            UpdateAllHardware();
            var snapshot = BuildSnapshot();
            var sensors = CollectAllSensors();
            // Publikacja cache BEZ locka sprzetu przy odczycie (patrz GetAllSensors):
            // lista po opublikowaniu nigdy nie jest modyfikowana.
            Volatile.Write(ref _cachedSensors, sensors);
            return (snapshot, new List<SensorInfo>(sensors));
        }
    }

    // Wszystkie sensory do przegladania/pinowania w oknie Sensory: plyta glowna,
    // CPU, GPU (wszystkie typy - temperatury, obciazenie, zegary, moc) i
    // WSZYSTKIE karty sieciowe - nie tylko ta wybrana w ustawieniach, bo to
    // okno ma sluzyc do przegladania wszystkiego co system zglasza.
    //
    // Zwraca KOPIE cache z ostatniego ReadAll() - tanie, bezpieczne z watku UI,
    // nie dotyka sprzetu. Tylko gdy cache jeszcze nie istnieje (np. kreator
    // pierwszego uruchomienia, zanim ruszyl timer) robi jeden pelny odczyt.
    public List<SensorInfo> GetAllSensors()
    {
        // Sciezka szybka: gotowy cache czytany BEZ _hardwareLock. Gdyby tu byl
        // lock, watek UI czekalby na trwajacy w tle odczyt sprzetu (setki ms) -
        // czyli dokladnie to przycinanie, ktorego sie pozbywamy.
        var cached = Volatile.Read(ref _cachedSensors);
        if (cached != null)
            return new List<SensorInfo>(cached);

        // Sciezka wolna - tylko gdy jeszcze nie bylo zadnego odczytu (kreator
        // pierwszego uruchomienia, zanim ruszyl timer): jeden pelny odczyt.
        return ReadAll().Sensors;
    }

    private void UpdateAllHardware()
    {
        foreach (var hardware in _hardware)
        {
            UpdateOne(hardware);
            foreach (var sub in hardware.SubHardware)
                UpdateOne(sub);
        }

        SessionGuard.Mark("odczyt kart sieciowych");
        try { _nics = _nicReader.Read(); }
        catch (Exception ex) { AppLog.Error("odczyt kart sieciowych", ex); }
    }

    // Kazde urzadzenie osobno: blad jednego (np. karta graficzna w trakcie
    // aktualizacji sterownika) nie moze zabrac odczytow wszystkim pozostalym.
    private static void UpdateOne(IHardware hardware)
    {
        SessionGuard.Mark($"odczyt: {hardware.Name}");
        try
        {
            hardware.Update();
        }
        catch (Exception ex)
        {
            AppLog.Error($"odczyt sprzetu {hardware.Name}", ex);
        }
    }

    // Zbiera czujniki z JUZ zaktualizowanego sprzetu (bez Update()).
    private List<SensorInfo> CollectAllSensors()
    {
        var result = new List<SensorInfo>();
        var usedKeys = new HashSet<string>();
        var gpuPreference = _settings.PreferredGpuVendor;

        foreach (var hardware in _hardware)
        {
            if (hardware.HardwareType is HardwareType.Motherboard or HardwareType.Cpu
                || IsMatchingGpuType(hardware.HardwareType, gpuPreference))
            {
                CollectSensors(hardware, result, usedKeys);
                foreach (var sub in hardware.SubHardware)
                    CollectSensors(sub, result, usedKeys);
            }
        }

        // Prefiks nazwy karty - inaczej "Upload Speed" dwoch kart bylby nie do
        // odroznienia.
        foreach (var nic in _nics)
        {
            AddSensor(result, usedKeys, $"{nic.Name}: Upload Speed", nic.UploadBps, "B/s", nic.Name);
            AddSensor(result, usedKeys, $"{nic.Name}: Download Speed", nic.DownloadBps, "B/s", nic.Name);
            AddSensor(result, usedKeys, $"{nic.Name}: Data Uploaded", nic.UploadedGb, "GB", nic.Name);
            AddSensor(result, usedKeys, $"{nic.Name}: Data Downloaded", nic.DownloadedGb, "GB", nic.Name);
            AddSensor(result, usedKeys, $"{nic.Name}: Network Utilization", nic.LoadPercent, "%", nic.Name);
        }

        return result;
    }

    // Klucze ("Nazwa (Jednostka)") glownej temperatury CPU/GPU - tych samych,
    // ktore trafiaja do ikony w trayu (FindPackageTemperature). Uzywane przez
    // kreator pierwszego uruchomienia do automatycznego przypiecia "wlasciwego"
    // sensora zamiast zmuszania usera do zgadywania ktory z kilkunastu wpisow
    // na liscie to "ta" temperatura.
    public (string? CpuTempKey, string? GpuTempKey) GetCuratedTempKeys()
    {
        string? cpuKey = null;
        string? gpuKey = null;
        var cpuPreference = _settings.PreferredCpuVendor;
        var gpuPreference = _settings.PreferredGpuVendor;

        lock (_hardwareLock)
        {
            foreach (var hardware in _hardware)
            {
                UpdateOne(hardware);

                if (cpuKey == null && hardware.HardwareType == HardwareType.Cpu && IsMatchingCpuName(hardware.Name, cpuPreference))
                    cpuKey = FindPackageTemperatureKey(hardware);
                else if (gpuKey == null && IsMatchingGpuType(hardware.HardwareType, gpuPreference))
                    gpuKey = FindPackageTemperatureKey(hardware);
            }
        }

        return (cpuKey, gpuKey);
    }

    private NicReader.Nic? Busiest() => _nics.MaxBy(n => n.DownloadedGb + n.UploadedGb);
    public string? GetBusiestAdapter() => Busiest()?.Name;

    // Nazwy wykrytych kart sieciowych (do listy wyboru w ustawieniach) - z
    // ostatniego odczytu, bez czekania na sprzet
    public List<string> GetNetworkAdapterNames()
    {
        return _nics.Select(n => n.Name).ToList();
    }

    private static void CollectSensors(IHardware hardware, List<SensorInfo> result, HashSet<string> usedKeys)
    {
        foreach (var sensor in hardware.Sensors)
            AddSensor(result, usedKeys, sensor.Name, sensor.Value, UnitFor(sensor.SensorType), hardware.Name);
    }

    // Klucz musi byc unikalny: dwie karty graficzne (albo grafika w procesorze +
    // osobna) maja identycznie nazwane czujniki, a wczesniej druga dostawala
    // wykres i Min/Max tej pierwszej. Pierwsza zachowuje stara nazwe (przypiete
    // sensory dzialaja dalej), kolejne dostaja nazwe urzadzenia z przodu.
    private static void AddSensor(List<SensorInfo> result, HashSet<string> usedKeys,
        string name, float? value, string unit, string hardwareName)
    {
        if (!usedKeys.Add(Key(name, unit)))
        {
            var baseName = $"{hardwareName}: {name}";
            name = baseName;
            for (int i = 2; !usedKeys.Add(Key(name, unit)); i++)
                name = $"{baseName} #{i}";
        }

        // Sterowniki potrafia zwrocic NaN/nieskonczonosc (dzielenie przez zero
        // przy mocy, taktowaniu) - dla reszty appki to po prostu brak odczytu.
        result.Add(new SensorInfo(hardwareName, name, Finite(value), unit));
    }

    private static float? Finite(float? value) => value is float v && float.IsFinite(v) ? v : null;

    private static string UnitFor(SensorType type) => type switch
    {
        SensorType.Temperature => "\u00b0C",
        SensorType.Fan => "RPM",
        SensorType.Voltage => "V",
        SensorType.Control or SensorType.Load or SensorType.Level or SensorType.Humidity => "%",
        SensorType.Throughput => "B/s",
        SensorType.Data => "GB",
        SensorType.SmallData => "MB",
        SensorType.Clock => "MHz",
        SensorType.Power => "W",
        SensorType.Current => "A",
        SensorType.Frequency => "Hz",
        SensorType.Flow => "L/h",
        SensorType.Energy => "mWh",
        SensorType.Noise => "dBA",
        SensorType.TimeSpan => "s",
        SensorType.Timing => "ns",
        SensorType.Conductivity => "\u00b5S/cm",
        SensorType.Factor => "x",
        _ => "",
    };

    // Nazwy wykrytego sprzetu (np. "AMD Ryzen 7 7800X3D", "AMD Radeon RX 7800 XT") -
    // dostepne od razu po Open(), nie wymagaja Update()/sensorow (do okna Info)
    public (string? CpuName, string? GpuName) GetHardwareNames()
    {
        string? cpuName = null;
        string? gpuName = null;
        var cpuPreference = _settings.PreferredCpuVendor;
        var gpuPreference = _settings.PreferredGpuVendor;

        foreach (var hardware in _hardware)
        {
            if (hardware.HardwareType == HardwareType.Cpu && IsMatchingCpuName(hardware.Name, cpuPreference))
                cpuName ??= hardware.Name;
            else if (IsMatchingGpuType(hardware.HardwareType, gpuPreference))
                gpuName ??= hardware.Name;
        }

        return (cpuName, gpuName);
    }

    // Buduje snapshot z JUZ zaktualizowanego sprzetu (bez Update()) - wolane
    // wylacznie pod _hardwareLock z ReadAll().
    private SensorSnapshot BuildSnapshot()
    {
        float? cpuTemp = null;
        float? gpuTemp = null;
        float? vrmTemp = null;
        float? cpuFanRpm = null;
        float? cpuLoad = null;
        float? netUpload = null;
        float? netDownload = null;

        // Czytane przy kazdym odswiezeniu, zeby zmiana w ustawieniach dzialala
        // od razu, bez restartu SensorReadera.
        var cpuPreference = _settings.PreferredCpuVendor;
        var gpuPreference = _settings.PreferredGpuVendor;
        var networkAdapterName = _settings.NetworkAdapterName;

        foreach (var hardware in _hardware)
        {
            bool isMatchingCpu = hardware.HardwareType == HardwareType.Cpu
                                 && IsMatchingCpuName(hardware.Name, cpuPreference);
            bool isMatchingGpu = IsMatchingGpuType(hardware.HardwareType, gpuPreference);
            bool isMotherboard = hardware.HardwareType == HardwareType.Motherboard;

            if (isMatchingCpu)
            {
                cpuTemp = FindPackageTemperature(hardware) ?? cpuTemp;
                cpuLoad ??= FindNamedLoad(hardware, "CPU Total");
            }
            else if (isMatchingGpu)
            {
                // Przy Auto i kilku kartach w systemie bierzemy pierwsza znaleziona,
                // ktora faktycznie zwraca temperature - kolejnosc enumeracji przez
                // LibreHardwareMonitorLib nie jest gwarantowana, ale w praktyce
                // stabilna dla danego systemu miedzy uruchomieniami.
                gpuTemp ??= FindPackageTemperature(hardware);
            }
            else if (isMotherboard)
            {
                vrmTemp ??= FindNamedTemperature(hardware, "VRM MOS");
                // "CPU Fan" wystepuje na wielu plytach DWA razy - jako Control
                // (procent PWM) i jako Fan (RPM). Bierzemy konkretnie RPM -
                // bardziej czytelne/uzyteczne jako "predkosc wentylatora" niz
                // surowy procent sterowania.
                cpuFanRpm ??= FindNamedFanRpm(hardware, "CPU Fan");
            }

            // Niektore plytki/GPU zglaszaja dodatkowe czujniki jako "SubHardware"
            // (na plycie glownej to wlasnie SuperIO, gdzie zwykle siedzi VRM MOS)
            foreach (var sub in hardware.SubHardware)
            {
                if (isMatchingCpu && cpuTemp == null)
                    cpuTemp = FindPackageTemperature(sub);
                else if (isMatchingGpu && gpuTemp == null)
                    gpuTemp = FindPackageTemperature(sub);
                else if (isMotherboard)
                {
                    if (vrmTemp == null) vrmTemp = FindNamedTemperature(sub, "VRM MOS");
                    if (cpuFanRpm == null) cpuFanRpm = FindNamedFanRpm(sub, "CPU Fan");
                }
            }
        }

        // Brak wybranej karty (null/"Auto") - ta, przez ktora przeszlo najwiecej
        // danych. "Pierwsza z listy" trafiala na nieuzywany port albo VPN.
        var nic = string.IsNullOrEmpty(networkAdapterName)
            ? Busiest()
            : _nics.FirstOrDefault(n => n.Name == networkAdapterName);
        netUpload = nic?.UploadBps;
        netDownload = nic?.DownloadBps;

        return new SensorSnapshot
        {
            CpuTempC = Finite(cpuTemp),
            GpuTempC = Finite(gpuTemp),
            VrmTempC = Finite(vrmTemp),
            CpuFanRpm = Finite(cpuFanRpm),
            CpuLoadPercent = Finite(cpuLoad),
            NetUploadBps = netUpload,
            NetDownloadBps = netDownload,
        };
    }

    private static bool IsMatchingCpuName(string? hardwareName, CpuVendorPreference preference)
    {
        if (preference == CpuVendorPreference.Auto) return true;
        var name = hardwareName ?? string.Empty;
        return preference switch
        {
            CpuVendorPreference.Intel => name.Contains("Intel", StringComparison.OrdinalIgnoreCase),
            CpuVendorPreference.Amd => name.Contains("AMD", StringComparison.OrdinalIgnoreCase)
                                     || name.Contains("Ryzen", StringComparison.OrdinalIgnoreCase),
            _ => true,
        };
    }

    private static bool IsMatchingGpuType(HardwareType type, GpuVendorPreference preference)
    {
        bool isAnyGpu = type == HardwareType.GpuAmd
                      || type == HardwareType.GpuNvidia
                      || type == HardwareType.GpuIntel;
        if (!isAnyGpu) return false;

        return preference switch
        {
            GpuVendorPreference.Amd => type == HardwareType.GpuAmd,
            GpuVendorPreference.Intel => type == HardwareType.GpuIntel,
            GpuVendorPreference.Nvidia => type == HardwareType.GpuNvidia,
            _ => true, // Auto - dowolna wykryta karta
        };
    }

    // Szuka konkretnego, nazwanego czujnika temperatury (np. "VRM MOS") -
    // dokladne dopasowanie nazwy, w odroznieniu od FindPackageTemperature
    // ktore probuje zgadnac "glowny" czujnik CPU/GPU po wzorcach nazw.
    private static float? FindNamedTemperature(IHardware hardware, string sensorName)
    {
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType == SensorType.Temperature &&
                sensor.Name.Equals(sensorName, StringComparison.OrdinalIgnoreCase))
                return sensor.Value;
        }
        return null;
    }

    // Jak FindNamedTemperature, tylko dla czujnikow typu Fan (RPM).
    private static float? FindNamedFanRpm(IHardware hardware, string sensorName)
    {
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType == SensorType.Fan &&
                sensor.Name.Equals(sensorName, StringComparison.OrdinalIgnoreCase))
                return sensor.Value;
        }
        return null;
    }

    // Jak FindNamedTemperature, tylko dla czujnikow typu Load (%).
    private static float? FindNamedLoad(IHardware hardware, string sensorName)
    {
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType == SensorType.Load &&
                sensor.Name.Equals(sensorName, StringComparison.OrdinalIgnoreCase))
                return sensor.Value;
        }
        return null;
    }

    // Jak FindPackageTemperature, tylko zwraca KLUCZ ("Nazwa (Jednostka)")
    // zamiast wartosci - do zasilenia PinnedSensors przez kreator.
    private static string? FindPackageTemperatureKey(IHardware hardware)
    {
        ISensor? best = null;
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType != SensorType.Temperature) continue;

            if (sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase)
             || sensor.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
             || sensor.Name.Contains("Core (Tctl", StringComparison.OrdinalIgnoreCase)
             || sensor.Name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase))
            {
                return $"{sensor.Name} (\u00b0C)";
            }

            best ??= sensor;
        }
        return best != null ? $"{best.Name} (\u00b0C)" : null;
    }

    private static float? FindPackageTemperature(IHardware hardware)
    {
        // Preferuj czujnik "Package"/"Core (Tctl/Tdie)" (Ryzen/Intel) albo "GPU Core"
        // (Radeon/Arc/GeForce), w razie braku - pierwszy dostepny czujnik Temperature.
        ISensor? best = null;
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType != SensorType.Temperature) continue;

            if (sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase)
             || sensor.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
             || sensor.Name.Contains("Core (Tctl", StringComparison.OrdinalIgnoreCase)
             || sensor.Name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase))
            {
                return sensor.Value;
            }

            best ??= sensor;
        }
        return best?.Value;
    }

    // Konwertuje bytes/s na MB/s lub Mb/s w zaleznosci od ustawienia
    public static string FormatNetworkSpeed(float? bps, NetworkSpeedUnit unit)
    {
        if (bps is not float speed) return "n/a";

        if (unit == NetworkSpeedUnit.MBps)
        {
            var mbs = speed / (1024 * 1024); // bytes to megabytes
            return $"{mbs:0.0} MB/s";
        }
        else // Mbps
        {
            var mbps = speed * 8 / (1024 * 1024); // bytes to megabits
            return $"{mbps:0.0} Mb/s";
        }
    }

    public void Dispose()
    {
        // Czekamy az skonczy sie trwajacy odczyt, ale nie w nieskonczonosc:
        // zawieszony sterownik blokowal tu zamkniecie calej appki.
        if (!Monitor.TryEnter(_hardwareLock, TimeSpan.FromSeconds(3)))
        {
            AppLog.Warn("odczyt sprzetu nie skonczyl sie w 3 s, zamykam bez zwalniania sterownika");
            return;
        }
        try
        {
            if (_disposed) return;
            _disposed = true;
            _computer.Close();
        }
        catch (Exception ex)
        {
            AppLog.Error("zamykanie LibreHardwareMonitor", ex);
        }
        finally
        {
            Monitor.Exit(_hardwareLock);
        }
    }
}
