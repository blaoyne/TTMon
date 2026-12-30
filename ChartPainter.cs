using System.Drawing.Drawing2D;

namespace TTMon;

// Rysuje jeden wykres: linia w kolorach skali chlodno-goraco i delikatne
// wypelnienie. Wspolny dla okna glownego i mini okienka.
public static class ChartPainter
{
    // Dluzsza przerwa (uspienie, wstrzymane odczyty) = dziura w linii zamiast
    // prostej kreski udajacej dane
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(20);

    public readonly record struct Result(bool HasData, float Min, float Max, float Avg);

    public static Result Draw(Graphics g, RectangleF plot, AppModel model, string key, TimeSpan window, float lineWidth, bool area)
    {
        DrawGrid(g, plot, window);

        var samples = model.History.Samples;
        var now = DateTime.UtcNow;
        var from = now - window;

        float min = float.MaxValue, max = float.MinValue;
        double sum = 0;
        int count = 0, first = samples.Count;
        for (int i = samples.Count - 1; i >= 0 && samples[i].Timestamp >= from; i--)
        {
            first = i;
            if (!samples[i].Values.TryGetValue(key, out var v) || !float.IsFinite(v)) continue;
            min = Math.Min(min, v);
            max = Math.Max(max, v);
            sum += v;
            count++;
        }
        if (count == 0) return default;
        var result = new Result(true, min, max, (float)(sum / count));
        if (count < 2 || plot.Width < 4 || plot.Height < 4) return result;

        var (colorLow, colorHigh) = model.ColorRange(key, min, max);
        var (low, high) = PlotRange(min, max, colorHigh - colorLow);
        float Y(float v) => plot.Bottom - (v - low) / (high - low) * plot.Height;

        var runs = new List<List<PointF>>();
        DateTime previous = default;
        for (int i = first; i < samples.Count; i++)
        {
            var s = samples[i];
            if (!s.Values.TryGetValue(key, out var v) || !float.IsFinite(v)) continue;
            if (runs.Count == 0 || s.Timestamp - previous > MaxGap) runs.Add(new());
            var x = plot.Right - (float)((now - s.Timestamp) / window) * plot.Width;
            runs[^1].Add(new PointF(Math.Min(x, plot.Right), Y(v)));
            previous = s.Timestamp;
        }

        // Pedzel pionowy: kazda wysokosc ma kolor wartosci, ktora na niej lezy
        var brushRect = RectangleF.Inflate(plot, 4, 8);
        using var lineBrush = HeatBrush(brushRect, 255);
        using var fillBrush = HeatBrush(brushRect, Ui.IsDark ? 34 : 40);
        using var pen = new Pen(lineBrush, lineWidth) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };

        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var run in runs)
        {
            if (run.Count < 2) continue;
            var points = run.ToArray();
            if (area)
                g.FillPolygon(fillBrush, points.Append(new PointF(points[^1].X, plot.Bottom)).Append(new PointF(points[0].X, plot.Bottom)).ToArray());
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

    // Delikatna siatka: wysokosc podzielona na cwiartki, pionowe linie co rowny
    // odcinek czasu (30 s przy 3 min, dalej tak, by wychodzilo okolo 6 pol).
    // Rysowana takze bez danych, jako tlo wykresu.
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

        var step = Math.Max(30, Math.Round(window.TotalSeconds / 6 / 30) * 30);
        for (double t = step; t < window.TotalSeconds; t += step)
        {
            var x = (int)(plot.Right - t / window.TotalSeconds * plot.Width);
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

    // Wartosc najblizsza danej chwili (pod kursorem); null = brak danych w poblizu
    public static float? ValueAt(HistoryBuffer history, string key, DateTime when)
    {
        float? best = null;
        var bestGap = MaxGap;
        var samples = history.Samples;
        for (int i = samples.Count - 1; i >= 0; i--)
        {
            var gap = (samples[i].Timestamp - when).Duration();
            if (gap < bestGap && samples[i].Values.TryGetValue(key, out var v)) (best, bestGap) = (v, gap);
            if (samples[i].Timestamp < when - MaxGap) break;
        }
        return best;
    }
}
