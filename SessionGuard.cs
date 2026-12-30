using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

namespace TTMon;

// "Czarna skrzynka": caly czas trzyma na dysku informacje CO appka robi i kiedy
// ostatnio dawala znak zycia. Zwykly log nie wystarcza, bo najgorsze wywalki
// (blad w natywnym sterowniku, zabicie procesu z zewnatrz) nie daja .NET-owi
// szansy niczego zapisac. Plik jest zmapowany w pamieci, wiec ostatni wpis
// utrwala system operacyjny, nawet gdy proces znika w ulamku sekundy.
//
// Przy nastepnym starcie Start() sprawdza, czy poprzednia sesja zamknela sie
// normalnie. Jesli nie - zapisuje do logu ostatnia czynnosc, czas dzialania i
// wpis o awarii z Dziennika zdarzen Windows (tam jest nazwa winnego modulu).
public static class SessionGuard
{
    private const int Size = 1024;
    private static readonly object Gate = new();
    private static readonly string StatePath = Path.Combine(AppLog.DataDirectory, "session.state");

    private static MemoryMappedFile? _file;
    private static MemoryMappedViewAccessor? _view;
    private static readonly DateTime Started = DateTime.UtcNow;
    private static string _stage = "start";
    private static DateTime _lastResourceLog = DateTime.MinValue;

    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);

    // true = poprzednia sesja padla (a nie zostala zamknieta razem z systemem)
    public static bool PreviousSessionCrashed { get; private set; }

    public static void Start()
    {
        try
        {
            Directory.CreateDirectory(AppLog.DataDirectory);
            var previous = ReadPrevious();

            _file = MemoryMappedFile.CreateFromFile(StatePath, FileMode.OpenOrCreate, null, Size);
            _view = _file.CreateViewAccessor(0, Size);
            WriteState("RUNNING");

            AppLog.Info($"=== {AppInfo.AppName} {AppInfo.Version} start, PID {Environment.ProcessId}, admin: {AppInfo.IsElevated}, {RuntimeInformation.OSDescription} ===");
            if (previous != null) ReportPrevious(previous);
        }
        catch (Exception ex)
        {
            AppLog.Error("SessionGuard.Start", ex);
        }
    }

    // Zaznacza biezaca czynnosc (np. "Update: AMD Radeon"). Tanie - zapis do
    // pamieci zmapowanej, bez dotykania dysku.
    public static void Mark(string stage)
    {
        lock (Gate)
        {
            _stage = stage;
            WriteState("RUNNING");
        }
    }

    // Raz na godzine zapisuje zuzycie zasobow - wyciek widac wtedy w logu jako
    // rosnace liczby na dlugo przed wywalka.
    public static void Heartbeat()
    {
        Mark("bezczynnosc");
        if (DateTime.UtcNow - _lastResourceLog < TimeSpan.FromHours(1)) return;
        _lastResourceLog = DateTime.UtcNow;
        try
        {
            using var p = Process.GetCurrentProcess();
            AppLog.Info($"zasoby: GDI {GetGuiResources(p.Handle, 0)}, USER {GetGuiResources(p.Handle, 1)}, uchwyty {p.HandleCount}, watki {p.Threads.Count}, pamiec {p.PrivateMemorySize64 / 1048576} MB, dziala {DateTime.UtcNow - Started:d\\.hh\\:mm}");
        }
        catch (Exception ex)
        {
            AppLog.Error("SessionGuard.Heartbeat", ex);
        }
    }

    public static void Stop(string reason)
    {
        lock (Gate)
        {
            if (_view == null) return;
            WriteState("CLOSED");
            _view.Dispose();
            _file?.Dispose();
            _view = null;
            _file = null;
        }
        AppLog.Info($"koniec pracy: {reason}");
    }

    private static void WriteState(string status)
    {
        lock (Gate)
        {
            if (_view == null) return;
            var text = $"{status}\n{Started.Ticks}\n{DateTime.UtcNow.Ticks}\n{_stage}\n";
            var bytes = new byte[Size];
            var encoded = Encoding.UTF8.GetBytes(text);
            Array.Copy(encoded, bytes, Math.Min(encoded.Length, Size - 1));
            _view.WriteArray(0, bytes, 0, Size);
        }
    }

    private sealed record State(DateTime StartedUtc, DateTime LastSeenUtc, string Stage);

    // null = nie bylo poprzedniej sesji albo zamknela sie normalnie
    private static State? ReadPrevious()
    {
        if (!File.Exists(StatePath)) return null;
        var parts = Encoding.UTF8.GetString(File.ReadAllBytes(StatePath)).TrimEnd('\0').Split('\n');
        if (parts.Length < 4 || parts[0] != "RUNNING") return null;
        if (!long.TryParse(parts[1], out var started) || !long.TryParse(parts[2], out var seen)) return null;
        return new State(new DateTime(started, DateTimeKind.Utc), new DateTime(seen, DateTimeKind.Utc), parts[3]);
    }

    private static void ReportPrevious(State previous)
    {
        var uptime = previous.LastSeenUtc - previous.StartedUtc;
        var bootUtc = DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
        var details = $"ostatni znak zycia {previous.LastSeenUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}, dzialala {uptime:d\\.hh\\:mm\\:ss}, ostatnia czynnosc: \"{previous.Stage}\"";

        if (previous.LastSeenUtc < bootUtc)
        {
            AppLog.Warn($"poprzednia sesja przerwana restartem/wylaczeniem komputera; {details}");
            return;
        }

        PreviousSessionCrashed = true;
        AppLog.Warn($"POPRZEDNIA SESJA PADLA BEZ POZEGNANIA; {details}");
        if (Math.Abs((uptime - TimeSpan.FromHours(72)).TotalMinutes) < 10)
            AppLog.Warn("czas dzialania to rowne 72 h - tyle wynosi domyslny limit zadania w Harmonogramie, po ktorym Windows sam ubija proces");

        _ = Task.Run(() => LogWindowsCrashEvents(previous.LastSeenUtc));
    }

    // Dziennik zdarzen Windows, log Application: ".NET Runtime" (1026) =
    // nieobsluzony wyjatek, "Application Error" (1000) = awaria natywna z nazwa
    // modulu, w ktorym proces padl.
    private static void LogWindowsCrashEvents(DateTime lastSeenUtc)
    {
        try
        {
            var from = lastSeenUtc.AddMinutes(-2).ToString("yyyy-MM-ddTHH:mm:ss.000Z");
            var to = lastSeenUtc.AddMinutes(10).ToString("yyyy-MM-ddTHH:mm:ss.000Z");
            var query = "*[System[(EventID=1000 or EventID=1001 or EventID=1026) and "
                        + $"TimeCreated[@SystemTime>='{from}' and @SystemTime<='{to}']]]";

            using var reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, query));
            int found = 0;
            while (reader.ReadEvent() is EventRecord record)
            {
                using (record)
                {
                    var text = record.FormatDescription()
                               ?? string.Join(" | ", record.Properties.Select(p => p.Value?.ToString()));
                    if (!text.Contains("TTMon", StringComparison.OrdinalIgnoreCase)) continue;
                    found++;
                    AppLog.Warn($"Dziennik zdarzen Windows, {record.ProviderName} {record.Id}, {record.TimeCreated:HH:mm:ss}:{Environment.NewLine}{text}");
                }
            }
            if (found == 0)
                AppLog.Warn("w Dzienniku zdarzen Windows nie ma wpisu o awarii TTMon - to wyglada na zabicie procesu z zewnatrz (Harmonogram, Menedzer zadan, antywirus), a nie na blad");
        }
        catch (Exception ex)
        {
            AppLog.Error("SessionGuard.LogWindowsCrashEvents", ex);
        }
    }
}
