using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace TTMon;

// Autostart przez Harmonogram Zadan (schtasks.exe), NIE przez zwykly klucz
// rejestru Run - ten drugi przy programie z manifestem requireAdministrator
// dawalby prompt UAC przy KAZDYM logowaniu.
//
// Zadanie tworzymy z pliku XML, a nie z samych przelacznikow schtasks. Zadanie
// zrobione przelacznikami dostaje ukryte ustawienia domyslne, ktorych nie da
// sie z linii polecen zmienic, a dla programu dzialajacego non stop sa zabojcze:
//   - "zatrzymaj, jesli dziala dluzej niz 3 dni" - Windows po cichu ubijal
//     TTMon po 72 h, bez zadnego sladu w logach,
//   - "tylko na zasilaniu sieciowym" / "zatrzymaj po przejsciu na baterie",
//   - obnizony priorytet procesu.
//
// Opoznienie 30 s: przy logowaniu rusza naraz wiele programow i TTMon czasem
// nie zdazyl wystartowac.
public static class AutostartManager
{
    private const string TaskName = "TTMon_Autostart";

    public static bool IsEnabled() => Run($"/Query /TN \"{TaskName}\"", logFailure: false);

    // Zwraca false jesli operacja sie nie udala - wolajacy powinien wtedy
    // poinformowac usera, ze autostart nie zostal ustawiony.
    public static bool SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            Run($"/Delete /TN \"{TaskName}\" /F", logFailure: false);
            return !IsEnabled(); // "nie bylo czego usuwac" to tez sukces
        }

        var xmlPath = Path.Combine(Path.GetTempPath(), $"ttmon_task_{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(xmlPath, BuildTaskXml(), Encoding.Unicode);
            return Run($"/Create /TN \"{TaskName}\" /XML \"{xmlPath}\" /F", logFailure: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("AutostartManager.SetEnabled", ex);
            return false;
        }
        finally
        {
            try { File.Delete(xmlPath); } catch { /* plik tymczasowy, trudno */ }
        }
    }

    // Odswieza zadanie na biezaca sciezke .exe (po przeniesieniu programu) i
    // biezace ustawienia (stare zadania maja limit 72 h). Dwa uruchomienia
    // schtasks to nawet sekunda, wiec leci w tle, nie na watku UI.
    public static void RepairInBackground() => _ = Task.Run(() =>
    {
        if (IsEnabled()) SetEnabled(true);
    });

    internal static string BuildTaskXml()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var user = SecurityElement.Escape(identity.Name);
        var exe = SecurityElement.Escape(Environment.ProcessPath ?? Application.ExecutablePath);

        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <Delay>PT30S</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{user}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>true</StartWhenAvailable>
                <Enabled>true</Enabled>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{exe}</Command>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    private static bool Run(string arguments, bool logFailure)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("schtasks.exe", arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process == null) return false;

            // Wyjscie trzeba CZYTAC - przy przekierowaniu bez odczytu pelny bufor
            // zawiesza schtasks, a z nim nas na WaitForExit().
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(15000))
            {
                process.Kill();
                AppLog.Warn($"schtasks nie odpowiedzial w 15 s ({arguments})");
                return false;
            }

            if (process.ExitCode != 0 && logFailure)
                AppLog.Warn($"schtasks zwrocil {process.ExitCode}: {stderr.Result.Trim()} {stdout.Result.Trim()}");
            return process.ExitCode == 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("AutostartManager.Run", ex);
            return false;
        }
    }
}
