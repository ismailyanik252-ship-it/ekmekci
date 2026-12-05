using ekmekci.Helpers;
using ekmekci.Services;
using ekmekci.Views;
using System.Globalization;

namespace ekmekci;

public partial class MainPage : ContentPage
{
    private static readonly CultureInfo TrKultur = new("tr-TR");
    private bool _gecisYapiliyor;

    public MainPage()
    {
        InitializeComponent();
        if (GuncellemeService.TestKlonuMu)
        {
            Title = "Ekmekçi TEST";
            KartTestModu.IsVisible = true;
            LblTestModu.Text = $"TEST KLONU (v{GuncellemeService.MevcutSurumAdi})  •  Kanal: {GuncellemeService.PlatformKodu}";
        }
        TarihiGuncelle();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        TarihiGuncelle();
        _gecisYapiliyor = false;
        await OturumVeArayuzuYukleAsync();
    }

    private async Task OturumVeArayuzuYukleAsync(bool esitle = true)
    {
        var ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (ayar == null || string.IsNullOrWhiteSpace(ayar.IsletmeId))
        {
            await Shell.Current.GoToAsync("//GirisPage");
            return;
        }

        bool patronMu = ayar.PatronMu;
        bool kasiyerMu = ayar.KasiyerMu;
        LblIsletmeRol.Text = patronMu
            ? $"{ayar.FirinAdi.ToUpper(TrKultur)}  •  PATRON"
            : kasiyerMu
                ? $"{ayar.FirinAdi.ToUpper(TrKultur)}  •  KASİYER ({ayar.KullaniciAdi})"
                : $"{ayar.FirinAdi.ToUpper(TrKultur)}  •  SERVİSÇİ ({ayar.KullaniciAdi})";

        // Rol bazlı ana ekran görünürlüğü
        KartAnaKasa.IsVisible = patronMu || kasiyerMu;
        KartServis.IsVisible = patronMu || !kasiyerMu;
        GridPersonelYonetim.IsVisible = patronMu;
        KartBildirimler.IsVisible = patronMu;

        BtnHizliEsitle.Text = ayar.SonEsitlemeTarihi.HasValue
            ? $"Eşitle • {ayar.SonEsitlemeTarihi:HH:mm}"
            : "Bulut Eşitle";

        if (patronMu)
            await BildirimRozetiniGuncelleAsync();

        if (!esitle)
            return;

        // Arka planda bulutla eşitle ve kod/yetki güncellemelerini çek
        var (ok, msg) = await SupabaseSyncService.Instance.EsitleAsync();
        if (!ok && msg.StartsWith("KOD_IPTAL:"))
        {
            await DisplayAlertAsync("Erişim Kesildi", "Patron servis kodunu yeniledi. Yeni kodla tekrar giriş yapın.", "Tamam");
            await DatabaseService.Instance.OturumKapatVeTemizleAsync();
            await Shell.Current.GoToAsync("//GirisPage");
            return;
        }

        if (ok)
        {
            var guncelAyar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
            if (guncelAyar?.SonEsitlemeTarihi != null)
                BtnHizliEsitle.Text = $"Eşitle • {guncelAyar.SonEsitlemeTarihi:HH:mm}";
            if (patronMu)
                await BildirimRozetiniGuncelleAsync();
        }

        // Oturum başına bir kez arka planda yeni sürüm kontrolü yap
        await SurumKontrolEtAsync();
    }

    private async Task SurumKontrolEtAsync()
    {
        var bilgi = await GuncellemeService.Instance.KontrolEtAsync(sadeceOturumdaBirKez: true);
        KartGuncelleme.IsVisible = bilgi.YeniSurumVar;
        if (!bilgi.YeniSurumVar) return;

        LblGuncellemeBaslik.Text = $"Yeni Sürüm Hazır: v{bilgi.YeniSurumAdi}";
        LblGuncellemeNot.Text = string.IsNullOrWhiteSpace(bilgi.Notlar)
            ? $"Mevcut: v{bilgi.MevcutSurumAdi} → Yeni: v{bilgi.YeniSurumAdi}"
            : bilgi.Notlar;

        if (GuncellemeService.Instance.OtomatikUyariGosterilmeliMi(bilgi))
            await GuncellemeService.Instance.GuncellemeDiyaloguGosterAsync(this, bilgi, d => MainThread.BeginInvokeOnMainThread(() => LblGuncellemeNot.Text = d));
    }

    private async void OnGuncellemeClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        var bilgi = GuncellemeService.Instance.SonBilgi ?? await GuncellemeService.Instance.KontrolEtAsync(sadeceOturumdaBirKez: false);
        if (bilgi.YeniSurumVar)
            await GuncellemeService.Instance.GuncellemeDiyaloguGosterAsync(this, bilgi, d => MainThread.BeginInvokeOnMainThread(() => LblGuncellemeNot.Text = d));
    }

    private async Task BildirimRozetiniGuncelleAsync()
    {
        int okunmamis = await DatabaseService.Instance.OkunmamisBildirimSayisiGetirAsync();
        BildirimRozet.IsVisible = okunmamis > 0;
        LblBildirimSayisi.Text = okunmamis.ToString();
        LblBildirimAlt.Text = okunmamis > 0
            ? $"{okunmamis} okunmamış geçmiş gün değişikliği"
            : "Okunmamış değişiklik bildirimi yok";
        KartBildirimler.Stroke = okunmamis > 0 ? Color.FromArgb("#C87008") : Color.FromArgb("#2A2F3A");
    }

    private async void OnHizliEsitleClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        BtnHizliEsitle.IsEnabled = false;
        BtnHizliEsitle.Text = "Eşitleniyor...";
        try
        {
            var (ok, msg) = await SupabaseSyncService.Instance.EsitleAsync();
            if (!ok && msg.StartsWith("KOD_IPTAL:"))
            {
                await DisplayAlertAsync("Erişim Kesildi", "Patron servis kodunu yeniledi. Yeni kodla tekrar giriş yapın.", "Tamam");
                await DatabaseService.Instance.OturumKapatVeTemizleAsync();
                await Shell.Current.GoToAsync("//GirisPage");
                return;
            }

            await OturumVeArayuzuYukleAsync(esitle: false);
            if (!ok)
                await DisplayAlertAsync("Eşitleme", msg, "Tamam");
        }
        finally
        {
            BtnHizliEsitle.IsEnabled = true;
        }
    }

    private void TarihiGuncelle()
        => LblTarih.Text = DateTime.Now.ToString("dd MMMM yyyy, dddd", TrKultur);

    private async Task GitAsync(object? sender, string rota)
    {
        if (_gecisYapiliyor) return;
        _gecisYapiliyor = true;

        try
        {
            await UiAnimasyon.TiklamaEfektiAsync(sender);
            await Shell.Current.GoToAsync(rota);
        }
        finally
        {
            _gecisYapiliyor = false;
        }
    }

    private async void OnKartHoverGirdi(object? sender, PointerEventArgs e)
    {
        if (sender is VisualElement kart && !_gecisYapiliyor)
            await kart.ScaleToAsync(1.012, 110, Easing.CubicOut);
    }

    private async void OnKartHoverCikti(object? sender, PointerEventArgs e)
    {
        if (sender is VisualElement kart && !_gecisYapiliyor)
            await kart.ScaleToAsync(1.0, 110, Easing.CubicOut);
    }

    private async void OnServisClicked(object? sender, EventArgs e)
        => await GitAsync(sender, nameof(ServisMenuPage));

    private async void OnAnaKasaClicked(object? sender, EventArgs e)
        => await GitAsync(sender, nameof(AnaKasaMenuPage));

    private async void OnServisciYonetimClicked(object? sender, EventArgs e)
        => await GitAsync(sender, $"{nameof(ServisciYetkiPage)}?rol=Servisci");

    private async void OnKasiyerYonetimClicked(object? sender, EventArgs e)
        => await GitAsync(sender, $"{nameof(ServisciYetkiPage)}?rol=Kasiyer");

    private async void OnBildirimlerClicked(object? sender, EventArgs e)
        => await GitAsync(sender, nameof(BildirimlerPage));

    private async void OnAyarlarClicked(object? sender, EventArgs e)
        => await GitAsync(sender, nameof(AyarlarPage));
}
