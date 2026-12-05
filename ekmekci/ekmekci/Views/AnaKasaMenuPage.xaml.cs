using ekmekci.Helpers;
using ekmekci.Services;

namespace ekmekci.Views;

public partial class AnaKasaMenuPage : ContentPage
{
    private bool _gecisYapiliyor;

    public AnaKasaMenuPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _gecisYapiliyor = false;
        var ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (ayar == null || (!ayar.PatronMu && !ayar.KasiyerMu))
        {
            await Shell.Current.GoToAsync("//MainPage");
            return;
        }

        bool patronMu = ayar.PatronMu;
        KartGunlukKasa.IsVisible = patronMu || ayar.YetkiTezgahGelir;
        KartGelenUrun.IsVisible = patronMu || ayar.YetkiGelenUrun || ayar.YetkiTedarikciOdeme;
        KartCalisanlar.IsVisible = patronMu || ayar.YetkiCalisan;
        KartGiderler.IsVisible = patronMu || ayar.YetkiGider;
        KartVeresiye.IsVisible = patronMu || ayar.YetkiVeresiye;
        KartKasaKontrol.IsVisible = patronMu || ayar.YetkiKasaKontrol;
        KartTedarikciYonetim.IsVisible = patronMu || ayar.YetkiTedarikciYonetim || ayar.YetkiTedarikciFiyat;
        KartKasaUrun.IsVisible = patronMu || ayar.YetkiKasaUrunYonetim;
        LblYonetimBaslik.IsVisible = KartTedarikciYonetim.IsVisible || KartKasaUrun.IsVisible;
    }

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
        if (sender is VisualElement v && !_gecisYapiliyor)
            await v.ScaleToAsync(1.012, 100, Easing.CubicOut);
    }

    private async void OnKartHoverCikti(object? sender, PointerEventArgs e)
    {
        if (sender is VisualElement v && !_gecisYapiliyor)
            await v.ScaleToAsync(1.0, 100, Easing.CubicOut);
    }

    private async void OnGunlukKasaClicked(object? sender, EventArgs e)
        => await GitAsync(sender, $"{nameof(AnaKasaPage)}?sekme=kasa");

    private async void OnGelenUrunClicked(object? sender, EventArgs e)
        => await GitAsync(sender, $"{nameof(AnaKasaPage)}?sekme=gelen");

    private async void OnCalisanlarClicked(object? sender, EventArgs e)
        => await GitAsync(sender, $"{nameof(AnaKasaPage)}?sekme=calisan");

    private async void OnGiderlerClicked(object? sender, EventArgs e)
        => await GitAsync(sender, $"{nameof(AnaKasaPage)}?sekme=gider");

    private async void OnVeresiyeClicked(object? sender, EventArgs e)
        => await GitAsync(sender, $"{nameof(AnaKasaPage)}?sekme=veresiye");

    private async void OnKasaKontrolClicked(object? sender, EventArgs e)
        => await GitAsync(sender, nameof(KasaKontrolPage));

    private async void OnTedarikciYonetimClicked(object? sender, EventArgs e)
        => await GitAsync(sender, nameof(TedarikciYonetimPage));

    private async void OnKasaUrunYonetimClicked(object? sender, EventArgs e)
        => await GitAsync(sender, nameof(KasaUrunYonetimPage));

    private async void OnServisciYetkiClicked(object? sender, EventArgs e)
        => await GitAsync(sender, nameof(ServisciYetkiPage));
}
