using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;

namespace ekmekci.Views;

public partial class GirisPage : ContentPage
{
    private enum GirisModu { YeniFirin, Servisci, PatronGiris }
    private GirisModu _mod = GirisModu.YeniFirin;

    public GirisPage()
    {
        InitializeComponent();
        ModuGuncelle(GirisModu.YeniFirin);
    }

    private void OnModYeniFirinClicked(object? sender, EventArgs e) => ModuGuncelle(GirisModu.YeniFirin);
    private void OnModServisciClicked(object? sender, EventArgs e) => ModuGuncelle(GirisModu.Servisci);
    private void OnModPatronGirisClicked(object? sender, EventArgs e) => ModuGuncelle(GirisModu.PatronGiris);

    private void ModuGuncelle(GirisModu mod)
    {
        _mod = mod;
        PanelYeniFirin.IsVisible = mod == GirisModu.YeniFirin;
        PanelServisci.IsVisible = mod == GirisModu.Servisci;
        PanelPatronGiris.IsVisible = mod == GirisModu.PatronGiris;

        SekmeRengi(BtnModYeniFirin, mod == GirisModu.YeniFirin, "#1976D2");
        SekmeRengi(BtnModServisci, mod == GirisModu.Servisci, "#2E7D32");
        SekmeRengi(BtnModPatronGiris, mod == GirisModu.PatronGiris, "#C87008");

        BtnDevam.Text = mod switch
        {
            GirisModu.YeniFirin => "Fırını Oluştur ve Başla",
            GirisModu.Servisci => "Servis Kodu ile Bağlan",
            _ => "Patron Olarak Giriş Yap"
        };
        BtnDevam.BackgroundColor = mod switch
        {
            GirisModu.YeniFirin => Color.FromArgb("#2E7D32"),
            GirisModu.Servisci => Color.FromArgb("#1976D2"),
            _ => Color.FromArgb("#C87008")
        };

        LblDurum.IsVisible = false;
    }

    private static void SekmeRengi(Button btn, bool aktif, string aktifHex)
    {
        btn.BackgroundColor = Color.FromArgb(aktif ? aktifHex : "#222731");
        btn.TextColor = aktif ? Colors.White : Color.FromArgb("#9AA3B2");
    }

    private void DurumGoster(string mesaj, bool hataMi = true)
    {
        LblDurum.Text = mesaj;
        LblDurum.TextColor = hataMi ? Color.FromArgb("#FF8A80") : Color.FromArgb("#A5D6A7");
        LblDurum.IsVisible = true;
    }

    private async void OnDevamClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        BtnDevam.IsEnabled = false;
        LblDurum.IsVisible = false;

        try
        {
            if (_mod == GirisModu.YeniFirin)
            {
                string firinAdi = EntryFirinAdi.Text?.Trim() ?? "";
                string pin = EntryYeniPatronPin.Text?.Trim() ?? "";

                if (string.IsNullOrWhiteSpace(firinAdi))
                {
                    DurumGoster("Lütfen fırın / dükkan adını girin.");
                    return;
                }
                if (pin.Length < 4)
                {
                    DurumGoster("Patron şifresi / PIN en az 4 karakter olmalıdır.");
                    return;
                }

                string isletmeId = Guid.NewGuid().ToString("N");
                string servisKodu = DatabaseService.YeniServisKoduUret(firinAdi);
                string pinHash = DatabaseService.PinHashle(pin);

                DurumGoster("Bulutta güvenli fırın kaydı oluşturuluyor...", hataMi: false);
                var (yeniAyar, msg) = await SupabaseSyncService.Instance.YeniFirinOlusturRpcAsync(isletmeId, firinAdi, servisKodu, pinHash);
                if (yeniAyar == null)
                {
                    DurumGoster(msg);
                    return;
                }

                // Eski deneme verilerini temizle ki buluta aktarılmasın
                await DatabaseService.Instance.TumOperasyonelVerileriTemizleAsync();
                await DatabaseService.Instance.IsletmeAyarKaydetAsync(yeniAyar);

                await DisplayAlertAsync(
                    "Fırın Oluşturuldu",
                    $"'{yeniAyar.FirinAdi}' hazır!\n\nServisçilerle paylaşacağınız benzersiz kod:\n\n{yeniAyar.ServisKodu}\n\nBu kodu ve servisçi yetkilerini istediğiniz zaman Ana Kasa → Servisçi Yetkileri ekranından yönetebilirsiniz.",
                    "Başla");

                await Shell.Current.GoToAsync("//MainPage");
            }
            else if (_mod == GirisModu.Servisci)
            {
                string ad = EntryServisciAd.Text?.Trim() ?? "";
                string kod = EntryServisciKod.Text?.Trim().ToUpperInvariant() ?? "";

                if (string.IsNullOrWhiteSpace(ad))
                {
                    DurumGoster("Lütfen adınızı girin.");
                    return;
                }
                if (string.IsNullOrWhiteSpace(kod))
                {
                    DurumGoster("Lütfen patronun verdiği servis kodunu girin.");
                    return;
                }

                DurumGoster("Servis kodu doğrulanıyor...", hataMi: false);
                var (bulunan, msg) = await SupabaseSyncService.Instance.ServisciGirisRpcAsync(kod);
                if (bulunan == null)
                {
                    DurumGoster(msg);
                    return;
                }

                await DatabaseService.Instance.TumOperasyonelVerileriTemizleAsync();
                bulunan.Rol = "Servisci";
                bulunan.KullaniciAdi = ad;
                await DatabaseService.Instance.IsletmeAyarKaydetAsync(bulunan);

                DurumGoster($"'{bulunan.FirinAdi}' verileri indiriliyor...", hataMi: false);
                await SupabaseSyncService.Instance.EsitleAsync();

                await DisplayAlertAsync("Bağlandı", $"'{bulunan.FirinAdi}' fırınına Servisçi ({ad}) olarak bağlandınız.", "Başla");
                await Shell.Current.GoToAsync("//MainPage");
            }
            else
            {
                string firinAdi = EntryPatronFirinAdi.Text?.Trim() ?? "";
                string pin = EntryPatronGirisPin.Text?.Trim() ?? "";

                if (string.IsNullOrWhiteSpace(firinAdi) || string.IsNullOrWhiteSpace(pin))
                {
                    DurumGoster("Lütfen fırın adınızı ve patron şifrenizi girin.");
                    return;
                }

                DurumGoster("Patron girişi doğrulanıyor...", hataMi: false);
                var (bulunan, msg) = await SupabaseSyncService.Instance.PatronGirisRpcAsync(firinAdi, DatabaseService.PinHashle(pin));
                if (bulunan == null)
                {
                    DurumGoster(msg);
                    return;
                }

                await DatabaseService.Instance.TumOperasyonelVerileriTemizleAsync();
                await DatabaseService.Instance.IsletmeAyarKaydetAsync(bulunan);

                DurumGoster($"'{bulunan.FirinAdi}' verileri indiriliyor...", hataMi: false);
                await SupabaseSyncService.Instance.EsitleAsync();

                await DisplayAlertAsync("Hoş Geldiniz", $"'{bulunan.FirinAdi}' fırınına Patron olarak giriş yaptınız.", "Başla");
                await Shell.Current.GoToAsync("//MainPage");
            }
        }
        catch (Exception ex)
        {
            DurumGoster($"Giriş hatası: {ex.Message}");
        }
        finally
        {
            BtnDevam.IsEnabled = true;
        }
    }
}
