namespace TTMon;

public enum GradientPreset { Classic, Ocean, Fire, Grayscale }

// Kilka gotowych presetow gradientu (nie pelny edytor kazdego stopnia z
// osobna - to bylaby osobna, wieksza funkcja UI). CurrentPreset ustawiane raz
// przy starcie appki i po kazdym zapisie ustawien (TrayApplicationContext) -
// dzieki temu Sample(t) nie musi przyjmowac presetu jako argument, wiec
// wszystkie dotychczasowe wywolania w calym projekcie dzialaja bez zmian.
public static class GradientPalette
{
    public static GradientPreset CurrentPreset { get; set; } = GradientPreset.Classic;

    private static readonly (float Pos, Color Color)[] ClassicStops =
    {
        (0.00f, ColorTranslator.FromHtml("#3D8BDB")), // chlodny - niebieski
        (0.33f, ColorTranslator.FromHtml("#3FA86B")), // zielony
        (0.66f, ColorTranslator.FromHtml("#E0A12E")), // bursztyn
        (1.00f, ColorTranslator.FromHtml("#E0523F")), // czerwony
    };

    private static readonly (float Pos, Color Color)[] OceanStops =
    {
        (0.00f, ColorTranslator.FromHtml("#01579B")), // ciemny granat
        (0.30f, ColorTranslator.FromHtml("#0288D1")), // blekit
        (0.60f, ColorTranslator.FromHtml("#00BCD4")), // cyjan
        (0.85f, ColorTranslator.FromHtml("#26A69A")), // morski
        (1.00f, ColorTranslator.FromHtml("#F44336")), // czerwony na sam koniec (ostrzegawczy)
    };

    private static readonly (float Pos, Color Color)[] FireStops =
    {
        (0.00f, ColorTranslator.FromHtml("#FFF176")), // jasny zolty
        (0.30f, ColorTranslator.FromHtml("#FFB300")), // bursztyn
        (0.60f, ColorTranslator.FromHtml("#FB8C00")), // pomaranczowy
        (0.85f, ColorTranslator.FromHtml("#E53935")), // czerwony
        (1.00f, ColorTranslator.FromHtml("#B71C1C")), // ciemna czerwien
    };

    private static readonly (float Pos, Color Color)[] GrayscaleStops =
    {
        (0.00f, ColorTranslator.FromHtml("#B0BEC5")), // jasny szary
        (0.40f, ColorTranslator.FromHtml("#78909C")),
        (0.70f, ColorTranslator.FromHtml("#455A64")),
        (1.00f, ColorTranslator.FromHtml("#B71C1C")), // czerwony akcent na krytyczne wartosci
    };

    private static (float Pos, Color Color)[] StopsFor(GradientPreset preset) => preset switch
    {
        GradientPreset.Ocean => OceanStops,
        GradientPreset.Fire => FireStops,
        GradientPreset.Grayscale => GrayscaleStops,
        _ => ClassicStops,
    };

    // t w zakresie 0..1 - 0 = najzimniej, 1 = najgoreciej. Uzywa CurrentPreset.
    public static Color Sample(float t)
    {
        var stops = StopsFor(CurrentPreset);
        // NaN przechodzi przez Clamp bez zmian i konczy sie wyjatkiem w Color.FromArgb
        t = float.IsFinite(t) ? Math.Clamp(t, 0f, 1f) : 0f;

        for (int i = 0; i < stops.Length - 1; i++)
        {
            var (posA, colorA) = stops[i];
            var (posB, colorB) = stops[i + 1];
            if (t >= posA && t <= posB)
            {
                float span = posB - posA;
                float localT = span < 0.0001f ? 0f : (t - posA) / span;
                return Lerp(colorA, colorB, localT);
            }
        }
        return stops[^1].Color;
    }

    // Normalizuje wartosc (np. temperature albo ms) do zakresu 0..1 na podstawie
    // ustawionych przez usera progow min/max gradientu.
    public static float Normalize(float value, float min, float max)
    {
        if (max <= min) return 0f;
        return Math.Clamp((value - min) / (max - min), 0f, 1f);
    }

    private static Color Lerp(Color a, Color b, float t)
    {
        int r = (int)Math.Round(a.R + (b.R - a.R) * t);
        int g = (int)Math.Round(a.G + (b.G - a.G) * t);
        int bl = (int)Math.Round(a.B + (b.B - a.B) * t);
        return Color.FromArgb(r, g, bl);
    }
}
