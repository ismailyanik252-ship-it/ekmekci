using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;

namespace ekmekci.Views;

public partial class ServisciYetkiPage : ContentPage
{
    private IsletmeAyar? _ayar;
    private bool _yukleniyor;

    public ServisciYetkiPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!await DatabaseService.Instance.PatronMuAsync())
        {
            await Shell.Current.GoToAsync("//MainPage");
            return;
        }
        await YukleAsync();
    }

    private async Task YukleAsync()
    {
        _yukleniyor = true;
        _ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (_ayar != null)
        {
            LblFirinAdi.Text = $"{_ayar.FirinAdi} — Servis Erişim Kodu";
            LblServisKodu.Text = _ayar.ServisKodu;
            SwYetkiMusteri.IsToggled = _ayar.YetkiMusteriYonetim;
            SwYetkiUrun.IsToggled = _ayar.YetkiUrunYonetim;
            SwYetkiKontrol.IsToggled = _ayar.YetkiKontrolRapor;
            SwYetkiGecmis.IsToggled = _ayar.YetkiGecmisDegistir;
            SwYetkiZam.IsToggled = _ayar.YetkiZamYap;
            SwYetkiFiyat.IsToggled = _ayar.YetkiFiyatDegistir;
        }

        int okunmamis = await DatabaseService.Instance.OkunmamisBildirimSayisiGetirAsync();
        LblBildirimOzet.Text = okunmamis > 0
            ? $"{okunmamis} okunmamış geçmiş gün değişikliği var"
            : "Okunmamış bildirim yok";
        LblBildirimOzet.TextColor = okunmamis > 0 ? Color.FromArgb("#FF8A80") : Color.FromArgb("#9AA3B2");
        _yukleniyor = false;
    }

    private async void OnKoduKopyalaClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        if (_ayar == null || string.IsNullOrWhiteSpace(_ayar.ServisKodu)) return;
        await Clipboard.Default.SetTextAsync(_ayar.ServisKodu);
        await DisplayAlertAsync("Kopyalandı", $"Servis kodu panoya kopyalandı: {_ayar.ServisKodu}", "Tamam");
    }

    private async void OnKoduYenileClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        if (_ayar == null) return;

        bool onay = await DisplayAlertAsync(
            "Servis Kodunu Yenile",
            "Yeni servis kodu üretildiğinde eski kodla bağlı servisçilerin bulut erişimi kesilir ve yeni kodu girmeleri gerekir.\n\nDevam etmek istiyor musunuz?",
            "Yenile",
            "İptal");
        if (!onay) return;

        _ayar.ServisKodu = DatabaseService.YeniServisKoduUret(_ayar.FirinAdi);
        await DatabaseService.Instance.IsletmeAyarKaydetAsync(_ayar);
        LblServisKodu.Text = _ayar.ServisKodu;

        var (ok, msg) = await SupabaseSyncService.Instance.PatronAyarGuncelleRpcAsync(_ayar, koduYenile: true);
        LblYetkiDurum.Text = ok ? $"Yeni kod oluşturuldu ve eski servisçi erişimi kesildi: {_ayar.ServisKodu}" : $"Yerelde güncellendi ({msg})";
        LblYetkiDurum.TextColor = ok ? Color.FromArgb("#A5D6A7") : Color.FromArgb("#FFCC80");
        LblYetkiDurum.IsVisible = true;
    }

    private async void OnYetkiDegisti(object? sender, ToggledEventArgs e)
    {
        if (_yukleniyor || _ayar == null) return;

        _ayar.YetkiMusteriYonetim = SwYetkiMusteri.IsToggled;
        _ayar.YetkiUrunYonetim = SwYetkiUrun.IsToggled;
        _ayar.YetkiKontrolRapor = SwYetkiKontrol.IsToggled;
        _ayar.YetkiGecmisDegistir = SwYetkiGecmis.IsToggled;
        _ayar.YetkiZamYap = SwYetkiZam.IsToggled;
        _ayar.YetkiFiyatDegistir = SwYetkiFiyat.IsToggled;
        await DatabaseService.Instance.IsletmeAyarKaydetAsync(_ayar);

        var (ok, msg) = await SupabaseSyncService.Instance.PatronAyarGuncelleRpcAsync(_ayar, koduYenile: false);
        LblYetkiDurum.Text = ok
            ? "Yetkiler kaydedildi ve buluta aktarıldı."
            : "Yetkiler yerelde kaydedildi (bulut bağlıysa bir sonraki eşitlemede aktarılır).";
        LblYetkiDurum.TextColor = ok ? Color.FromArgb("#A5D6A7") : Color.FromArgb("#FFCC80");
        LblYetkiDurum.IsVisible = true;
    }

    private async void OnBildirimlereGitClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        await Shell.Current.GoToAsync(nameof(BildirimlerPage));
    }
}
