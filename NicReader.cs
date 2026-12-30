using System.Diagnostics;
using System.Net.NetworkInformation;

namespace TTMon;

// Przepustowosc kart sieciowych liczona WLASNYM kodem zamiast przez
// LibreHardwareMonitorLib. Powod: biblioteka (0.9.6, NetworkGroup.cs) nasluchuje
// zmian w sieci i przy kazdej z nich - VPN, Wi-Fi, wybudzenie komputera -
// tworzy obiekty kart na watku z puli, wolajac GetIPStatistics() BEZ zadnej
// obslugi bledow. Gdy karta zdazy w tym czasie zniknac, wyjatek leci poza nasz
// kod i .NET konczy caly proces. Nie da sie tego przechwycic z zewnatrz.
//
// Nazwy czujnikow sa takie same jak w bibliotece, wiec przypiete sensory
// dzialaja dalej. Wolane tylko spod locka w SensorReader.
public sealed class NicReader
{
    private sealed class Counters
    {
        public long Sent, Received, Tick;
    }

    private readonly Dictionary<string, Counters> _previous = new();

    public sealed record Nic(string Name, float? UploadBps, float? DownloadBps, float UploadedGb, float DownloadedGb, float? LoadPercent);

    public List<Nic> Read()
    {
        var result = new List<Nic>();
        var seen = new HashSet<string>();

        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (!IsPhysicalLike(adapter)) continue;
            try
            {
                var stats = adapter.GetIPStatistics();
                var now = Stopwatch.GetTimestamp();
                seen.Add(adapter.Id);

                float? up = null, down = null, load = null;
                if (_previous.TryGetValue(adapter.Id, out var prev))
                {
                    var seconds = Stopwatch.GetElapsedTime(prev.Tick, now).TotalSeconds;
                    // Liczniki potrafia sie wyzerowac (np. po uspieniu) - wtedy
                    // pomijamy jedna probke zamiast pokazac absurdalny skok.
                    if (seconds > 0.1 && stats.BytesSent >= prev.Sent && stats.BytesReceived >= prev.Received)
                    {
                        up = (float)((stats.BytesSent - prev.Sent) / seconds);
                        down = (float)((stats.BytesReceived - prev.Received) / seconds);
                        if (adapter.Speed > 0)
                            load = Math.Clamp((float)((up.Value + down.Value) * 8 / adapter.Speed * 100), 0f, 100f);
                    }
                }

                _previous[adapter.Id] = new Counters { Sent = stats.BytesSent, Received = stats.BytesReceived, Tick = now };
                result.Add(new Nic(adapter.Name, up, down, stats.BytesSent / 1073741824f, stats.BytesReceived / 1073741824f, load));
            }
            catch (NetworkInformationException)
            {
                // Karta zniknela miedzy wyliczeniem a odczytem - normalne przy
                // rozlaczaniu VPN/Wi-Fi, w nastepnym odczycie po prostu jej nie bedzie
            }
        }

        foreach (var gone in _previous.Keys.Where(id => !seen.Contains(id)).ToList())
            _previous.Remove(gone);

        return result.OrderBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static bool IsPhysicalLike(NetworkInterface adapter)
    {
        if (adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or NetworkInterfaceType.Unknown)
            return false;

        // Windows zglasza tez filtry sterownikow jako osobne "karty"
        // ("Ethernet-QoS Packet Scheduler-0000") - te same dane kilka razy.
        var name = adapter.Name;
        return !(name.Length > 5 && name[^5] == '-' && name[^4..].All(char.IsAsciiDigit));
    }
}
