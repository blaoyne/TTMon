using System.Text.Json;
using System.Text.Json.Serialization;

namespace TTMon;

public enum AppLanguage { PL, EN }

// LibreHardwareMonitorLib nie rozroznia CPU po producencie w HardwareType (jest
// tylko jeden typ "Cpu") - dopasowanie po nazwie sprzetu (Intel/AMD w nazwie).
// W praktyce jeden komputer ma jeden fizyczny CPU, wiec "Auto" wystarcza -
// ten wybor sluzy glownie gdy Auto z jakiegos powodu trafi zly odczyt.
public enum CpuVendorPreference { Auto, Intel, Amd }

// Do wyboru gdy w systemie jest wiecej niz jedna karta graficzna (np. iGPU +
// dedykowana karta) - Auto bierze pierwsza znaleziona, ktora zwraca temperature.
public enum GpuVendorPreference { Auto, Intel, Amd, Nvidia }

// Realnego rozmiaru ikony w trayu nie da sie zmienic (patrz TrayIconRenderer),
// wiec to reguluje jak duzo miejsca w obrebie tego stalego kwadratu zajmuje
// tekst - z automatycznym dopasowaniem, zeby nigdy sie nie ucinal.
public enum IconSizeLevel { Small, Medium, Large }

// Bahnschrift jest wbudowany w Windows 10/11 (dziala od razu). Dosis i
// JetBrainsMono NIE sa czcionkami systemowymi - wymagaja plikow w Resources/
// dostarczonych przez usera i osadzonych w binarce (patrz EmbeddedFontLoader.cs);
// jesli pliku nie ma, wybor cicho spada z powrotem na Segoe UI.
public enum TrayFontChoice
{
    SegoeUI, Bahnschrift, Dosis, JetBrainsMono,
    FiraCodeMono, EnvyCodeRMono, TerminessMono, MesloLGLMono, HurmitMono,
}

// ColoredText (domyslne, dotychczasowe): kolorowe cyfry na przezroczystym tle -
// zalezne od tego co siedzi POD ikona na pasku zadan (stad walka o widocznosc).
// ColoredBackground (nowe, "bajer" na probe): kolorowa PLYTA jako tlo, tekst
// czarny/bialy dobierany automatycznie dla kontrastu WZGLEDEM TEJ PLYTY - eliminuje
// caly problem nieznanego tla, bo my sami definiujemy jedyne tlo jakie sie liczy.
public enum IconColorMode { ColoredText, ColoredBackground }

// Jednostka przesylu danych w sieci: MB/s (megabajty) lub Mb/s (megabity)
public enum NetworkSpeedUnit { MBps, Mbps }

// Co pokazuje ikona w trayu
public enum IconSource { Cpu, Gpu, Vrm, Wan }

// Krawedz ekranu do ktorej przylega mini okienko
public enum WindowEdgeStick { None, Left, Right, Top, Bottom }

public class AppSettings
{
    public AppLanguage Language { get; set; } = AppLanguage.PL;

    public bool ShowCpu { get; set; } = true;
    public bool ShowGpu { get; set; } = true;
    public bool ShowWan { get; set; } = true;
    public bool ShowVrm { get; set; } = true;
    public bool ShowCpuFan { get; set; } = true;
    public bool ShowCpuLoad { get; set; } = true;
    public bool ShowNetworkThroughput { get; set; } = false;

    // Co pokazuje ikona. null = plik sprzed 0.23, gdzie ikona brala pierwszy
    // wlaczony odczyt z listy CPU > GPU > VRM > WAN (patrz Normalize)
    public IconSource? IconSource { get; set; }

    // null/pusty = "Auto" (karta z najwiekszym ruchem)
    public string? NetworkAdapterName { get; set; }

    public NetworkSpeedUnit NetworkSpeedUnit { get; set; } = NetworkSpeedUnit.MBps;

    // Klucze ("Nazwa (Jednostka)") czujnikow zaznaczonych w oknie Sensory do
    // pokazania rowniez w okienku podgladu (DetailsForm) - patrz SensorsForm.cs
    public List<string> PinnedSensors { get; set; } = new();

    // Klucze czujnikow jawnie ukrytych przez usera (prawy klik w oknie Sensory) -
    // NIE oparte na aktualnej wartosci (poprzednie podejscie "ukryj wartosc 0"
    // migotalo, bo niektore sensory fluktuuja wokol zera miedzy odczytami)
    public List<string> HiddenSensors { get; set; } = new();

    public GradientPreset GradientPreset { get; set; } = GradientPreset.Classic;

    public CpuVendorPreference PreferredCpuVendor { get; set; } = CpuVendorPreference.Auto;
    public GpuVendorPreference PreferredGpuVendor { get; set; } = GpuVendorPreference.Auto;
    public IconSizeLevel IconSize { get; set; } = IconSizeLevel.Medium;
    public TrayFontChoice TrayFont { get; set; } = TrayFontChoice.Bahnschrift;

    public bool ShowSplash { get; set; } = true;
    public bool EnableLogging { get; set; } = false;
    public bool DetailsAlwaysOnTop { get; set; } = false;
    public int? DetailsWindowX { get; set; }
    public int? DetailsWindowY { get; set; }
    public int? DetailsWindowWidth { get; set; }

    // Okno glowne: polozenie i rozmiar w pikselach oraz zakres wykresow
    public int[]? MainWindowBounds { get; set; }
    public int OverviewMinutes { get; set; } = 3;

    // Minutowa historia wykresow na dysku (HistoryStore)
    public bool SaveHistory { get; set; } = true;

    // Do 0.22 WAN dokladal sie do podgladu sam, bez wpisu na liscie. Od 0.23
    // to zwykly wpis (gwiazdka), wiec raz dopisujemy go do starych ustawien.
    public bool WanPinMigrated { get; set; }
    public WindowEdgeStick DetailsWindowEdgeStick { get; set; } = WindowEdgeStick.None;
    public bool IconOutline { get; set; } = true;
    public bool IconBackgroundPlate { get; set; } = true;
    public IconColorMode IconColorMode { get; set; } = IconColorMode.ColoredText;
    public bool DarkMode { get; set; } = false;

    // Czy kreator pierwszego uruchomienia juz przeszedl - jesli false, pokazuje
    // sie raz przy starcie (patrz SetupWizardForm.cs / TrayApplicationContext)
    public bool SetupCompleted { get; set; } = false;

    // Przezroczystosc okienka podgladu (40-100%) - suwak jest W SAMYM oknie
    // podgladu (nad przyciskiem Zamknij), to pole to tylko trwaly zapis
    // ostatnio ustawionej wartosci
    public int DetailsOpacityPercent { get; set; } = 100;

    // Adres pingowany do pomiaru opoznienia WAN (musi odpowiadac na ICMP)
    public string WanPingHost { get; set; } = "1.1.1.1";

    // Zakres gradientu temperatury (stopnie C), wspolny dla CPU i GPU -
    // ponizej Min = najzimniejszy kolor gradientu, powyzej Max = najgoretszy
    public float TempGradientMinC { get; set; } = 30f;
    public float TempGradientMaxC { get; set; } = 90f;

    // Zakres gradientu opoznienia WAN (milisekundy)
    public int WanGradientMinMs { get; set; } = 0;
    public int WanGradientMaxMs { get; set; } = 200;

    public int RefreshIntervalMs { get; set; } = 2000;

    [JsonIgnore]
    private static string SettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TTMon", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded != null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            // Uszkodzony plik: wracamy do domyslnych, ale stary zachowujemy obok -
            // inaczej pierwszy zapis bezpowrotnie skasowalby ustawienia usera.
            AppLog.Error("wczytanie ustawien", ex);
            try { File.Copy(SettingsPath, SettingsPath + ".uszkodzony", overwrite: true); } catch { /* trudno */ }
        }
        var defaults = new AppSettings();
        defaults.Normalize();
        return defaults;
    }

    // Recznie edytowany albo starszy plik moze miec null-e i wartosci, na ktorych
    // WinForms rzuca wyjatek juz przy starcie (np. Timer.Interval = 0).
    private void Normalize()
    {
        PinnedSensors ??= new();
        HiddenSensors ??= new();
        if (string.IsNullOrWhiteSpace(WanPingHost)) WanPingHost = "1.1.1.1";
        RefreshIntervalMs = Math.Clamp(RefreshIntervalMs, 500, 60000);
        DetailsOpacityPercent = Math.Clamp(DetailsOpacityPercent, 40, 100);
        if (!(TempGradientMaxC > TempGradientMinC)) TempGradientMaxC = TempGradientMinC + 1;
        if (WanGradientMaxMs <= WanGradientMinMs) WanGradientMaxMs = WanGradientMinMs + 1;
        if (!OverviewPage.Ranges.Contains(OverviewMinutes)) OverviewMinutes = 3;
        if (MainWindowBounds is { Length: not 4 }) MainWindowBounds = null;

        IconSource ??= ShowCpu ? TTMon.IconSource.Cpu : ShowGpu ? TTMon.IconSource.Gpu
            : ShowVrm ? TTMon.IconSource.Vrm : ShowWan ? TTMon.IconSource.Wan : TTMon.IconSource.Cpu;

        if (!WanPinMigrated)
        {
            WanPinMigrated = true;
            if (SetupCompleted && ShowWan && !PinnedSensors.Contains(AppModel.WanKey)) PinnedSensors.Add(AppModel.WanKey);
        }
    }

    // Do 0.21 czujniki taktowania, mocy itd. nie mialy jednostki i ich klucz
    // konczyl sie na "()". Teraz maja (MHz, W...), wiec przepisujemy zapisane
    // klucze na nowe - bez tego zniknelyby z podgladu.
    public void MigrateUnitlessKeys(IEnumerable<SensorInfo> sensors)
    {
        bool IsOld(string key) => key.EndsWith(" ()", StringComparison.Ordinal);
        if (!PinnedSensors.Any(IsOld) && !HiddenSensors.Any(IsOld)) return;

        var byOldKey = sensors.Where(s => s.Unit.Length > 0)
            .ToLookup(s => $"{s.Name} ()", s => s.Key);
        string[] knownUnits = { " (MHz)", " (W)", " (MB)", " (A)", " (x)" };
        IEnumerable<string> Candidates(string key) =>
            byOldKey[key].Where(k => knownUnits.Any(u => k.EndsWith(u, StringComparison.Ordinal)));

        PinnedSensors = PinnedSensors.Select(k => IsOld(k) ? Candidates(k).FirstOrDefault() ?? k : k).Distinct().ToList();
        HiddenSensors = HiddenSensors.SelectMany(k => IsOld(k) ? Candidates(k).DefaultIfEmpty(k) : new[] { k }).Distinct().ToList();
        Save();
    }

    // ---- Podglad zmian "na zywo" (okno Ustawienia) -------------------------
    //
    // Okno Ustawienia zapisuje zmiany prosto do TEGO obiektu (zeby ikona,
    // wykresy i otwarte okna reagowaly od razu), ale zapis na dysk nastepuje
    // dopiero po kliknieciu Zapisz. BeginPreview() zapamietuje wartosci
    // sprzed zmian: RevertPreview() je przywraca (zamkniecie bez zapisu), a
    // Save() wywolany przez INNE okno w trakcie podgladu (np. zapis pozycji
    // okna podgladu) zapisuje wartosci z baseline, nie niezatwierdzone zmiany.
    //
    // Autostart to zadanie w Harmonogramie, nie pole tutaj - zmienia sie przy Zapisz.
    private static readonly string[] PreviewProperties =
    {
        nameof(ShowCpu), nameof(ShowGpu), nameof(ShowWan), nameof(ShowVrm),
        nameof(ShowCpuFan), nameof(ShowCpuLoad), nameof(ShowNetworkThroughput),
        nameof(NetworkAdapterName), nameof(NetworkSpeedUnit), nameof(GradientPreset),
        nameof(PreferredCpuVendor), nameof(PreferredGpuVendor), nameof(IconSize),
        nameof(TrayFont), nameof(DetailsAlwaysOnTop), nameof(DetailsWindowEdgeStick),
        nameof(IconOutline), nameof(IconBackgroundPlate), nameof(IconColorMode),
        nameof(DarkMode), nameof(Language), nameof(ShowSplash), nameof(EnableLogging), nameof(SaveHistory),
        nameof(IconSource), nameof(DetailsOpacityPercent), nameof(WanPingHost), nameof(TempGradientMinC),
        nameof(TempGradientMaxC), nameof(WanGradientMinMs), nameof(WanGradientMaxMs),
    };

    private AppSettings? _previewBaseline;

    // Czy pole rozni sie od zapisanego (znacznik przy opcji w Ustawieniach)
    public bool IsChanged(string property)
    {
        if (_previewBaseline == null) return false;
        var p = typeof(AppSettings).GetProperty(property)!;
        return !Equals(p.GetValue(this), p.GetValue(_previewBaseline));
    }

    public int ChangedCount => PreviewProperties.Count(IsChanged);

    public void BeginPreview() => _previewBaseline = CloneViaJson();

    // Zmiany zatwierdzone (po Zapisz) - baseline juz niepotrzebny
    public void CommitPreview() => _previewBaseline = null;

    public void RevertPreview()
    {
        if (_previewBaseline == null) return;
        CopyPreviewPropertiesFrom(_previewBaseline);
        _previewBaseline = null;
    }

    private AppSettings CloneViaJson() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this)) ?? new AppSettings();

    private void CopyPreviewPropertiesFrom(AppSettings source)
    {
        foreach (var name in PreviewProperties)
        {
            var property = typeof(AppSettings).GetProperty(name)!;
            property.SetValue(this, property.GetValue(source));
        }
    }

    // Zmiana zrobiona POZA strona Ustawienia (menu mini okienka): ma zostac
    // zapisana od razu, takze gdy na tamtej stronie sa niezapisane zmiany.
    public void SaveNow(Action change)
    {
        change();
        if (_previewBaseline is { } baseline)
            baseline.DetailsAlwaysOnTop = DetailsAlwaysOnTop;
        Save();
    }

    // Zwraca false, gdy zapis sie nie udal (szczegoly w logu). Nie rzuca -
    // wolane m.in. przy zamykaniu okien, gdzie wyjatek nie ma kto obsluzyc.
    public bool Save()
    {
        try
        {
            Write();
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("zapis ustawien", ex);
            return false;
        }
    }

    private void Write()
    {
        var dir = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(dir);

        // W trakcie podgladu zapisujemy wartosci sprzed podgladu, nie te
        // niezatwierdzone (patrz komentarz wyzej).
        var toWrite = this;
        if (_previewBaseline != null)
        {
            toWrite = CloneViaJson();
            toWrite.CopyPreviewPropertiesFrom(_previewBaseline);
        }

        var json = JsonSerializer.Serialize(toWrite, new JsonSerializerOptions { WriteIndented = true });

        // Najpierw plik obok, potem podmiana: zanik zasilania w trakcie zapisu
        // zostawia stary, caly plik zamiast obcietego.
        var temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, SettingsPath, overwrite: true);
    }
}
