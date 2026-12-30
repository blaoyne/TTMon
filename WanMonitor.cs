using System.Net.NetworkInformation;

namespace TTMon;

// Pomiar opoznienia WAN przez zwykly System.Net.NetworkInformation.Ping.
// UWAGA (wniosek z wczesniejszego projektu fhu-go): unikamy wlasnorecznego
// skladania pakietow ICMP - fabryczny Ping z .NET jest sprawdzony i stabilny.
public sealed class WanMonitor
{
    public async Task<int?> MeasureLatencyMsAsync(string host, int timeoutMs = 1500)
    {
        try
        {
            // Nowy obiekt na kazdy pomiar: jeden wspoldzielony rzuca wyjatek,
            // gdy poprzedni pomiar jeszcze trwa (np. wolny DNS), i pokazywal
            // wtedy falszywy "brak".
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, timeoutMs);
            return reply.Status == IPStatus.Success ? (int)reply.RoundtripTime : null;
        }
        catch
        {
            return null; // brak sieci / zly adres = "offline"
        }
    }
}
