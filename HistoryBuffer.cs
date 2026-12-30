namespace TTMon;

// Jedna probka: wartosci wszystkich czujnikow (klucz -> wartosc), razem z WAN
// pod kluczem AppModel.WanKey. Coarse = srednia z minuty odtworzona z dysku po
// restarcie, a nie pojedynczy odczyt.
public sealed record HistorySample(DateTime Timestamp, IReadOnlyDictionary<string, float> Values, bool Coarse = false);

public readonly record struct SensorStats(float Min, float Max, float Avg);

// Probki z ostatnich 30 min (staly czas, nie stala liczba - dziala niezaleznie
// od RefreshIntervalMs). Dziala wylacznie na watku UI, wiec bez blokad.
public sealed class HistoryBuffer
{
    public static readonly TimeSpan MaxRetention = TimeSpan.FromMinutes(30);

    private readonly List<HistorySample> _samples = new();
    private Dictionary<string, SensorStats>? _stats;

    public IReadOnlyList<HistorySample> Samples => _samples;

    public void Add(HistorySample sample)
    {
        _samples.Add(sample);
        var cutoff = DateTime.UtcNow - MaxRetention;
        int old = 0;
        while (old < _samples.Count && _samples[old].Timestamp < cutoff) old++;
        _samples.RemoveRange(0, old);
        _stats = null;
    }

    // Min/maks/srednia wszystkich czujnikow z calej historii, liczone jednym
    // przebiegiem i tylko raz na nowa probke (poprzednio: osobny przebieg na
    // kazdy wiersz listy, co sekunde).
    public IReadOnlyDictionary<string, SensorStats> Stats
    {
        get
        {
            if (_stats != null) return _stats;
            var acc = new Dictionary<string, (float Min, float Max, double Sum, int Count)>();
            foreach (var sample in _samples)
                foreach (var (key, v) in sample.Values)
                    acc[key] = acc.TryGetValue(key, out var a)
                        ? (Math.Min(a.Min, v), Math.Max(a.Max, v), a.Sum + v, a.Count + 1)
                        : (v, v, v, 1);
            return _stats = acc.ToDictionary(p => p.Key, p => new SensorStats(p.Value.Min, p.Value.Max, (float)(p.Value.Sum / p.Value.Count)));
        }
    }
}
