using System.Globalization;
using System.Text;

namespace TTMon;

// Jedna minuta jednego czujnika. Minute = pelne minuty od 1970 (UTC).
public readonly record struct MinuteStats(int Minute, float Min, float Max, float Avg)
{
    public DateTime Time => DateTime.UnixEpoch.AddMinutes(Minute + 0.5);
}

// Historia wykresow na dysku: czujniki z gwiazdka, jedna probka na minute
// (min, maks, srednia). Jeden plik na dobe UTC w %APPDATA%\TTMon\history,
// tylko dopisywany - przerwany zapis psuje najwyzej ostatnia linie, ktora
// wczytywanie pomija. Okolo 0,3 MB na dobe przy 10 czujnikach.
//
// Format, pola rozdzielone tabulatorem:
//   K  numer  klucz czujnika          (numer obowiazuje do konca pliku)
//   M  minuta numer:min:maks:srednia  numer:min:maks:srednia ...
//
// Metody publiczne wolno wolac tylko z watku UI; sam zapis idzie w tle.
public sealed class HistoryStore
{
    public static readonly TimeSpan MemoryWindow = TimeSpan.FromDays(7);
    private const int KeepDays = 30;

    private readonly string _directory;
    private readonly Dictionary<string, List<MinuteStats>> _series = new();

    private sealed class Accumulator
    {
        public float Min = float.MaxValue, Max = float.MinValue;
        public double Sum;
        public int Count;
    }

    private readonly Dictionary<string, Accumulator> _current = new();
    private int _currentMinute = -1;

    // Stan pliku, do ktorego dopisujemy - dotyka go tylko lancuch zadan _writes
    private Task _writes = Task.CompletedTask;
    private string? _file;
    private readonly Dictionary<string, int> _fileKeys = new();

    public HistoryStore(string? directory = null) =>
        _directory = directory ?? Path.Combine(AppLog.DataDirectory, "history");

    private static int ToMinute(DateTime utc) => (int)(utc - DateTime.UnixEpoch).TotalMinutes;

    // ---- Zbieranie -----------------------------------------------------------

    public void Add(DateTime utc, IReadOnlyDictionary<string, float> values, IEnumerable<string> keys, bool save)
    {
        var minute = ToMinute(utc);
        if (minute != _currentMinute)
        {
            Flush(save);
            _currentMinute = minute;
        }

        foreach (var key in keys)
        {
            if (!values.TryGetValue(key, out var v) || !float.IsFinite(v)) continue;
            if (!_current.TryGetValue(key, out var a)) _current[key] = a = new Accumulator();
            a.Min = Math.Min(a.Min, v);
            a.Max = Math.Max(a.Max, v);
            a.Sum += v;
            a.Count++;
        }
    }

    // Zamyka biezaca minute. Wolane tez przy wyjsciu z programu.
    public void Flush(bool save)
    {
        if (_current.Count == 0) return;
        var minute = _currentMinute;
        var row = _current.Select(p => (p.Key, Stats: new MinuteStats(minute, p.Value.Min, p.Value.Max, (float)(p.Value.Sum / p.Value.Count)))).ToList();
        _current.Clear();

        var oldest = ToMinute(DateTime.UtcNow - MemoryWindow);
        foreach (var (key, stats) in row)
        {
            if (!_series.TryGetValue(key, out var list)) _series[key] = list = new();
            AddMerged(list, stats);
            // Co godzine, nie co minute: usuwanie z poczatku listy przesuwa cala reszte
            if (list[0].Minute < oldest - 60) list.RemoveRange(0, FirstFrom(list, oldest));
        }

        if (save) _writes = _writes.ContinueWith(_ => Append(minute, row), TaskScheduler.Default);
    }

    // Czeka na trwajacy zapis (wyjscie z programu, wylogowanie)
    public void Close(bool save)
    {
        Flush(save);
        _writes.Wait(TimeSpan.FromSeconds(2));
    }

    // Ta sama minuta moze przyjsc dwa razy (restart programu w jej trakcie), a
    // po cofnieciu zegara systemu nawet starsza niz ostatnia
    private static void AddMerged(List<MinuteStats> list, MinuteStats s)
    {
        if (list.Count == 0 || s.Minute > list[^1].Minute) { list.Add(s); return; }
        var i = FirstFrom(list, s.Minute);
        if (list[i].Minute == s.Minute)
            list[i] = new MinuteStats(s.Minute, Math.Min(list[i].Min, s.Min), Math.Max(list[i].Max, s.Max), (list[i].Avg + s.Avg) / 2);
        else
            list.Insert(i, s);
    }

    // Indeks pierwszej probki nie starszej niz minute (moze byc rowny Count)
    private static int FirstFrom(List<MinuteStats> list, int minute)
    {
        int lo = 0, hi = list.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (list[mid].Minute < minute) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    // ---- Odczyt --------------------------------------------------------------

    // Probki od podanej chwili, razem z biezaca, jeszcze niepelna minuta
    public IEnumerable<MinuteStats> Read(string key, DateTime fromUtc)
    {
        if (_series.TryGetValue(key, out var list))
            for (int i = FirstFrom(list, ToMinute(fromUtc)); i < list.Count; i++)
                yield return list[i];
        if (_current.TryGetValue(key, out var a))
            yield return new MinuteStats(_currentMinute, a.Min, a.Max, (float)(a.Sum / a.Count));
    }

    public float? ValueAt(string key, DateTime utc, TimeSpan tolerance)
    {
        float? best = null;
        var bestGap = tolerance;
        foreach (var s in Read(key, utc - tolerance))
        {
            var gap = (s.Time - utc).Duration();
            if (gap < bestGap) (best, bestGap) = (s.Avg, gap);
            if (s.Time > utc + tolerance) break;
        }
        return best;
    }

    // Ostatnie minuty jako zwykle probki, zeby po restarcie krotkie wykresy tez
    // nie zaczynaly sie od zera
    public IEnumerable<HistorySample> RecentAsSamples(TimeSpan window)
    {
        var from = DateTime.UtcNow - window;
        var byMinute = new SortedDictionary<int, Dictionary<string, float>>();
        foreach (var (key, list) in _series)
            for (int i = FirstFrom(list, ToMinute(from) + 1); i < list.Count; i++)
            {
                if (!byMinute.TryGetValue(list[i].Minute, out var values)) byMinute[list[i].Minute] = values = new();
                values[key] = list[i].Avg;
            }
        var now = DateTime.UtcNow;
        return byMinute
            .Select(p => new HistorySample(DateTime.UnixEpoch.AddMinutes(p.Key + 0.5), p.Value, Coarse: true))
            .Where(s => s.Timestamp < now);
    }

    // ---- Dysk ----------------------------------------------------------------

    private string FileFor(int minute) =>
        Path.Combine(_directory, DateTime.UnixEpoch.AddMinutes(minute).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".tsv");

    private void Append(int minute, List<(string Key, MinuteStats Stats)> row)
    {
        try
        {
            var file = FileFor(minute);
            if (file != _file)
            {
                Directory.CreateDirectory(_directory);
                _file = file;
                _fileKeys.Clear();
                DeleteOld();
            }

            var text = new StringBuilder();
            // Po urwanym zapisie zaczynamy od nowej linii
            if (_fileKeys.Count == 0 && File.Exists(file)) text.Append('\n');
            foreach (var (key, _) in row)
                if (!_fileKeys.ContainsKey(key))
                {
                    _fileKeys[key] = _fileKeys.Count;
                    text.Append("K\t").Append(_fileKeys[key]).Append('\t').Append(key).Append('\n');
                }
            text.Append("M\t").Append(minute);
            foreach (var (key, s) in row)
                text.Append('\t').Append(_fileKeys[key]).Append(':').Append(N(s.Min)).Append(':').Append(N(s.Max)).Append(':').Append(N(s.Avg));
            text.Append('\n');
            File.AppendAllText(file, text.ToString());
        }
        catch (Exception ex)
        {
            AppLog.Error("zapis historii wykresow", ex);
            _file = null; // nastepna proba dopisze klucze od nowa
        }

        static string N(float v) => v.ToString("G6", CultureInfo.InvariantCulture);
    }

    private void DeleteOld()
    {
        var oldest = DateTime.UtcNow.Date.AddDays(-KeepDays);
        foreach (var file in Directory.GetFiles(_directory, "*.tsv"))
            if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && day < oldest)
                File.Delete(file);
    }

    public void Load()
    {
        var now = DateTime.UtcNow;
        int from = ToMinute(now - MemoryWindow), to = ToMinute(now);
        for (var day = (now - MemoryWindow).Date; day <= now.Date; day = day.AddDays(1))
        {
            var file = FileFor(ToMinute(day));
            try
            {
                if (File.Exists(file)) LoadFile(file, from, to);
            }
            catch (Exception ex)
            {
                AppLog.Error($"wczytanie historii {Path.GetFileName(file)}", ex);
            }
        }
    }

    private void LoadFile(string file, int from, int to)
    {
        var keys = new Dictionary<int, List<MinuteStats>>();
        foreach (var line in File.ReadLines(file))
        {
            var parts = line.Split('\t');
            if (parts.Length < 3) continue;
            if (parts[0] == "K" && int.TryParse(parts[1], out var id))
            {
                if (!_series.TryGetValue(parts[2], out var list)) _series[parts[2]] = list = new();
                keys[id] = list;
            }
            else if (parts[0] == "M" && int.TryParse(parts[1], out var minute) && minute >= from && minute <= to)
            {
                for (int i = 2; i < parts.Length; i++)
                {
                    var f = parts[i].Split(':');
                    if (f.Length == 4 && int.TryParse(f[0], out var key) && keys.TryGetValue(key, out var list)
                        && P(f[1], out var min) && P(f[2], out var max) && P(f[3], out var avg))
                        AddMerged(list, new MinuteStats(minute, min, max, avg));
                }
            }
        }

        static bool P(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && float.IsFinite(v);
    }
}
