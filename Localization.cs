namespace TTMon;

public static class Localization
{
    public static AppLanguage CurrentLanguage { get; set; } = AppLanguage.PL;

    // Oba teksty stoja obok siebie w miejscu uzycia, wiec nie da sie dodac
    // jednego jezyka i zapomniec o drugim
    public static string Tr(string pl, string en) => CurrentLanguage == AppLanguage.PL ? pl : en;
}
