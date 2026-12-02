using ekmekci.Views;

namespace ekmekci;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // Sayfalar arası geçiş rotaları
        Routing.RegisterRoute(nameof(ServisMenuPage), typeof(ServisMenuPage));
        Routing.RegisterRoute(nameof(AnaKasaMenuPage), typeof(AnaKasaMenuPage));
        Routing.RegisterRoute(nameof(GrupSecimPage), typeof(GrupSecimPage));
        Routing.RegisterRoute(nameof(GunlukTabloPage), typeof(GunlukTabloPage));
        Routing.RegisterRoute(nameof(AnaKasaPage), typeof(AnaKasaPage));
        Routing.RegisterRoute(nameof(KasaKontrolPage), typeof(KasaKontrolPage));
        Routing.RegisterRoute(nameof(KasaUrunYonetimPage), typeof(KasaUrunYonetimPage));
        Routing.RegisterRoute(nameof(TedarikciYonetimPage), typeof(TedarikciYonetimPage));
        Routing.RegisterRoute(nameof(KontrolRaporPage), typeof(KontrolRaporPage));
        Routing.RegisterRoute(nameof(MusteriYonetimPage), typeof(MusteriYonetimPage));
        Routing.RegisterRoute(nameof(UrunYonetimPage), typeof(UrunYonetimPage));
        Routing.RegisterRoute(nameof(AyarlarPage), typeof(AyarlarPage));
        Routing.RegisterRoute(nameof(GirisPage), typeof(GirisPage));
        Routing.RegisterRoute(nameof(ServisciYetkiPage), typeof(ServisciYetkiPage));
        Routing.RegisterRoute(nameof(BildirimlerPage), typeof(BildirimlerPage));
    }
}