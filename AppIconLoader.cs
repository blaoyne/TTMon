namespace TTMon;

// Wyciaga ikone z WLASNEGO uruchomionego .exe (ta sama co ApplicationIcon w
// .csproj) i uzywa jej jako ikony okna (lewy gorny rog paska tytulowego,
// Alt+Tab) - bez tego kazde nasze okno mialoby domyslna, generyczna ikone
// WinForms zamiast wlasnej marki.
//
// WAZNE: Load() zwraca za kazdym razem NOWA, NIEZALEZNA kopie (Icon.Clone),
// NIE ten sam obiekt. Powod - realny crash zlapany na zywo: Form.Dispose()
// w WinForms traktuje przypisana Form.Icon jako WLASNA i zwalnia jej uchwyt
// GDI przy zamknieciu okna. Jesli wiele okien (Ustawienia/Info/Sensory/
// Podglad) dzieli TEN SAM obiekt Icon, zamkniecie PIERWSZEGO z nich zwalnia
// uchwyt dla WSZYSTKICH pozostalych - kolejna proba narysowania ikony w
// innym oknie konczy sie "A generic error occurred in GDI+" (ExternalException),
// co potrafi nawet wywalic caly proces, bo standardowy dialog bledu WinForms
// SAM probuje uzyc tej samej, juz zwolnionej ikony i tez pada. Wewnetrzny
// "_master" jest wczytywany raz i NIGDY nie jest przypisywany bezposrednio
// do zadnego okna - kazde okno dostaje wlasna, samodzielnie zwalnialna kopie.
public static class AppIconLoader
{
    private static Icon? _master;
    private static bool _attempted;

    public static Icon? Load()
    {
        if (!_attempted)
        {
            _attempted = true;
            try
            {
                _master = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                // Brak - okna po prostu zostana z domyslna ikona WinForms,
                // bez wywalania appki
                _master = null;
            }
        }

        if (_master == null) return null;

        try
        {
            return (Icon)_master.Clone();
        }
        catch
        {
            return null;
        }
    }
}
