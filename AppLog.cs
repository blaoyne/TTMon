using System.Diagnostics;
using System.Text;

namespace TTMon;

// Dziennik zdarzen aplikacji: %APPDATA%\TTMon\logs\ttmon.log (po 1 MB stary
// plik laduje jako ttmon.1.log, wiecej nie trzymamy). Wolno wolac z dowolnego
// watku. Blad zapisu nigdy nie wychodzi na zewnatrz - logowanie nie moze samo
// wywalic appki.
public static class AppLog
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly object Gate = new();

    // Ten sam blad powtarzany co 2 s zapchalby log w godzine - identyczne wpisy
    // przepuszczamy najwyzej raz na 10 minut.
    private static readonly Dictionary<string, DateTime> LastByKey = new();
    private static readonly TimeSpan RepeatInterval = TimeSpan.FromMinutes(10);

    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TTMon");

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");
    public static string LogFilePath { get; } = Path.Combine(LogDirectory, "ttmon.log");

    public static void Info(string message) => Write("INFO ", message);
    public static void Warn(string message) => Write("WARN ", message);

    public static void Error(string where, Exception ex)
    {
        lock (Gate)
        {
            var key = $"{where}|{ex.GetType().FullName}|{ex.Message}";
            var now = DateTime.UtcNow;
            if (LastByKey.TryGetValue(key, out var last) && now - last < RepeatInterval) return;
            if (LastByKey.Count > 200) LastByKey.Clear();
            LastByKey[key] = now;
        }
        Write("ERROR", $"{where}: {ex}");
    }

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogDirectory);
                var file = new FileInfo(LogFilePath);
                if (file.Exists && file.Length > MaxBytes)
                    File.Move(LogFilePath, Path.Combine(LogDirectory, "ttmon.1.log"), overwrite: true);

                File.AppendAllText(LogFilePath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch
        {
            // Dysk pelny / brak uprawnien - trudno
        }
    }

    // Otwiera folder z logami w Eksploratorze (okno Info, dymek po wywalce)
    public static void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            using var process = Process.Start(new ProcessStartInfo(LogDirectory) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Error("AppLog.OpenFolder", ex);
        }
    }
}
