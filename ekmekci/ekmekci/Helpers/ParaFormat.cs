using System.Globalization;

namespace ekmekci.Helpers;

public static class ParaFormat
{
    public static readonly CultureInfo Tr = new("tr-TR");

    public static decimal Yuvarla(decimal tutar)
        => Math.Round(tutar, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Tam sayıysa kuruşsuz ("300", "1.250"), kuruş varsa 2 hane ("300,50", "1.250,50").
    /// </summary>
    public static string Sayi(decimal tutar)
    {
        decimal y = Yuvarla(tutar);
        if (y == 0m) return "0";
        return y == Math.Truncate(y)
            ? y.ToString("N0", Tr)
            : y.ToString("N2", Tr);
    }

    public static string Tl(decimal tutar) => $"{Sayi(tutar)} ₺";

    public static string TlBitisik(decimal tutar) => $"{Sayi(tutar)}₺";

    /// <summary>
    /// Entry kutusuna doldururken kullanılacak metin (örn: 12.50 -> "12,5", 300 -> "300").
    /// </summary>
    public static string GirisMetni(decimal tutar, bool sifirBos = true)
    {
        decimal y = Yuvarla(tutar);
        if (y == 0m) return sifirBos ? string.Empty : "0";
        return y == Math.Truncate(y)
            ? y.ToString("0", CultureInfo.InvariantCulture)
            : y.ToString("0.##", Tr);
    }

    /// <summary>
    /// "12,5", "12.5", "12,50", "1.250,50" gibi tüm girdileri güvenli şekilde 2 kuruş hanesine çevirir.
    /// </summary>
    public static bool TryOku(string? metin, out decimal sonuc)
    {
        sonuc = 0m;
        if (string.IsNullOrWhiteSpace(metin)) return false;

        string s = metin.Trim()
            .Replace("₺", "")
            .Replace("TL", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" ", "");

        if (string.IsNullOrEmpty(s)) return false;

        int sonVirgul = s.LastIndexOf(',');
        int sonNokta = s.LastIndexOf('.');

        if (sonVirgul >= 0 && sonNokta >= 0)
        {
            if (sonVirgul > sonNokta)
                s = s.Replace(".", "").Replace(',', '.');
            else
                s = s.Replace(",", "");
        }
        else if (sonVirgul >= 0)
        {
            int ilkVirgul = s.IndexOf(',');
            if (ilkVirgul != sonVirgul)
                s = s[..sonVirgul].Replace(",", "") + "." + s[(sonVirgul + 1)..];
            else
                s = s.Replace(',', '.');
        }
        else if (sonNokta >= 0)
        {
            int ilkNokta = s.IndexOf('.');
            if (ilkNokta != sonNokta)
                s = s[..sonNokta].Replace(".", "") + "." + s[(sonNokta + 1)..];
        }

        if (decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal ham))
        {
            // Absürt taşma veya -0 önleme (maks 1 trilyon TL)
            if (Math.Abs(ham) > 1_000_000_000_000m)
                return false;
            sonuc = Yuvarla(ham);
            if (sonuc == 0m) sonuc = 0m; // -0.00m -> 0m
            return true;
        }
        return false;
    }

    public static decimal Oku(string? metin)
        => TryOku(metin, out decimal d) ? d : 0m;
}
