using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;

namespace ekmekci.Views;

public partial class ServisMenuPage : ContentPage
{
    private bool _gecisYapiliyor;
    private IsletmeAyar? _ayar;

    public ServisMenuPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _gecisYapiliyor = false;
        _ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        bool servisci = _ayar?.Rol == "Servisci";
        KartKontrol.Opacity = (!servisci || (_ayar?.YetkiKontrolRapor ?? true)) ? 1.0 : 0.45;
        KartMusteri.Opacity = (!servisci || (_ayar?.YetkiMusteriYonetim ?? true)) ? 1.0 : 0.45;
        KartUrun.Opacity = (!servisci || (_ayar?.YetkiUrunYonetim ?? true)) ? 1.0 : 0.45;
    }

    private async Task<bool> YetkiKontrolAsync(bool izinli, string sayfaAdi)
    {
        if (izinli) return true;
        await DisplayAlertAsync("Yetki Kapalı", $"{sayfaAdi} erişiminiz Patron tarafından kapatılmış. Ana Kasa → Servisçi Yetkileri ekranından açılabilir.", "Tamam");
        return false;
    }

    private async Task GitAsync(object? sender, Func<Task> action)
    {
        if (_gecisYapiliyor) return;
        _gecisYapiliyor = true;
        try
        {
            await UiAnimasyon.TiklamaEfektiAsync(sender);
            await action();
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

    private async void OnGunlukTabloClicked(object? sender, EventArgs e)
        => await GitAsync(sender, async () =>
        {
            var gruplar = await DatabaseService.Instance.MusteriGruplariniGetirAsync();
            if (gruplar.Count <= 1)
                await Shell.Current.GoToAsync(nameof(GunlukTabloPage));
            else
                await Shell.Current.GoToAsync(nameof(GrupSecimPage));
        });

    private async void OnKontrolClicked(object? sender, EventArgs e)
        => await GitAsync(sender, async () =>
        {
            bool izinli = _ayar?.Rol != "Servisci" || (_ayar?.YetkiKontrolRapor ?? true);
            if (await YetkiKontrolAsync(izinli, "Servis Kontrol & Raporlar"))
                await Shell.Current.GoToAsync(nameof(KontrolRaporPage));
        });

    private async void OnMusteriClicked(object? sender, EventArgs e)
        => await GitAsync(sender, async () =>
        {
            bool izinli = _ayar?.Rol != "Servisci" || (_ayar?.YetkiMusteriYonetim ?? true);
            if (await YetkiKontrolAsync(izinli, "Müşteri Yönetimi"))
                await Shell.Current.GoToAsync(nameof(MusteriYonetimPage));
        });

    private async void OnUrunClicked(object? sender, EventArgs e)
        => await GitAsync(sender, async () =>
        {
            bool izinli = _ayar?.Rol != "Servisci" || (_ayar?.YetkiUrunYonetim ?? true);
            if (await YetkiKontrolAsync(izinli, "Ürün Yönetimi"))
                await Shell.Current.GoToAsync(nameof(UrunYonetimPage));
        });
}
