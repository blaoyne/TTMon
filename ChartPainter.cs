using System.Drawing.Drawing2D;

namespace TTMon;

// Rysuje jeden wykres: siatka, wypelnienie i linia w kolorach skali
// chlodno-goraco. Wspolny dla okna glownego i mini okienka. Zakresy do 30 min
// korzystaja z pelnych probek, dluzsze z minutowych: tam linia to srednia, a
// jasniejszy pas wokol niej siega od minimum do maksimum, wiec krotkie skoki
// nie gina w usrednianiu.
public static class ChartPainter
{
    // Dluzsza przerwa (uspienie, wylaczony program) = dziura w linii zamiast
    // prostej kreski udajacej dane
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MaxMinuteGap = TimeSpan.FromMinutes(3);

    public readonly record struct Result(bool HasData, float Min, float Max, float Avg)
    {
        // Zakres osi Y, zeby okno moglo postawic kropke dokladnie na linii
        public float Low { get; init; }
        public float High { get; init; }
        public float Y(RectangleF plot, float v) => High > Low ? plot.Bottom - (v - Low) / (High - Low) * plot.Height : plot.Bottom;
    }

    private readonly record struct P(DateTime Time, float Min, float Max, float Avg, bool Coarse);

    public static bool IsLong(TimeSpan window) => window > HistoryBuffer.MaxRetention;

    public static Result Draw(Graphics g, RectangleF plot, AppModel model, string key, TimeSpan window, float lineWidth, bool area)
    {
        DrawGrid(g, plot, window);

        var now = DateTime.UtcNow;
        bool isLong = IsLong(window);
        var data = isLong ? Minutes(model, key, now - window) : Samples(model, key, now - window);
        if (data.Count == 0) return default;

        float min = float.MaxValue, max = float.MinValue;
        double sum = 0;
        foreach (var p in data)
        {
            min = Math.Min(min, p.Min);
            max = Math.Max(max, p.Max);
            sum += p.Avg;
        }
        var result = new Result(true, min, max, (float)(sum / data.Count));
        if (data.Count < 2 || plot.Width < 4 || plot.Height < 4) return result;

        var (colorLow, colorHigh) = model.ColorRange(key, min, max);
        var (low, high) = PlotRange(min, max, colorHigh - colorLow);
        result = result with { Low = low, High = high };
        float Y(float v) => plot.Bottom - (v - low) / (high - low) * plot.Height;
        float X(DateTime t) => Math.Clamp(plot.Right - (float)((now - t) / window) * plot.Width, plot.Left, plot.Right);

        // Pedzel pionowy: kazda wysokosc ma kolor wartosci, ktora na niej lezy
        var brushRect = RectangleF.Inflate(plot, 4, 8);
        using var lineBrush = HeatBrush(brushRect, 255);
        using var fillBrush = HeatBrush(brushRect, Ui.IsDark ? 34 : 40);
        using var bandBrush = HeatBrush(brushRect, 130);
        using var pen = new Pen(lineBrush, lineWidth) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };

        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var run in Runs(data, window / plot.Width, isLong))
        {
            if (run.Count < 2) continue;
            var points = run.Select(p => new PointF(X(p.Time), Y(p.Avg))).ToArray();
            if (area)
                g.FillPolygon(fillBrush, points.Append(new PointF(points[^1].X, plot.Bottom)).Append(new PointF(points[0].X, plot.Bottom)).ToArray());
            if (isLong)
                g.FillPolygon(bandBrush, run.Select(p => new PointF(X(p.Time), Y(p.Max)))
                    .Concat(run.AsEnumerable().Reverse().Select(p => new PointF(X(p.Time), Y(p.Min)))).ToArray());
            g.DrawLines(pen, points);
        }
        g.SmoothingMode = old;
        return result;

        LinearGradientBrush HeatBrush(RectangleF r, int alpha)
        {
            const int stops = 12;
            var colors = new Color[stops + 1];
            var positions = new float[stops + 1];
            for (int i = 0; i <= stops; i++)
            {
                positions[i] = i / (float)stops;
                var y = r.Top + r.Height * positions[i];
                var value = low + (plot.Bottom - y) / plot.Height * (high - low);
                colors[i] = Color.FromArgb(alpha, GradientPalette.Sample(GradientPalette.Normalize(value, colorLow, colorHigh)));
            }
            return new LinearGradientBrush(r, Color.Black, Color.White, LinearGradientMode.Vertical)
            {
                InterpolationColors = new ColorBlend { Colors = colors, Positions = positions },
                WrapMode = WrapMode.TileFlipXY,
            };
        }
    }

    private static List<P> Samples(AppModel model, string key, DateTime from)
    {
        var samples = model.History.Samples;
        int first = samples.Count;
        while (first > 0 && samples[first - 1].Timestamp >= from) first--;
        var data = new List<P>(samples.Count - first);
        for (int i = first; i < samples.Count; i++)
            if (samples[i].Values.TryGetValue(key, out var v) && float.IsFinite(v))
                data.Add(new P(samples[i].Timestamp, v, v, v, samples[i].Coarse));
        return data;
    }

    private static List<P> Minutes(AppModel model, string key, DateTime from) =>
        model.Store.Read(key, from).Select(m => new P(m.Time, m.Min, m.Max, m.Avg, true)).ToList();

    // Dzieli dane na ciagle odcinki, a przy dlugich zakresach zlewa probki
    // przypadajace na ten sam piksel (7 dni to 10 tysiecy minut na kilkuset px)
    private static List<List<P>> Runs(List<P> data, TimeSpan pixel, bool merge)
    {
        var runs = new List<List<P>>();
        int i = 0;
        P? previous = null;
        while (i < data.Count)
        {
            var p = data[i];
            var allowed = p.Coarse || previous is { Coarse: true } ? MaxMinuteGap : MaxGap;
            if (previous is not P prev || p.Time - prev.Time > allowed) runs.Add(new());

            var last = p;
            int j = i + 1;
            if (merge)
            {
                float min = p.Min, max = p.Max;
                double sum = p.Avg;
                while (j < data.Count && data[j].Time - p.Time < pixel && data[j].Time - last.Time <= MaxMinuteGap)
                {
                    last = data[j];
                    min = Math.Min(min, last.Min);
                    max = Math.Max(max, last.Max);
                    sum += last.Avg;
                    j++;
                }
                runs[^1].Add(new P(p.Time + (last.Time - p.Time) / 2, min, max, (float)(sum / (j - i)), true));
            }
            else
                runs[^1].Add(p);

            previous = last;
            i = j;
        }
        return runs;
    }

    // Podzialka czasu. Krotkie zakresy: rowny odstep wstecz od teraz, bez
    // podpisow. Dlugie: pelne godziny (co 4) albo polnoce czasu lokalnego.
    public static IEnumerable<(DateTime Utc, string Label)> Ticks(TimeSpan window)
    {
        var now = DateTime.UtcNow;
        if (!IsLong(window))
        {
            var step = Math.Max(30, Math.Round(window.TotalSeconds / 6 / 30) * 30);
            for (double t = step; t < window.TotalSeconds; t += step)
                yield return (now.AddSeconds(-t), "");
            yield break;
        }

        bool days = window > TimeSpan.FromDays(2);
        var hours = days ? 24 : 4;
        // Od polnocy, liczone w czasie lokalnym - zmiana czasu nie rozjezdza podpisow
        for (var local = (now - window).ToLocalTime().Date; ; local = local.AddHours(hours))
        {
            var utc = DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();
            if (utc >= now) yield break;
            if (utc > now - window) yield return (utc, days ? $"{local.Day}.{local.Month:00}" : $"{local.Hour}:00");
        }
    }

    // Delikatna siatka: wysokosc podzielona na cwiartki, pionowe linie wedlug
    // podzialki. Rysowana takze bez danych, jako tlo wykresu.
    private static void DrawGrid(Graphics g, RectangleF plot, TimeSpan window)
    {
        if (plot.Width < 4 || plot.Height < 4) return;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.None;
        using var pen = new Pen(Color.FromArgb(Ui.IsDark ? 190 : 210, Ui.P.Line));

        for (int i = 0; i <= 4; i++)
        {
            var y = (int)(plot.Top + plot.Height * i / 4f);
            g.DrawLine(pen, (int)plot.Left, y, (int)plot.Right, y);
        }

        var now = DateTime.UtcNow;
        foreach (var (utc, _) in Ticks(window))
        {
            var x = (int)(plot.Right - (now - utc) / window * plot.Width);
            g.DrawLine(pen, x, (int)plot.Top, x, (int)plot.Bottom);
        }
        g.SmoothingMode = old;
    }

    // Skala Y dopasowana do danych, ale nie ciasniejsza niz 15% skali kolorow -
    // inaczej drgania o pol stopnia wygladalyby jak skoki temperatury.
    private static (float Low, float High) PlotRange(float min, float max, float colorSpan)
    {
        var minSpan = Math.Max(Math.Max(colorSpan * 0.15f, 0.02f * Math.Abs(max)), 0.01f);
        if (max - min < minSpan)
        {
            var mid = (min + max) / 2;
            var low = mid - minSpan / 2;
            if (min >= 0 && low < 0) low = 0;
            (min, max) = (low, low + minSpan);
        }
        var pad = (max - min) * 0.06f;
        return (min - pad, max + pad);
    }

    // Probka najblizsza danej chwili (krotkie zakresy); null = w tym miejscu
    // wykres ma przerwe
    public static HistorySample? SampleAt(AppModel model, DateTime when)
    {
        HistorySample? best = null;
        var bestGap = MaxMinuteGap;
        var samples = model.History.Samples;
        for (int i = samples.Count - 1; i >= 0 && samples[i].Timestamp >= when - MaxMinuteGap; i--)
        {
            var gap = (samples[i].Timestamp - when).Duration();
            if (gap < bestGap && gap < (samples[i].Coarse ? MaxMinuteGap / 2 : MaxGap / 2)) (best, bestGap) = (samples[i], gap);
        }
        return best;
    }

    // Wartosc najblizsza danej chwili (pod kursorem); null = brak danych w poblizu
    public static float? ValueAt(AppModel model, string key, DateTime when, TimeSpan window)
    {
        if (IsLong(window))
            return model.Store.ValueAt(key, when, TimeSpan.FromMinutes(Math.Max(2, window.TotalMinutes / 400)));

        float? best = null;
        var bestGap = MaxMinuteGap;
        var samples = model.History.Samples;
        for (int i = samples.Count - 1; i >= 0 && samples[i].Timestamp >= when - MaxMinuteGap; i--)
        {
            var gap = (samples[i].Timestamp - when).Duration();
            if (gap < bestGap && gap < (samples[i].Coarse ? MaxMinuteGap / 2 : MaxGap) && samples[i].Values.TryGetValue(key, out var v)) (best, bestGap) = (v, gap);
        }
        return best;
    }
}
