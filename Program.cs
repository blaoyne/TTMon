using Microsoft.Win32;

namespace TTMon;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Jedna kopia na sesje uzytkownika. Dwie naraz (autostart + reczne
        // odpalenie) nadpisywaly sobie settings.json i rownolegle odpytywaly
        // ten sam sterownik sprzetu.
        using var mutex = new Mutex(initiallyOwned: true, @"Local\TTMon_SingleInstance", out var isFirst);
        if (!isFirst) return;

        // Zanim powstanie pierwsze okno: wyjatek w obsludze okna laduje w logu i
        // appka dziala dalej, zamiast pokazywac okno bledu WinForms.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => AppLog.Error("watek UI", e.Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppLog.Error("zadanie w tle", e.Exception);
            e.SetObserved();
        };
        // Tego nie da sie juz uratowac (.NET konczy proces), ale zostaje slad
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            AppLog.Error("KRYTYCZNY wyjatek poza watkiem UI - proces konczy prace",
                e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));

        ApplicationConfiguration.Initialize();
        SessionGuard.Start();

        // Wylogowanie/zamkniecie systemu to normalny koniec, nie awaria
        SystemEvents.SessionEnded += (_, _) => SessionGuard.Stop("zamykanie sesji Windows");

        // Kontekst watku UI ustawiony jawnie PRZED pierwszym await w
        // TrayApplicationContext - dzieki temu kontynuacje na pewno wracaja na
        // watek UI, a nie na przypadkowy watek z puli.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        try
        {
            // Program bez glownego okna - dziala wylacznie jako ikona w trayu.
            Application.Run(new TrayApplicationContext());
            SessionGuard.Stop("zamkniete przez uzytkownika");
        }
        catch (Exception ex)
        {
            AppLog.Error("start / petla glowna", ex);
            throw;
        }
    }
}
