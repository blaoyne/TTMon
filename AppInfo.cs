namespace TTMon;

public static class AppInfo
{
    public const string AppName = "TTMon";
    public const string Tagline = "CPU/GPU/WAN Delay Tray Monitor";
    public const string Author = "Blaoyne";

    public const string Version = "1.1.0";

    // Czy proces dziala z uprawnieniami administratora. Bez tego
    // LibreHardwareMonitorLib nie ma dostepu do rejestrow CPU (temperatura) ani
    // do ukladow Super I/O plyty (wentylatory, napiecia) - te czujniki zwracaja
    // n/a. Build Debug celowo uruchamia sie BEZ admina (app.debug.manifest),
    // wiec uzywamy tego do pokazania wyraznej informacji w oknach.
    public static bool IsElevated
    {
        get
        {
            try
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                return new System.Security.Principal.WindowsPrincipal(identity)
                    .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return true; // nie umiemy sprawdzic - nie straszymy usera ostrzezeniem
            }
        }
    }

    // Uwaga: to jest data ostatniej modyfikacji pliku .exe na dysku, nie
    // "prawdziwa" data kompilacji osadzona przez kompilator (.NET domyslnie
    // tego nie robi bez dodatkowej konfiguracji deterministic-build) -
    // w praktyce dla lokalnego dotnet build/publish to i tak to samo.
    //
    // Environment.ProcessPath (nie Assembly.Location!) - Assembly.Location
    // zwraca PUSTY string w trybie PublishSingleFile (ostrzezenie kompilatora
    // IL3000), bo zbudowany .exe to samorozpakowujacy sie kontener, nie
    // zwykle zestawienie .NET z normalna sciezka na dysku.
    public static DateTime BuildDate
    {
        get
        {
            try
            {
                var path = Environment.ProcessPath;
                return path != null ? File.GetLastWriteTime(path) : DateTime.MinValue;
            }
            catch
            {
                return DateTime.MinValue;
            }
        }
    }
}
