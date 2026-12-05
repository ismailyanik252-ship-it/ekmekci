using ekmekci.Helpers;
using ekmekci.Services;

namespace ekmekci.Views;

public partial class AyarlarPage : ContentPage
{
    public AyarlarPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await BilgileriYenileAsync();
    }

    private async Task BilgileriYenileAsync()
    {
        var bilgi = await DatabaseService.Instance.VeritabaniBilgiGetirAsync();
        LblDbBoyut.Text = BoyutFormatla(bilgi.BoyutByte);
        LblMusteriUrun.Text = $"{bilgi.AktifMusteri} / {bilgi.AktifUrun}";
        LblSatisKaydi.Text = $"{bilgi.SatisKaydi:N0} / {bilgi.TahsilatKaydi:N0}";
        LblTedarikciUrun.Text = $"{bilgi.AktifTedarikci} / {bilgi.AktifKasaUrun}";
        LblGelenKaydi.Text = $"{bilgi.GelenKaydi:N0} kayıt";
        LblTahsilatKaydi.Text = $"{bilgi.KasaIslemKaydi:N0} işlem";
        LblDbYolu.Text = $"Konum: {DatabaseService.Instance.DbPath}";
        LblMevcutSurum.Text = GuncellemeService.TestKlonuMu
            ? $"Mevcut sürüm: v{GuncellemeService.MevcutSurumAdi} (Build {GuncellemeService.MevcutSurumKodu}) • TEST KLONU ({GuncellemeService.PlatformKodu})"
            : $"Mevcut sürüm: v{GuncellemeService.MevcutSurumAdi} (Build {GuncellemeService.MevcutSurumKodu})";

        var ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (ayar != null)
        {
            bool patronMu = ayar.Rol == "Patron";
            KartDbDurumu.IsVisible = patronMu;
            KartYedekleme.IsVisible = patronMu;
            KartBakim.IsVisible = patronMu;

            LblOturumBilgi.Text = patronMu
                ? $"{ayar.FirinAdi} • Patron"
                : ayar.KasiyerMu
                    ? $"{ayar.FirinAdi} • Kasiyer ({ayar.KullaniciAdi})"
                    : $"{ayar.FirinAdi} • Servisçi ({ayar.KullaniciAdi})";

            if (ayar.SonEsitlemeTarihi.HasValue)
            {
                LblBulutDurum.Text = $"Son eşitleme: {ayar.SonEsitlemeTarihi:dd.MM.yyyy HH:mm}";
                LblBulutDurum.TextColor = Color.FromArgb("#A5D6A7");
                LblBulutDurum.IsVisible = true;
            }
        }
    }

    private static string BoyutFormatla(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }

    private void DurumGoster(string mesaj, bool hataMi = false)
    {
        LblSonIslemDurumu.Text = mesaj;
        LblSonIslemDurumu.TextColor = hataMi ? Color.FromArgb("#FF8A80") : Color.FromArgb("#A5D6A7");
        LblSonIslemDurumu.IsVisible = true;
    }

    private async void OnYedekAlClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        BtnYedekAl.IsEnabled = false;
        try
        {
            string? secilenKlasor = null;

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
            if (folder == null) return; // Kullanıcı klasör seçimini iptal etti
            secilenKlasor = folder.Path;
#endif

            string zipYolu = await DatabaseService.Instance.YedekAlZipAsync(secilenKlasor);
            long zipBoyut = File.Exists(zipYolu) ? new FileInfo(zipYolu).Length : 0;

            DurumGoster($"Yedek oluşturuldu ({BoyutFormatla(zipBoyut)}):\n{zipYolu}");

            if (OperatingSystem.IsWindows())
            {
                await DisplayAlertAsync("Yedek Alındı", $"ZIP yedeği seçtiğiniz klasöre kaydedildi ({BoyutFormatla(zipBoyut)}):\n\n{zipYolu}", "Tamam");
            }
            else
            {
                try
                {
                    await Share.Default.RequestAsync(new ShareFileRequest
                    {
                        Title = "Ekmekçi Veritabanı Yedeği",
                        File = new ShareFile(zipYolu)
                    });
                }
                catch
                {
                    await DisplayAlertAsync("Yedek Hazır", $"ZIP yedeği oluşturuldu:\n{zipYolu}", "Tamam");
                }
            }
        }
        catch (Exception ex)
        {
            DurumGoster($"Yedek alma hatası: {ex.Message}", hataMi: true);
            await DisplayAlertAsync("Hata", $"Yedek alınırken hata oluştu:\n{ex.Message}", "Tamam");
        }
        finally
        {
            BtnYedekAl.IsEnabled = true;
        }
    }

    private async void OnGeriYukleClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        bool onay = await DisplayAlertAsync(
            "Yedekten Geri Yükle",
            "Seçeceğiniz yedek dosyası mevcut verilerin üzerine yazılacaktır. Devam etmeden önce güncel yedek almanız önerilir.\n\nDevam etmek istiyor musunuz?",
            "Dosya Seç",
            "İptal");

        if (!onay) return;

        BtnGeriYukle.IsEnabled = false;
        try
        {
            var dosyaTipleri = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
            {
                { DevicePlatform.WinUI, new[] { ".zip", ".db" } },
                { DevicePlatform.Android, new[] { "application/zip", "application/octet-stream", "*/*" } },
                { DevicePlatform.iOS, new[] { "public.zip-archive", "public.data" } },
                { DevicePlatform.MacCatalyst, new[] { "public.zip-archive", "public.data" } }
            });

            var secilen = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Yedek dosyasını seçin (.zip veya .db)",
                FileTypes = dosyaTipleri
            });

            if (secilen == null) return;

            string uzanti = Path.GetExtension(secilen.FileName);
            if (string.IsNullOrWhiteSpace(uzanti))
                uzanti = ".zip";

            string geciciDosya = Path.Combine(FileSystem.CacheDirectory, $"geri_yukle_{Guid.NewGuid():N}{uzanti}");
            try
            {
                await using (var kaynakAkis = await secilen.OpenReadAsync())
                await using (var hedefAkis = File.Create(geciciDosya))
                {
                    await kaynakAkis.CopyToAsync(hedefAkis);
                }

                await DatabaseService.Instance.YedekGeriYukleAsync(geciciDosya);
            }
            finally
            {
                if (File.Exists(geciciDosya))
                {
                    try { File.Delete(geciciDosya); } catch { }
                }
            }

            await BilgileriYenileAsync();

            DurumGoster($"Yedek başarıyla geri yüklendi: {secilen.FileName}");
            await DisplayAlertAsync("Başarılı", "Veritabanı yedekten başarıyla geri yüklendi.", "Tamam");
        }
        catch (Exception ex)
        {
            DurumGoster($"Geri yükleme hatası: {ex.Message}", hataMi: true);
            await DisplayAlertAsync("Hata", $"Yedek geri yüklenemedi:\n{ex.Message}", "Tamam");
        }
        finally
        {
            BtnGeriYukle.IsEnabled = true;
        }
    }

    private async void OnSikistirClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        BtnSikistir.IsEnabled = false;
        try
        {
            var once = await DatabaseService.Instance.VeritabaniBilgiGetirAsync();
            await DatabaseService.Instance.VeritabaniSikistirAsync();
            var sonra = await DatabaseService.Instance.VeritabaniBilgiGetirAsync();

            await BilgileriYenileAsync();
            string ozet = $"Sıkıştırma tamamlandı: {BoyutFormatla(once.BoyutByte)} → {BoyutFormatla(sonra.BoyutByte)}";
            DurumGoster(ozet);
            await DisplayAlertAsync("Bakım Tamamlandı", ozet, "Tamam");
        }
        catch (Exception ex)
        {
            DurumGoster($"Sıkıştırma hatası: {ex.Message}", hataMi: true);
            await DisplayAlertAsync("Hata", $"Sıkıştırma sırasında hata oluştu:\n{ex.Message}", "Tamam");
        }
        finally
        {
            BtnSikistir.IsEnabled = true;
        }
    }

    private async void OnSimdiEsitleClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        BtnSimdiEsitle.IsEnabled = false;
        try
        {
            var (ok, msg) = await SupabaseSyncService.Instance.EsitleAsync();
            LblBulutDurum.Text = msg;
            LblBulutDurum.TextColor = ok ? Color.FromArgb("#A5D6A7") : Color.FromArgb("#FF8A80");
            LblBulutDurum.IsVisible = true;
            await BilgileriYenileAsync();
            if (!ok)
                await DisplayAlertAsync("Eşitleme", msg, "Tamam");
        }
        finally
        {
            BtnSimdiEsitle.IsEnabled = true;
        }
    }

    private async void OnGuncellemeKontrolClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        BtnGuncellemeKontrol.IsEnabled = false;
        BtnGuncellemeKontrol.Text = "Kontrol ediliyor...";
        try
        {
            var bilgi = await GuncellemeService.Instance.KontrolEtAsync(sadeceOturumdaBirKez: false);
            if (!string.IsNullOrWhiteSpace(bilgi.HataMesaji))
            {
                LblSurumDurum.Text = bilgi.HataMesaji;
                LblSurumDurum.TextColor = Color.FromArgb("#FF8A80");
                LblSurumDurum.IsVisible = true;
                return;
            }

            if (bilgi.YeniSurumVar)
            {
                LblSurumDurum.Text = $"Yeni sürüm mevcut: v{bilgi.YeniSurumAdi} (Build {bilgi.YeniSurumKodu})";
                LblSurumDurum.TextColor = Color.FromArgb("#FFCC80");
                LblSurumDurum.IsVisible = true;
                await GuncellemeService.Instance.GuncellemeDiyaloguGosterAsync(this, bilgi, d => MainThread.BeginInvokeOnMainThread(() => LblSurumDurum.Text = d));
            }
            else
            {
                LblSurumDurum.Text = $"Uygulamanız güncel (v{bilgi.MevcutSurumAdi} • Build {bilgi.MevcutSurumKodu}).";
                LblSurumDurum.TextColor = Color.FromArgb("#A5D6A7");
                LblSurumDurum.IsVisible = true;
            }
        }
        finally
        {
            BtnGuncellemeKontrol.Text = "Güncellemeleri Denetle";
            BtnGuncellemeKontrol.IsEnabled = true;
        }
    }

    private async void OnOturumKapatClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        bool onay = await DisplayAlertAsync(
            "Oturumu Kapat",
            "Bu cihazdaki oturum kapatılacak ve yeni giriş ekranı açılacaktır. Devam etmek istiyor musunuz?",
            "Çıkış Yap",
            "İptal");
        if (!onay) return;

        var mevcutAyar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        await SupabaseSyncService.Instance.PersonelCikisRpcAsync(mevcutAyar);
        await DatabaseService.Instance.OturumKapatVeTemizleAsync();
        await Shell.Current.GoToAsync("//GirisPage");
    }
}
