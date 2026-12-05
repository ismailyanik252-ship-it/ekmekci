using System.Text;

namespace ekmekci.Helpers;

public static class EkstrePaylasim
{
    public static async Task MetinPaylasVeyaKopyalaAsync(Page sayfa, string baslik, string metin)
    {
        if (OperatingSystem.IsWindows())
        {
            await Clipboard.Default.SetTextAsync(metin);
            await sayfa.DisplayAlertAsync("Panoya Kopyalandı", "Özet ekstre panoya kopyalandı.\n\nWhatsApp veya herhangi bir mesaj penceresine yapıştırabilirsiniz (Ctrl+V).", "Tamam");
        }
        else
        {
            try
            {
                await Share.Default.RequestAsync(new ShareTextRequest
                {
                    Title = baslik,
                    Text = metin
                });
            }
            catch
            {
                await Clipboard.Default.SetTextAsync(metin);
                await sayfa.DisplayAlertAsync("Panoya Kopyalandı", "Özet ekstre panoya kopyalandı.", "Tamam");
            }
        }
    }

    public static async Task CsvKaydetVeyaPaylasAsync(Page sayfa, string dosyaAdiKok, string csvIcerik)
    {
        string temizAd = string.Concat(dosyaAdiKok.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        string dosyaAdi = $"{temizAd}.csv";

        string hedefKlasor = FileSystem.CacheDirectory;

#if WINDOWS
        var folderPicker = new Windows.Storage.Pickers.FolderPicker
        {
            SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Desktop
        };
        folderPicker.FileTypeFilter.Add("*");

        var mauiWindow = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView as Microsoft.UI.Xaml.Window;
        if (mauiWindow != null)
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(mauiWindow);
            WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hwnd);
        }

        var folder = await folderPicker.PickSingleFolderAsync();
        if (folder == null) return;
        hedefKlasor = folder.Path;
#endif

        Directory.CreateDirectory(hedefKlasor);
        string dosyaYolu = Path.Combine(hedefKlasor, dosyaAdi);

        // UTF-8 BOM + noktalı virgül (Türkçe Excel doğrudan sütunlara ayırır ve Türkçe karakterleri bozmaz)
        await File.WriteAllTextAsync(dosyaYolu, csvIcerik, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        if (OperatingSystem.IsWindows())
        {
            await sayfa.DisplayAlertAsync("Excel (CSV) Kaydedildi", $"Ekstre seçtiğiniz klasöre kaydedildi:\n\n{dosyaYolu}", "Tamam");
        }
        else
        {
            try
            {
                await Share.Default.RequestAsync(new ShareFileRequest
                {
                    Title = dosyaAdi,
                    File = new ShareFile(dosyaYolu)
                });
            }
            catch
            {
                await sayfa.DisplayAlertAsync("CSV Hazır", $"Dosya oluşturuldu:\n{dosyaYolu}", "Tamam");
            }
        }
    }

    public static string CsvHucre(string deger)
    {
        if (string.IsNullOrEmpty(deger)) return "";
        string temiz = deger;
        // CSV Formül Enjeksiyonu koruması (=, +, @, Tab, CR; veya saf negatif sayı olmayan '-' başlangıcı)
        char ilk = temiz[0];
        bool tehlikeliEksi = ilk == '-' && !decimal.TryParse(temiz.Replace('.', ','), System.Globalization.NumberStyles.Number, new System.Globalization.CultureInfo("tr-TR"), out _);
        if (ilk is '=' or '+' or '@' or '\t' or '\r' || tehlikeliEksi)
            temiz = "'" + temiz;

        if (temiz.Contains(';') || temiz.Contains('"') || temiz.Contains('\n') || temiz.Contains('\r'))
            return $"\"{temiz.Replace("\"", "\"\"")}\"";
        return temiz;
    }
}
