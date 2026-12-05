using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;
using Microsoft.Maui.Controls.Shapes;

namespace ekmekci.Views;

public partial class KasaUrunYonetimPage : ContentPage
{
    private List<KasaUrunCesidi> _cesitler = new();
    private List<KasaUrun> _tumUrunler = new();
    private KasaUrun? _duzenlenenUrun;

    public KasaUrunYonetimPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (ayar == null || (!ayar.PatronMu && !(ayar.KasiyerMu && ayar.YetkiKasaUrunYonetim)))
        {
            await Shell.Current.GoToAsync("//MainPage");
            return;
        }
        await VerileriYukleAsync();
    }

    private async Task VerileriYukleAsync()
    {
        _cesitler = await DatabaseService.Instance.KasaUrunCesitleriniGetirAsync();
        _tumUrunler = await DatabaseService.Instance.KasaUrunleriniGetirAsync(sadeceAktif: false);

        int pasifSayisi = _tumUrunler.Count(u => !u.AktifMi);
        LblPasifUrunFiltre.Text = $"Pasif Ürünleri Göster ({pasifSayisi})";

        CesitListeleriniYenile();
        UrunListesiniCiz();
    }

    private void CesitListeleriniYenile()
    {
        var filtreSecenekleri = new List<string> { "Tüm Çeşitler" };
        filtreSecenekleri.AddRange(_cesitler.Select(c => c.Ad));

        string? oncekiSecim = PickerCesitFiltre.SelectedItem?.ToString();
        PickerCesitFiltre.ItemsSource = filtreSecenekleri;

        if (!string.IsNullOrEmpty(oncekiSecim) && filtreSecenekleri.Contains(oncekiSecim))
            PickerCesitFiltre.SelectedItem = oncekiSecim;
        else
            PickerCesitFiltre.SelectedIndex = 0;

        PickerUrunCesidi.ItemsSource = null;
        PickerUrunCesidi.ItemsSource = _cesitler.Select(c => c.Ad).ToList();
    }

    private void UrunListesiniCiz()
    {
        UrunListesiContainer.Children.Clear();

        bool pasifleriGoster = SwPasifUrunGoster.IsToggled;
        string seciliCesitAdi = PickerCesitFiltre.SelectedItem?.ToString() ?? "Tüm Çeşitler";
        var seciliCesit = _cesitler.FirstOrDefault(c => c.Ad == seciliCesitAdi);

        var gosterilecekler = _tumUrunler
            .Where(u => pasifleriGoster || u.AktifMi)
            .Where(u => seciliCesitAdi == "Tüm Çeşitler" || seciliCesit == null || u.CesitId == seciliCesit.Id)
            .OrderByDescending(u => u.AktifMi)
            .ThenBy(u => u.Id)
            .ToList();

        if (gosterilecekler.Count == 0)
        {
            UrunListesiContainer.Children.Add(new Label
            {
                Text = "Henüz gelen ürün eklenmedi. Açma, poğaça, simit gibi dışarıdan gelen ürünleri buradan ekleyip tedarikçilere atayabilirsiniz.",
                TextColor = Color.FromArgb("#8A94A6"),
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 24, 0, 0)
            });
            return;
        }

        foreach (var urun in gosterilecekler)
        {
            string cesitAdi = _cesitler.FirstOrDefault(c => c.Id == urun.CesitId)?.Ad ?? "Genel";

            var kart = new Border
            {
                BackgroundColor = urun.AktifMi ? Color.FromArgb("#191C22") : Color.FromArgb("#15171C"),
                Stroke = urun.AktifMi ? Color.FromArgb("#2A2F3A") : Color.FromArgb("#3D2529"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(16, 13)
            };

            var grid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 10
            };

            var bilgiStack = new VerticalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center };

            var adSatir = new HorizontalStackLayout { Spacing = 8 };
            adSatir.Children.Add(new Label
            {
                Text = urun.Ad,
                TextColor = urun.AktifMi ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#8A94A6"),
                FontSize = 16,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center
            });

            if (!urun.AktifMi)
            {
                adSatir.Children.Add(new Border
                {
                    BackgroundColor = Color.FromArgb("#3D1C22"),
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Padding = new Thickness(6, 2),
                    VerticalOptions = LayoutOptions.Center,
                    Content = new Label { Text = "PASİF", TextColor = Color.FromArgb("#F28B82"), FontSize = 10, FontAttributes = FontAttributes.Bold }
                });
            }

            bilgiStack.Children.Add(adSatir);
            bilgiStack.Children.Add(new Label
            {
                Text = cesitAdi,
                TextColor = urun.AktifMi ? Color.FromArgb("#90CAF9") : Color.FromArgb("#636B7B"),
                FontSize = 12
            });

            var tap = new TapGestureRecognizer();
            tap.Tapped += async (s, e) =>
            {
                await UiAnimasyon.TiklamaEfektiAsync(kart);
                DuzenlePopupAc(urun);
            };
            bilgiStack.GestureRecognizers.Add(tap);
            UiAnimasyon.HoverEkle(kart);

            var durumStack = new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
            durumStack.Children.Add(new Label
            {
                Text = urun.AktifMi ? "Aktif" : "Pasif",
                TextColor = urun.AktifMi ? Color.FromArgb("#81C784") : Color.FromArgb("#F28B82"),
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center
            });
            var swAktif = new Switch
            {
                IsToggled = urun.AktifMi,
                OnColor = Color.FromArgb("#2E7D32"),
                ThumbColor = Colors.White,
                VerticalOptions = LayoutOptions.Center
            };
            swAktif.Toggled += async (s, e) =>
            {
                if (e.Value == urun.AktifMi) return;
                await DatabaseService.Instance.KasaUrunAktiflikAyarlaAsync(urun.Id, e.Value);
                await VerileriYukleAsync();
            };
            durumStack.Children.Add(swAktif);

            grid.Add(bilgiStack, 0, 0);
            grid.Add(durumStack, 1, 0);

            kart.Content = grid;
            UrunListesiContainer.Children.Add(kart);
        }
    }

    private void OnCesitFiltreDegisti(object? sender, EventArgs e) => UrunListesiniCiz();
    private void OnPasifGosterToggled(object? sender, ToggledEventArgs e) => UrunListesiniCiz();

    private async void OnCesitEkleClicked(object? sender, EventArgs e)
    {
        string? yeniCesit = await DisplayPromptAsync("Yeni Ürün Çeşidi", "Çeşit adını girin (örn: Unlu Mamuller, İçecekler):", "Ekle", "İptal");
        if (string.IsNullOrWhiteSpace(yeniCesit)) return;

        string ad = yeniCesit.Trim();
        var mevcut = await DatabaseService.Instance.KasaUrunCesidiAdlaGetirAsync(ad);
        if (mevcut != null)
        {
            if (mevcut.AktifMi)
            {
                await DisplayAlertAsync("Aynı İsimde Kayıt Var", $"'{mevcut.Ad}' adında bir çeşit zaten mevcut.", "Tamam");
                return;
            }
            mevcut.AktifMi = true;
            await DatabaseService.Instance.KasaUrunCesidiKaydetAsync(mevcut);
            await VerileriYukleAsync();
            return;
        }

        await DatabaseService.Instance.KasaUrunCesidiKaydetAsync(new KasaUrunCesidi { Ad = ad });
        await VerileriYukleAsync();
    }

    private async void OnCesitSilClicked(object? sender, EventArgs e)
    {
        string? secili = PickerCesitFiltre.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(secili) || secili == "Tüm Çeşitler")
        {
            await DisplayAlertAsync("Uyarı", "Silmek için önce üstteki listeden bir çeşit seçin.", "Tamam");
            return;
        }

        var silinecek = _cesitler.FirstOrDefault(c => c.Ad == secili);
        if (silinecek == null) return;

        bool onay = await DisplayAlertAsync("Çeşidi Sil", $"'{secili}' çeşidini silmek istediğinize emin misiniz?", "Sil", "İptal");
        if (!onay) return;

        var diger = _cesitler.FirstOrDefault(c => c.Id != silinecek.Id);
        int yeniId = diger?.Id ?? 0;
        foreach (var u in _tumUrunler.Where(x => x.CesitId == silinecek.Id))
        {
            u.CesitId = yeniId;
            await DatabaseService.Instance.KasaUrunKaydetAsync(u);
        }

        await DatabaseService.Instance.KasaUrunCesidiPasifeAlAsync(silinecek.Id);
        PickerCesitFiltre.SelectedIndex = 0;
        await VerileriYukleAsync();
    }

    private void OnYeniUrunClicked(object? sender, EventArgs e)
    {
        _duzenlenenUrun = null;
        LblPopupBaslik.Text = "Yeni Gelen Ürün Ekle";
        EntryUrunAd.Text = "";
        if (_cesitler.Count > 0) PickerUrunCesidi.SelectedIndex = 0;
        AktifDurumPanel.IsVisible = false;
        PasifUrunlerPanel.IsVisible = true;
        PasifUrunleriPopupIcindeCiz();
        PopupOverlay.IsVisible = true;
    }

    private void DuzenlePopupAc(KasaUrun urun)
    {
        _duzenlenenUrun = urun;
        LblPopupBaslik.Text = "Ürünü Düzenle";
        EntryUrunAd.Text = urun.Ad;
        string cesitAdi = _cesitler.FirstOrDefault(c => c.Id == urun.CesitId)?.Ad ?? _cesitler.FirstOrDefault()?.Ad ?? "";
        PickerUrunCesidi.SelectedItem = cesitAdi;
        SwUrunAktif.IsToggled = urun.AktifMi;
        PopupAktifEtiketiniGuncelle(urun.AktifMi);
        AktifDurumPanel.IsVisible = true;
        PasifUrunlerPanel.IsVisible = false;
        PopupOverlay.IsVisible = true;
    }

    private void OnPopupAktifToggled(object? sender, ToggledEventArgs e)
        => PopupAktifEtiketiniGuncelle(e.Value);

    private void PopupAktifEtiketiniGuncelle(bool aktifMi)
    {
        LblUrunAktifDurum.Text = aktifMi ? "Durum: Aktif" : "Durum: Pasif";
        LblUrunAktifDurum.TextColor = aktifMi ? Color.FromArgb("#81C784") : Color.FromArgb("#F28B82");
    }

    private void PasifUrunleriPopupIcindeCiz()
    {
        PasifUrunlerContainer.Children.Clear();
        var pasifler = _tumUrunler.Where(u => !u.AktifMi).OrderBy(u => u.Ad).ToList();
        LblPasifUrunlerBaslik.Text = $"Pasif Ürünler ({pasifler.Count})";

        if (pasifler.Count == 0)
        {
            PasifUrunlerContainer.Children.Add(new Label { Text = "Pasif ürün bulunmuyor.", TextColor = Color.FromArgb("#6B7485"), FontSize = 12, HorizontalTextAlignment = TextAlignment.Center });
            return;
        }

        foreach (var urun in pasifler)
        {
            string cesitAdi = _cesitler.FirstOrDefault(c => c.Id == urun.CesitId)?.Ad ?? "Genel";
            var satir = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } }, ColumnSpacing = 8 };

            var adStack = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 1 };
            adStack.Children.Add(new Label { Text = urun.Ad, TextColor = Color.FromArgb("#F5F7FA"), FontSize = 13, FontAttributes = FontAttributes.Bold });
            adStack.Children.Add(new Label { Text = cesitAdi, TextColor = Color.FromArgb("#90CAF9"), FontSize = 11 });
            var tap = new TapGestureRecognizer();
            tap.Tapped += (s, e) => DuzenlePopupAc(urun);
            adStack.GestureRecognizers.Add(tap);

            var btn = new Button { Text = "Aktif Et", BackgroundColor = Color.FromArgb("#2E7D32"), TextColor = Colors.White, FontSize = 12, FontAttributes = FontAttributes.Bold, HeightRequest = 34, Padding = new Thickness(12, 0), CornerRadius = 10 };
            btn.Clicked += async (s, e) =>
            {
                await DatabaseService.Instance.KasaUrunAktiflikAyarlaAsync(urun.Id, true);
                await VerileriYukleAsync();
                PasifUrunleriPopupIcindeCiz();
            };

            satir.Add(adStack, 0, 0);
            satir.Add(btn, 1, 0);
            PasifUrunlerContainer.Children.Add(new Border { BackgroundColor = Color.FromArgb("#222731"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(12, 8), Content = satir });
        }
    }

    private void OnPopupIptalClicked(object? sender, EventArgs e) => PopupOverlay.IsVisible = false;

    private async void OnPopupKaydetClicked(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(EntryUrunAd.Text))
        {
            await DisplayAlertAsync("Eksik Bilgi", "Lütfen ürün adını girin.", "Tamam");
            return;
        }

        string ad = EntryUrunAd.Text.Trim();
        string? seciliCesitAdi = PickerUrunCesidi.SelectedItem?.ToString();
        int cesitId = _cesitler.FirstOrDefault(c => c.Ad == seciliCesitAdi)?.Id ?? _cesitler.FirstOrDefault()?.Id ?? 0;

        int haricId = _duzenlenenUrun?.Id ?? 0;
        var ayni = await DatabaseService.Instance.KasaUrunAdlaGetirAsync(ad, haricId);
        if (ayni != null)
        {
            if (ayni.AktifMi)
            {
                await DisplayAlertAsync("Aynı İsimde Ürün Var", $"'{ayni.Ad}' adında aktif bir ürün zaten kayıtlı.", "Tamam");
                return;
            }

            if (_duzenlenenUrun == null)
            {
                bool aktifEt = await DisplayAlertAsync("Pasif Kayıt Bulundu", $"'{ayni.Ad}' adında pasif bir ürün zaten var. Tekrar aktif edilsin mi?", "Tekrar Aktif Et", "İptal");
                if (!aktifEt) return;
                ayni.Ad = ad;
                ayni.CesitId = cesitId;
                ayni.AktifMi = true;
                await DatabaseService.Instance.KasaUrunKaydetAsync(ayni);
                PopupOverlay.IsVisible = false;
                await VerileriYukleAsync();
                return;
            }

            await DisplayAlertAsync("Aynı İsimde Pasif Kayıt Var", $"'{ayni.Ad}' adında pasif bir ürün kaydı zaten var.", "Tamam");
            return;
        }

        if (_duzenlenenUrun == null)
            await DatabaseService.Instance.KasaUrunKaydetAsync(new KasaUrun { Ad = ad, CesitId = cesitId, AktifMi = true });
        else
        {
            _duzenlenenUrun.Ad = ad;
            _duzenlenenUrun.CesitId = cesitId;
            _duzenlenenUrun.AktifMi = SwUrunAktif.IsToggled;
            await DatabaseService.Instance.KasaUrunKaydetAsync(_duzenlenenUrun);
        }

        PopupOverlay.IsVisible = false;
        await VerileriYukleAsync();
    }
}
