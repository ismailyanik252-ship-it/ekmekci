using System.Globalization;
using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;
using Microsoft.Maui.Controls.Shapes;

namespace ekmekci.Views;

public partial class MusteriYonetimPage : ContentPage
{
    private List<MusteriGrubu> _gruplar = new();
    private List<Urun> _tumUrunler = new();
    private List<Musteri> _tumMusteriler = new();
    private List<Musteri> _musteriler = new(); // Sadece aktifler (Toplu Zam ve aktif sıralama için)
    private Dictionary<int, List<MusteriUrunAyar>> _musteriAyarlari = new();
    private List<MusteriFiyatGecmisi> _fiyatGecmisi = new();
    private IsletmeAyar? _isletmeAyar;

    private Musteri? _duzenlenenMusteri;
    private readonly Dictionary<int, (Switch AktifSw, CheckBox IadeCb, Entry FiyatEntry)> _popupUrunKontrolleri = new();

    // Tarihli Zam (Yeni Fiyat) popup durumu
    private readonly HashSet<int> _zamSeciliMusteriIdleri = new();
    private readonly Dictionary<int, string> _zamYeniFiyatMetinleri = new();
    private readonly Dictionary<int, (CheckBox Cb, Entry FiyatEntry)> _zamSatirKontrolleri = new();
    private bool _zamListesiCiziliyor;

    public MusteriYonetimPage()
    {
        InitializeComponent();
    }

    private bool MusteriYonetimYetkili => _isletmeAyar?.Rol != "Servisci" || (_isletmeAyar?.YetkiMusteriYonetim ?? true);

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isletmeAyar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (!MusteriYonetimYetkili)
        {
            await DisplayAlertAsync("Yetki Kapalı", "Müşteri Yönetimi erişiminiz Patron tarafından kapatılmış.", "Tamam");
            await Shell.Current.GoToAsync("..");
            return;
        }
        await VerileriYukleAsync();
    }

    private async Task VerileriYukleAsync()
    {
        _gruplar = await DatabaseService.Instance.MusteriGruplariniGetirAsync();
        _tumUrunler = await DatabaseService.Instance.UrunleriGetirAsync(sadeceAktif: true);
        _tumMusteriler = await DatabaseService.Instance.MusterileriGetirAsync(sadeceAktif: false);
        _musteriler = _tumMusteriler.Where(m => m.AktifMi).ToList();

        int pasifSayisi = _tumMusteriler.Count(m => !m.AktifMi);
        LblPasifMusteriFiltre.Text = $"Pasif Müşterileri Göster ({pasifSayisi})";

        _musteriAyarlari.Clear();
        foreach (var m in _tumMusteriler)
        {
            var ayarlar = await DatabaseService.Instance.MusteriUrunAyarlariniGetirAsync(m.Id);
            _musteriAyarlari[m.Id] = ayarlar;
        }
        _fiyatGecmisi = await DatabaseService.Instance.TumMusteriFiyatGecmisiniGetirAsync();
        _isletmeAyar = await DatabaseService.Instance.IsletmeAyarGetirAsync();

        GrupListeleriniYenile();
        MusteriListesiniCiz();
    }

    private void GrupListeleriniYenile()
    {
        var filtreSecenekleri = new List<string> { "Tüm Gruplar" };
        filtreSecenekleri.AddRange(_gruplar.Select(g => g.Ad));

        string? oncekiSecim = PickerGrupFiltre.SelectedItem?.ToString();
        PickerGrupFiltre.ItemsSource = filtreSecenekleri;

        if (!string.IsNullOrEmpty(oncekiSecim) && filtreSecenekleri.Contains(oncekiSecim))
            PickerGrupFiltre.SelectedItem = oncekiSecim;
        else
            PickerGrupFiltre.SelectedIndex = 0;

        PickerMusteriGrubu.ItemsSource = null;
        PickerMusteriGrubu.ItemsSource = _gruplar.Select(g => g.Ad).ToList();
    }

    private void MusteriListesiniCiz()
    {
        MusteriListesiContainer.Children.Clear();

        bool pasifleriGoster = SwPasifMusteriGoster.IsToggled;
        string seciliGrupAdi = PickerGrupFiltre.SelectedItem?.ToString() ?? "Tüm Gruplar";
        var seciliGrup = _gruplar.FirstOrDefault(g => g.Ad == seciliGrupAdi);
        string arama = EntryMusteriAra?.Text?.Trim() ?? "";

        var kaynakListe = pasifleriGoster ? _tumMusteriler : _musteriler;
        var gosterilecekler = (seciliGrupAdi == "Tüm Gruplar" || seciliGrup == null
                ? kaynakListe
                : kaynakListe.Where(m => m.GrupId == seciliGrup.Id))
            .Where(m => string.IsNullOrWhiteSpace(arama) || m.Ad.Contains(arama, StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(m => m.AktifMi)
            .ThenBy(m => m.SiraNo)
            .ThenBy(m => m.Id)
            .ToList();

        var aktifGorunurler = gosterilecekler.Where(m => m.AktifMi).ToList();

        if (gosterilecekler.Count == 0)
        {
            MusteriListesiContainer.Children.Add(new Label
            {
                Text = "Listelenecek müşteri yok. Alttaki '+ Yeni Müşteri' butonunu kullanabilirsiniz.",
                TextColor = Color.FromArgb("#888888"),
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 24, 0, 0)
            });
            return;
        }

        for (int i = 0; i < gosterilecekler.Count; i++)
        {
            var musteri = gosterilecekler[i];
            int aktifIndex = aktifGorunurler.FindIndex(x => x.Id == musteri.Id);
            string grupAdi = _gruplar.FirstOrDefault(g => g.Id == musteri.GrupId)?.Ad ?? "Grupsuz";

            string bugunIso = DateTime.Today.ToString("yyyy-MM-dd");
            var ayarlar = _musteriAyarlari.TryGetValue(musteri.Id, out var a) ? a : new List<MusteriUrunAyar>();
            var aktifUrunMetinleri = ayarlar
                .Where(u => u.AktifMi)
                .Select(u =>
                {
                    string uAd = _tumUrunler.FirstOrDefault(x => x.Id == u.UrunId)?.Ad ?? "Ürün";
                    decimal bugunFiyat = DatabaseService.GecerliFiyatBul(_fiyatGecmisi, musteri.Id, u.UrunId, bugunIso, u.OzelFiyat);
                    var gelecek = DatabaseService.GelecekMusteriZamiBul(_fiyatGecmisi, musteri.Id, u.UrunId, bugunIso);
                    string gelecekEk = gelecek != null && DateTime.TryParseExact(gelecek.BaslangicTarihi, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var gTarih)
                        ? $" [{gTarih:dd.MM}→{gelecek.Fiyat:0.##}₺]"
                        : "";
                    return $"{uAd}: {bugunFiyat:0.##}₺{(u.IadeAlinirMi ? " (İadeli)" : "")}{gelecekEk}";
                });

            string urunOzeti = aktifUrunMetinleri.Any() ? string.Join("  •  ", aktifUrunMetinleri) : "Aktif ürün yok";

            var kart = new Border
            {
                BackgroundColor = musteri.AktifMi ? Color.FromArgb("#191C22") : Color.FromArgb("#15171C"),
                Stroke = musteri.AktifMi ? Color.FromArgb("#2A2F3A") : Color.FromArgb("#3D2529"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(16, 13)
            };

            var anaGrid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 8
            };

            // Sol taraf: Müşteri bilgileri (tıklayınca düzenleme açılır)
            var bilgiStack = new VerticalStackLayout { Spacing = 5, VerticalOptions = LayoutOptions.Center };

            var ustSatir = new HorizontalStackLayout { Spacing = 8 };
            ustSatir.Children.Add(new Label
            {
                Text = musteri.Ad,
                TextColor = musteri.AktifMi ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#8A94A6"),
                FontSize = 16,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center
            });
            ustSatir.Children.Add(new Label
            {
                Text = $"({grupAdi})",
                TextColor = musteri.AktifMi ? Color.FromArgb("#90CAF9") : Color.FromArgb("#636B7B"),
                FontSize = 12,
                VerticalOptions = LayoutOptions.Center
            });

            if (!musteri.AktifMi)
            {
                ustSatir.Children.Add(new Border
                {
                    BackgroundColor = Color.FromArgb("#3D1C22"),
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Padding = new Thickness(6, 2),
                    VerticalOptions = LayoutOptions.Center,
                    Content = new Label
                    {
                        Text = "PASİF",
                        TextColor = Color.FromArgb("#F28B82"),
                        FontSize = 10,
                        FontAttributes = FontAttributes.Bold
                    }
                });
            }

            bilgiStack.Children.Add(ustSatir);
            bilgiStack.Children.Add(new Label
            {
                Text = urunOzeti,
                TextColor = musteri.AktifMi ? Color.FromArgb("#81C784") : Color.FromArgb("#636B7B"),
                FontSize = 12
            });

            var tap = new TapGestureRecognizer();
            tap.Tapped += async (s, e) =>
            {
                await UiAnimasyon.TiklamaEfektiAsync(kart);
                DuzenlePopupAc(musteri);
            };
            bilgiStack.GestureRecognizers.Add(tap);
            UiAnimasyon.HoverEkle(kart);

            bool musteriYetkili = MusteriYonetimYetkili;

            // Orta: Elle Aktif / Pasif anahtarı
            var swAktif = new Switch
            {
                IsToggled = musteri.AktifMi,
                OnColor = Color.FromArgb("#2E7D32"),
                ThumbColor = Colors.White,
                VerticalOptions = LayoutOptions.Center,
                IsEnabled = musteriYetkili
            };
            swAktif.Toggled += async (s, e) =>
            {
                if (!musteriYetkili || e.Value == musteri.AktifMi) return;
                await DatabaseService.Instance.MusteriAktiflikAyarlaAsync(musteri.Id, e.Value);
                await VerileriYukleAsync();
            };

            // Sağ taraf: Yukarı / Aşağı taşıma butonları (sadece aktif müşteriler için)
            var siraStack = new VerticalStackLayout
            {
                Spacing = 4,
                VerticalOptions = LayoutOptions.Center,
                IsVisible = musteri.AktifMi
            };

            var btnYukari = new Button
            {
                Text = "▲",
                FontSize = 11,
                WidthRequest = 34,
                HeightRequest = 28,
                MinimumWidthRequest = 34,
                MinimumHeightRequest = 28,
                Padding = 0,
                CornerRadius = 8,
                BackgroundColor = aktifIndex > 0 ? Color.FromArgb("#222731") : Color.FromArgb("#15181E"),
                TextColor = aktifIndex > 0 ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#454D5C"),
                IsEnabled = aktifIndex > 0
            };
            btnYukari.Clicked += async (s, e) => await MusteriSirasiDegistirAsync(aktifGorunurler, aktifIndex, aktifIndex - 1);

            var btnAsagi = new Button
            {
                Text = "▼",
                FontSize = 11,
                WidthRequest = 34,
                HeightRequest = 28,
                MinimumWidthRequest = 34,
                MinimumHeightRequest = 28,
                Padding = 0,
                CornerRadius = 8,
                BackgroundColor = aktifIndex >= 0 && aktifIndex < aktifGorunurler.Count - 1 ? Color.FromArgb("#222731") : Color.FromArgb("#15181E"),
                TextColor = aktifIndex >= 0 && aktifIndex < aktifGorunurler.Count - 1 ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#454D5C"),
                IsEnabled = aktifIndex >= 0 && aktifIndex < aktifGorunurler.Count - 1
            };
            btnAsagi.Clicked += async (s, e) => await MusteriSirasiDegistirAsync(aktifGorunurler, aktifIndex, aktifIndex + 1);

            siraStack.Children.Add(btnYukari);
            siraStack.Children.Add(btnAsagi);

            anaGrid.Add(bilgiStack, 0, 0);
            anaGrid.Add(swAktif, 1, 0);
            anaGrid.Add(siraStack, 2, 0);

            kart.Content = anaGrid;
            MusteriListesiContainer.Children.Add(kart);
        }
    }

    private async Task MusteriSirasiDegistirAsync(List<Musteri> liste, int eskiIndex, int yeniIndex)
    {
        if (yeniIndex < 0 || yeniIndex >= liste.Count) return;

        var m1 = liste[eskiIndex];
        var m2 = liste[yeniIndex];

        (m1.SiraNo, m2.SiraNo) = (m2.SiraNo, m1.SiraNo);

        await DatabaseService.Instance.MusteriKaydetAsync(m1);
        await DatabaseService.Instance.MusteriKaydetAsync(m2);
        await VerileriYukleAsync();
    }

    private void PopupUrunListesiniOlustur(List<MusteriUrunAyar>? mevcutAyarlar)
    {
        UrunAtamaContainer.Children.Clear();
        _popupUrunKontrolleri.Clear();

        if (_tumUrunler.Count == 0)
        {
            UrunAtamaContainer.Children.Add(new Label
            {
                Text = "Henüz ürün eklenmemiş. Önce Ürün Yönetimi ekranından ürün ekleyin.",
                TextColor = Color.FromArgb("#FF8A80"),
                FontSize = 12
            });
            return;
        }

        foreach (var urun in _tumUrunler)
        {
            var mevcut = mevcutAyarlar?.FirstOrDefault(x => x.UrunId == urun.Id);
            bool aktif = mevcut?.AktifMi ?? false;
            bool iade = mevcut?.IadeAlinirMi ?? false;
            decimal fiyat = _duzenlenenMusteri != null
                ? DatabaseService.GecerliFiyatBul(_fiyatGecmisi, _duzenlenenMusteri.Id, urun.Id, DateTime.Today.ToString("yyyy-MM-dd"), mevcut?.OzelFiyat ?? 0)
                : (mevcut?.OzelFiyat ?? 0);

            var satir = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = 78 }
                },
                ColumnSpacing = 6
            };

            var sw = new Switch
            {
                IsToggled = aktif,
                OnColor = Color.FromArgb("#1976D2"),
                ThumbColor = Colors.White,
                VerticalOptions = LayoutOptions.Center
            };

            var lbl = new Label
            {
                Text = urun.Ad,
                TextColor = aktif ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#6B7485"),
                FontSize = 13,
                VerticalOptions = LayoutOptions.Center,
                LineBreakMode = LineBreakMode.TailTruncation
            };

            var iadeStack = new HorizontalStackLayout
            {
                Spacing = 0,
                VerticalOptions = LayoutOptions.Center
            };
            var cbIade = new CheckBox
            {
                IsChecked = iade,
                Color = Color.FromArgb("#E57373"),
                IsEnabled = aktif,
                VerticalOptions = LayoutOptions.Center
            };
            var lblIade = new Label
            {
                Text = "İade",
                TextColor = aktif ? Color.FromArgb("#F28B82") : Color.FromArgb("#555D6E"),
                FontSize = 11,
                VerticalOptions = LayoutOptions.Center
            };
            iadeStack.Children.Add(cbIade);
            iadeStack.Children.Add(lblIade);

            bool fiyatDegistirebilir = _isletmeAyar?.Rol != "Servisci" || (_isletmeAyar?.YetkiFiyatDegistir ?? true);
            var entry = new Entry
            {
                Placeholder = "₺",
                PlaceholderColor = Color.FromArgb("#6B7485"),
                Text = fiyat > 0 ? fiyat.ToString("0.##", CultureInfo.InvariantCulture) : "",
                TextColor = fiyatDegistirebilir ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#9AA3B2"),
                BackgroundColor = Color.FromArgb("#161A21"),
                Keyboard = Keyboard.Numeric,
                IsEnabled = aktif,
                IsReadOnly = !fiyatDegistirebilir,
                HorizontalTextAlignment = TextAlignment.Center
            };

            sw.Toggled += (s, e) =>
            {
                entry.IsEnabled = e.Value;
                cbIade.IsEnabled = e.Value;
                lbl.TextColor = e.Value ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#6B7485");
                lblIade.TextColor = e.Value ? Color.FromArgb("#F28B82") : Color.FromArgb("#555D6E");
            };

            satir.Add(sw, 0, 0);
            satir.Add(lbl, 1, 0);
            satir.Add(iadeStack, 2, 0);
            satir.Add(entry, 3, 0);

            UrunAtamaContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(8, 5),
                Content = satir
            });
            _popupUrunKontrolleri[urun.Id] = (sw, cbIade, entry);
        }
    }

    private List<MusteriUrunAyar> MevcutPopupAyarlariniOku()
    {
        bool fiyatDegistirebilir = _isletmeAyar?.Rol != "Servisci" || (_isletmeAyar?.YetkiFiyatDegistir ?? true);
        var mevcutListe = (_duzenlenenMusteri != null && _musteriAyarlari.TryGetValue(_duzenlenenMusteri.Id, out var m))
            ? m
            : new List<MusteriUrunAyar>();

        var liste = new List<MusteriUrunAyar>();
        foreach (var urun in _tumUrunler)
        {
            if (!_popupUrunKontrolleri.TryGetValue(urun.Id, out var kontrol)) continue;
            decimal.TryParse(kontrol.FiyatEntry.Text?.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal fiyat);
            decimal eskiFiyat = mevcutListe.FirstOrDefault(x => x.UrunId == urun.Id)?.OzelFiyat ?? 0;
            decimal kayitFiyat = fiyatDegistirebilir ? Math.Max(0, fiyat) : eskiFiyat;

            liste.Add(new MusteriUrunAyar
            {
                UrunId = urun.Id,
                AktifMi = kontrol.AktifSw.IsToggled,
                IadeAlinirMi = kontrol.AktifSw.IsToggled && kontrol.IadeCb.IsChecked,
                OzelFiyat = kontrol.AktifSw.IsToggled ? kayitFiyat : 0
            });
        }
        return liste;
    }

    private void OnGrupFiltreDegisti(object? sender, EventArgs e)
        => MusteriListesiniCiz();

    private void OnMusteriAraDegisti(object? sender, TextChangedEventArgs e)
        => MusteriListesiniCiz();

    private void OnPasifGosterToggled(object? sender, ToggledEventArgs e)
        => MusteriListesiniCiz();

    private async void OnGrupEkleClicked(object? sender, EventArgs e)
    {
        if (!MusteriYonetimYetkili)
        {
            await DisplayAlertAsync("Yetki Kapalı", "Müşteri Yönetimi yetkiniz kapalı.", "Tamam");
            return;
        }
        string? yeniGrup = await DisplayPromptAsync("Yeni Müşteri Grubu", "Grup adını girin (örn: ŞOK Grubu):", "Ekle", "İptal");
        if (string.IsNullOrWhiteSpace(yeniGrup)) return;

        string ad = yeniGrup.Trim();
        var mevcut = await DatabaseService.Instance.MusteriGrubuAdlaGetirAsync(ad);
        if (mevcut != null)
        {
            if (mevcut.AktifMi)
            {
                await DisplayAlertAsync("Aynı İsimde Kayıt Var", $"'{mevcut.Ad}' adında bir müşteri grubu zaten mevcut.", "Tamam");
                return;
            }

            mevcut.AktifMi = true;
            await DatabaseService.Instance.MusteriGrubuKaydetAsync(mevcut);
            await VerileriYukleAsync();
            return;
        }

        await DatabaseService.Instance.MusteriGrubuKaydetAsync(new MusteriGrubu { Ad = ad });
        await VerileriYukleAsync();
    }

    private async void OnGrupSilClicked(object? sender, EventArgs e)
    {
        if (!MusteriYonetimYetkili)
        {
            await DisplayAlertAsync("Yetki Kapalı", "Müşteri Yönetimi yetkiniz kapalı.", "Tamam");
            return;
        }
        string? seciliGrupAdi = PickerGrupFiltre.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(seciliGrupAdi) || seciliGrupAdi == "Tüm Gruplar")
        {
            await DisplayAlertAsync("Uyarı", "Silmek için önce üstteki listeden bir grup seçin.", "Tamam");
            return;
        }

        var silinecek = _gruplar.FirstOrDefault(g => g.Ad == seciliGrupAdi);
        if (silinecek == null) return;

        bool onay = await DisplayAlertAsync("Grubu Sil", $"'{seciliGrupAdi}' grubunu silmek istediğinize emin misiniz?", "Sil", "İptal");
        if (!onay) return;

        var digerGrup = _gruplar.FirstOrDefault(g => g.Id != silinecek.Id);
        int yeniGrupId = digerGrup?.Id ?? 0;
        foreach (var m in _tumMusteriler.Where(x => x.GrupId == silinecek.Id))
        {
            m.GrupId = yeniGrupId;
            await DatabaseService.Instance.MusteriKaydetAsync(m);
        }

        await DatabaseService.Instance.MusteriGrubuPasifeAlAsync(silinecek.Id);
        PickerGrupFiltre.SelectedIndex = 0;
        await VerileriYukleAsync();
    }

    private async void OnYeniMusteriClicked(object? sender, EventArgs e)
    {
        if (!MusteriYonetimYetkili)
        {
            await DisplayAlertAsync("Yetki Kapalı", "Müşteri Yönetimi yetkiniz kapalı.", "Tamam");
            return;
        }
        _duzenlenenMusteri = null;
        LblPopupBaslik.Text = "Yeni Müşteri Ekle";
        EntryDukkanAd.Text = string.Empty;
        EntryDukkanAd.IsReadOnly = false;
        EntryDevredenBorc.Text = "0";
        EntryDevredenBorc.IsReadOnly = false;
        PickerMusteriGrubu.IsEnabled = true;
        if (_gruplar.Count > 0) PickerMusteriGrubu.SelectedIndex = 0;
        AktifDurumPanel.IsVisible = false;
        PasifMusterilerPanel.IsVisible = true;
        PopupUrunListesiniOlustur(null);
        PasifMusterileriPopupIcindeCiz();
        PopupOverlay.IsVisible = true;
    }

    private void DuzenlePopupAc(Musteri musteri)
    {
        bool yetkili = MusteriYonetimYetkili;
        _duzenlenenMusteri = musteri;
        LblPopupBaslik.Text = yetkili ? "Müşteriyi Düzenle" : "Müşteri Detayları";
        EntryDukkanAd.Text = musteri.Ad;
        EntryDukkanAd.IsReadOnly = !yetkili;
        EntryDevredenBorc.Text = musteri.DevredenBorc.ToString("0.##", CultureInfo.InvariantCulture);
        EntryDevredenBorc.IsReadOnly = !yetkili;
        string grupAdi = _gruplar.FirstOrDefault(g => g.Id == musteri.GrupId)?.Ad ?? _gruplar.FirstOrDefault()?.Ad ?? "";
        PickerMusteriGrubu.SelectedItem = grupAdi;
        PickerMusteriGrubu.IsEnabled = yetkili;

        SwMusteriAktif.IsToggled = musteri.AktifMi;
        SwMusteriAktif.IsEnabled = yetkili;
        PopupAktifEtiketiniGuncelle(musteri.AktifMi);
        AktifDurumPanel.IsVisible = yetkili;
        PasifMusterilerPanel.IsVisible = false;

        var mevcutAyarlar = _musteriAyarlari.TryGetValue(musteri.Id, out var a) ? a : new List<MusteriUrunAyar>();
        PopupUrunListesiniOlustur(mevcutAyarlar);
        PopupOverlay.IsVisible = true;
    }

    private void OnPopupAktifToggled(object? sender, ToggledEventArgs e)
        => PopupAktifEtiketiniGuncelle(e.Value);

    private void PopupAktifEtiketiniGuncelle(bool aktifMi)
    {
        LblMusteriAktifDurum.Text = aktifMi ? "Durum: Aktif" : "Durum: Pasif";
        LblMusteriAktifDurum.TextColor = aktifMi ? Color.FromArgb("#81C784") : Color.FromArgb("#FF8A80");
    }

    private void PasifMusterileriPopupIcindeCiz()
    {
        PasifMusterilerContainer.Children.Clear();
        var pasifler = _tumMusteriler.Where(m => !m.AktifMi).OrderBy(m => m.Ad).ToList();
        LblPasifMusterilerBaslik.Text = $"Pasif Müşteriler ({pasifler.Count})";

        if (pasifler.Count == 0)
        {
            PasifMusterilerContainer.Children.Add(new Label
            {
                Text = "Pasif müşteri bulunmuyor.",
                TextColor = Color.FromArgb("#757575"),
                FontSize = 12,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 4)
            });
            return;
        }

        foreach (var musteri in pasifler)
        {
            string grupAdi = _gruplar.FirstOrDefault(g => g.Id == musteri.GrupId)?.Ad ?? "Grupsuz";

            var satir = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 8
            };

            var adStack = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 1 };
            adStack.Children.Add(new Label
            {
                Text = musteri.Ad,
                TextColor = Color.FromArgb("#F5F7FA"),
                FontSize = 13,
                FontAttributes = FontAttributes.Bold
            });
            adStack.Children.Add(new Label
            {
                Text = $"{grupAdi}  •  Devreden: {musteri.DevredenBorc:N0} ₺",
                TextColor = Color.FromArgb("#90CAF9"),
                FontSize = 11
            });

            var tap = new TapGestureRecognizer();
            tap.Tapped += (s, e) => DuzenlePopupAc(musteri);
            adStack.GestureRecognizers.Add(tap);

            var btnAktifEt = new Button
            {
                Text = "Aktif Et",
                BackgroundColor = Color.FromArgb("#2E7D32"),
                TextColor = Colors.White,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 34,
                Padding = new Thickness(12, 0),
                CornerRadius = 10,
                VerticalOptions = LayoutOptions.Center
            };
            btnAktifEt.Clicked += async (s, e) =>
            {
                await DatabaseService.Instance.MusteriAktiflikAyarlaAsync(musteri.Id, true);
                await VerileriYukleAsync();
                PasifMusterileriPopupIcindeCiz();
            };

            satir.Add(adStack, 0, 0);
            satir.Add(btnAktifEt, 1, 0);
            PasifMusterilerContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(12, 8),
                Content = satir
            });
        }
    }

    private void OnPopupIptalClicked(object? sender, EventArgs e)
        => PopupOverlay.IsVisible = false;

    private async void OnPopupKaydetClicked(object? sender, EventArgs e)
    {
        if (!MusteriYonetimYetkili)
        {
            await DisplayAlertAsync("Yetki Kapalı", "Müşteri Yönetimi yetkiniz kapalı.", "Tamam");
            return;
        }

        if (string.IsNullOrWhiteSpace(EntryDukkanAd.Text))
        {
            await DisplayAlertAsync("Eksik Bilgi", "Lütfen dükkan adını girin.", "Tamam");
            return;
        }

        string ad = EntryDukkanAd.Text.Trim();
        decimal.TryParse(EntryDevredenBorc.Text?.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal borc);
        string? seciliGrupAdi = PickerMusteriGrubu.SelectedItem?.ToString();
        int grupId = _gruplar.FirstOrDefault(g => g.Ad == seciliGrupAdi)?.Id
                     ?? _gruplar.FirstOrDefault()?.Id
                     ?? 0;
        var yeniUrunAyarlari = MevcutPopupAyarlariniOku();

        var fiyatsizAktifler = yeniUrunAyarlari
            .Where(a => a.AktifMi && a.OzelFiyat <= 0)
            .Select(a => _tumUrunler.FirstOrDefault(u => u.Id == a.UrunId)?.Ad ?? "Ürün")
            .ToList();
        if (fiyatsizAktifler.Count > 0)
        {
            bool devam = await DisplayAlertAsync(
                "Fiyat Girilmemiş Ürün Var",
                $"{string.Join(", ", fiyatsizAktifler)} aktif ama fiyatı 0 ₺ görünüyor. Fiyat girmeden kaydederseniz tutar 0 ₺ hesaplanır.\n\nYine de kaydetmek ister misiniz?",
                "Yine de Kaydet",
                "Fiyat Gir");
            if (!devam) return;
        }

        int haricId = _duzenlenenMusteri?.Id ?? 0;
        var ayniIsimli = await DatabaseService.Instance.MusteriAdlaGetirAsync(ad, haricId);
        if (ayniIsimli != null)
        {
            if (ayniIsimli.AktifMi)
            {
                await DisplayAlertAsync("Aynı İsimde Dükkan Var", $"'{ayniIsimli.Ad}' adında aktif bir dükkan zaten kayıtlı. Aynı isimle ikinci bir dükkan eklenemez.", "Tamam");
                return;
            }

            if (_duzenlenenMusteri == null)
            {
                bool aktifEt = await DisplayAlertAsync(
                    "Pasif Kayıt Bulundu",
                    $"'{ayniIsimli.Ad}' adında pasif (eski) bir dükkan kaydı zaten var.\n\nYeni kayıt açmak yerine bu dükkanı tekrar aktif edip girdiğiniz ayarlarla güncellemek ister misiniz?",
                    "Tekrar Aktif Et",
                    "İptal");

                if (!aktifEt) return;

                ayniIsimli.Ad = ad;
                ayniIsimli.GrupId = grupId;
                ayniIsimli.DevredenBorc = borc;
                ayniIsimli.AktifMi = true;
                int aktifId = await DatabaseService.Instance.MusteriKaydetAsync(ayniIsimli);
                await DatabaseService.Instance.MusteriUrunAyarlariniKaydetAsync(aktifId, yeniUrunAyarlari);
                PopupOverlay.IsVisible = false;
                await VerileriYukleAsync();
                return;
            }

            await DisplayAlertAsync("Aynı İsimde Pasif Kayıt Var", $"'{ayniIsimli.Ad}' adında pasif bir dükkan zaten kayıtlı. Farklı bir isim girin veya eski kaydı aktif edin.", "Tamam");
            return;
        }

        int musteriId;
        if (_duzenlenenMusteri == null)
        {
            musteriId = await DatabaseService.Instance.MusteriKaydetAsync(new Musteri
            {
                Ad = ad,
                GrupId = grupId,
                DevredenBorc = borc,
                AktifMi = true
            });
        }
        else
        {
            _duzenlenenMusteri.Ad = ad;
            _duzenlenenMusteri.GrupId = grupId;
            _duzenlenenMusteri.DevredenBorc = borc;
            _duzenlenenMusteri.AktifMi = SwMusteriAktif.IsToggled;
            musteriId = await DatabaseService.Instance.MusteriKaydetAsync(_duzenlenenMusteri);
        }

        await DatabaseService.Instance.MusteriUrunAyarlariniKaydetAsync(musteriId, yeniUrunAyarlari);

        PopupOverlay.IsVisible = false;
        await VerileriYukleAsync();
    }

    // =========================================================================
    // SEÇMELİ TOPLU ZAM
    // =========================================================================
    private async void OnTopluZamAcClicked(object? sender, EventArgs e)
    {
        if (_isletmeAyar?.Rol == "Servisci" && !(_isletmeAyar?.YetkiZamYap ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Zam yapma yetkiniz kapalı. Patron Ana Kasa → Servisçi Yetkileri ekranından açabilir.", "Tamam");
            return;
        }

        if (_tumUrunler.Count == 0)
        {
            await DisplayAlertAsync("Uyarı", "Toplu zam yapabilmek için önce Ürün Yönetimi'nden ürün ekleyin.", "Tamam");
            return;
        }

        if (_musteriler.Count == 0)
        {
            await DisplayAlertAsync("Uyarı", "Henüz kayıtlı müşteri bulunmuyor.", "Tamam");
            return;
        }

        _zamListesiCiziliyor = true;
        _zamSeciliMusteriIdleri.Clear();
        _zamYeniFiyatMetinleri.Clear();
        PickerZamTarih.Date = DateTime.Today;
        EntryZamHizliFiyat.Text = string.Empty;

        PickerZamUrun.ItemsSource = _tumUrunler.Select(u => u.Ad).ToList();
        PickerZamUrun.SelectedIndex = 0;

        var grupSecenekleri = new List<string> { "Tüm Gruplar" };
        grupSecenekleri.AddRange(_gruplar.Select(g => g.Ad));
        PickerZamGrupFiltre.ItemsSource = grupSecenekleri;
        PickerZamGrupFiltre.SelectedIndex = 0;
        _zamListesiCiziliyor = false;

        ZamMusteriListesiniCiz();
        ZamSekmeGoster(gecmisMi: false);
        TopluZamPopupOverlay.IsVisible = true;
    }

    private void OnZamTabYeniClicked(object? sender, EventArgs e) => ZamSekmeGoster(gecmisMi: false);

    private void OnZamTabGecmisClicked(object? sender, EventArgs e)
    {
        ZamSekmeGoster(gecmisMi: true);
        ZamGecmisListesiniCiz();
    }

    private void ZamSekmeGoster(bool gecmisMi)
    {
        ZamYeniPanel.IsVisible = !gecmisMi;
        ZamGecmisPanel.IsVisible = gecmisMi;
        BtnZamTabYeni.BackgroundColor = !gecmisMi ? Color.FromArgb("#C87008") : Color.FromArgb("#222731");
        BtnZamTabYeni.TextColor = !gecmisMi ? Colors.White : Color.FromArgb("#9AA3B2");
        BtnZamTabGecmis.BackgroundColor = gecmisMi ? Color.FromArgb("#1976D2") : Color.FromArgb("#222731");
        BtnZamTabGecmis.TextColor = gecmisMi ? Colors.White : Color.FromArgb("#9AA3B2");
    }

    private void ZamGecmisListesiniCiz()
    {
        ZamGecmisContainer.Children.Clear();
        var kayitlar = _fiyatGecmisi
            .Where(x => x.BaslangicTarihi != "0001-01-01")
            .OrderByDescending(x => x.BaslangicTarihi, StringComparer.Ordinal)
            .ThenByDescending(x => x.Id)
            .ToList();

        if (kayitlar.Count == 0)
        {
            ZamGecmisContainer.Children.Add(new Label
            {
                Text = "Henüz kayıtlı tarihli zam bulunmuyor.",
                TextColor = Color.FromArgb("#6B7485"),
                FontSize = 12.5,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 18)
            });
            return;
        }

        foreach (var k in kayitlar)
        {
            string musteriAd = _tumMusteriler.FirstOrDefault(m => m.Id == k.MusteriId)?.Ad ?? $"Müşteri #{k.MusteriId}";
            string urunAd = _tumUrunler.FirstOrDefault(u => u.Id == k.UrunId)?.Ad ?? $"Ürün #{k.UrunId}";
            string tarihGosterim = DateTime.TryParseExact(k.BaslangicTarihi, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
                ? dt.ToString("dd.MM.yyyy")
                : k.BaslangicTarihi;

            var grid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 8
            };

            var sol = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
            sol.Children.Add(new Label { Text = $"{musteriAd} • {urunAd}", TextColor = Color.FromArgb("#F5F7FA"), FontSize = 13, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation });
            sol.Children.Add(new Label { Text = $"Başlangıç: {tarihGosterim}", TextColor = Color.FromArgb("#90CAF9"), FontSize = 11 });

            var lblFiyat = new Label { Text = $"{k.Fiyat:0.##} ₺", TextColor = Color.FromArgb("#FFCC80"), FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };

            var btnSil = new Button { Text = "Sil", BackgroundColor = Color.FromArgb("#3D1C22"), TextColor = Color.FromArgb("#F28B82"), FontSize = 11.5, FontAttributes = FontAttributes.Bold, HeightRequest = 30, Padding = new Thickness(10, 0), CornerRadius = 8, VerticalOptions = LayoutOptions.Center };
            btnSil.Clicked += async (s, e) =>
            {
                bool onay = await DisplayAlertAsync("Zammı Geri Al", $"'{musteriAd} — {urunAd}' için {tarihGosterim} tarihli {k.Fiyat:0.##} ₺ zammı silinsin mi?\n\nÖnceki fiyat otomatik geri yüklenir.", "Sil", "İptal");
                if (!onay) return;
                await DatabaseService.Instance.MusteriFiyatGecmisiSilAsync(k.Id);
                await VerileriYukleAsync();
                ZamGecmisListesiniCiz();
            };

            grid.Add(sol, 0, 0);
            grid.Add(lblFiyat, 1, 0);
            grid.Add(btnSil, 2, 0);

            ZamGecmisContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(10, 7),
                Content = grid
            });
        }
    }

    private string SeciliZamTarihIso => (PickerZamTarih.Date ?? DateTime.Today).ToString("yyyy-MM-dd");

    private void OnZamTarihDegisti(object? sender, DateChangedEventArgs e)
    {
        if (_zamListesiCiziliyor) return;
        ZamMusteriListesiniCiz();
    }

    private void OnZamUrunDegisti(object? sender, EventArgs e)
    {
        if (_zamListesiCiziliyor) return;
        _zamSeciliMusteriIdleri.Clear();
        _zamYeniFiyatMetinleri.Clear();
        EntryZamHizliFiyat.Text = string.Empty;
        ZamMusteriListesiniCiz();
    }

    private void OnZamGrupFiltreDegisti(object? sender, EventArgs e)
    {
        if (_zamListesiCiziliyor) return;
        ZamMusteriListesiniCiz();
    }

    private List<Musteri> ZamGorunurMusterileriGetir()
    {
        string seciliGrupAdi = PickerZamGrupFiltre.SelectedItem?.ToString() ?? "Tüm Gruplar";
        var seciliGrup = _gruplar.FirstOrDefault(g => g.Ad == seciliGrupAdi);
        return (seciliGrupAdi == "Tüm Gruplar" || seciliGrup == null)
            ? _musteriler
            : _musteriler.Where(m => m.GrupId == seciliGrup.Id).ToList();
    }

    private async void OnZamHizliDoldurClicked(object? sender, EventArgs e)
    {
        if (!decimal.TryParse(EntryZamHizliFiyat.Text?.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal yeniFiyat)
            || yeniFiyat <= 0)
        {
            await DisplayAlertAsync("Geçersiz Fiyat", "Lütfen geçerli bir yeni fiyat girin (örn: 13).", "Tamam");
            return;
        }

        if (_zamSeciliMusteriIdleri.Count == 0)
        {
            await DisplayAlertAsync("Dükkan Seçin", "Önce fiyat yazılacak dükkanları işaretleyin veya 'Tümü' butonuna basın.", "Tamam");
            return;
        }

        string fiyatMetin = yeniFiyat.ToString("0.##", CultureInfo.InvariantCulture);
        _zamListesiCiziliyor = true;
        foreach (int musteriId in _zamSeciliMusteriIdleri)
        {
            _zamYeniFiyatMetinleri[musteriId] = fiyatMetin;
            if (_zamSatirKontrolleri.TryGetValue(musteriId, out var k))
                k.FiyatEntry.Text = fiyatMetin;
        }
        _zamListesiCiziliyor = false;

        ZamSeciliOzetiGuncelle();
    }

    private void OnZamTumunuSecClicked(object? sender, EventArgs e)
    {
        int seciliUrunId = (PickerZamUrun.SelectedIndex >= 0 && PickerZamUrun.SelectedIndex < _tumUrunler.Count)
            ? _tumUrunler[PickerZamUrun.SelectedIndex].Id
            : -1;

        var gorunurler = ZamGorunurMusterileriGetir();
        var aktifAlanlar = gorunurler.Where(m =>
            _musteriAyarlari.TryGetValue(m.Id, out var ayarlar) &&
            ayarlar.Any(a => a.UrunId == seciliUrunId && a.AktifMi)).ToList();

        var hedefler = aktifAlanlar.Count > 0 ? aktifAlanlar : gorunurler;
        foreach (var m in hedefler)
            _zamSeciliMusteriIdleri.Add(m.Id);

        ZamMusteriListesiniCiz();
    }

    private void OnZamSecimiTemizleClicked(object? sender, EventArgs e)
    {
        _zamSeciliMusteriIdleri.Clear();
        _zamYeniFiyatMetinleri.Clear();
        EntryZamHizliFiyat.Text = string.Empty;
        ZamMusteriListesiniCiz();
    }

    private void ZamMusteriListesiniCiz()
    {
        ZamMusteriContainer.Children.Clear();
        _zamSatirKontrolleri.Clear();

        if (PickerZamUrun.SelectedIndex < 0 || PickerZamUrun.SelectedIndex >= _tumUrunler.Count)
            return;

        int seciliUrunId = _tumUrunler[PickerZamUrun.SelectedIndex].Id;
        string tarihIso = SeciliZamTarihIso;
        var gorunurler = ZamGorunurMusterileriGetir();

        _zamListesiCiziliyor = true;
        foreach (var musteri in gorunurler)
        {
            var ayar = _musteriAyarlari.TryGetValue(musteri.Id, out var liste)
                ? liste.FirstOrDefault(x => x.UrunId == seciliUrunId)
                : null;

            bool urunAktif = ayar?.AktifMi ?? false;
            decimal mevcutFiyat = urunAktif
                ? DatabaseService.GecerliFiyatBul(_fiyatGecmisi, musteri.Id, seciliUrunId, tarihIso, ayar?.OzelFiyat ?? 0)
                : 0;
            string grupAdi = _gruplar.FirstOrDefault(g => g.Id == musteri.GrupId)?.Ad ?? "";

            var satir = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = 82 }
                },
                ColumnSpacing = 8
            };

            var cb = new CheckBox
            {
                IsChecked = _zamSeciliMusteriIdleri.Contains(musteri.Id),
                Color = Color.FromArgb("#C87008"),
                VerticalOptions = LayoutOptions.Center
            };

            var adStack = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 1 };
            adStack.Children.Add(new Label
            {
                Text = musteri.Ad,
                TextColor = urunAktif ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#7C8798"),
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                LineBreakMode = LineBreakMode.TailTruncation
            });
            adStack.Children.Add(new Label
            {
                Text = grupAdi,
                TextColor = Color.FromArgb("#6B7485"),
                FontSize = 10
            });

            var tap = new TapGestureRecognizer();
            tap.Tapped += (s, e) => cb.IsChecked = !cb.IsChecked;
            adStack.GestureRecognizers.Add(tap);

            var lblMevcutFiyat = new Label
            {
                Text = urunAktif ? $"{mevcutFiyat:0.##} ₺" : "Pasif",
                TextColor = urunAktif ? Color.FromArgb("#81C784") : Color.FromArgb("#636B7B"),
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center,
                HorizontalTextAlignment = TextAlignment.End
            };

            var entryYeniFiyat = new Entry
            {
                Placeholder = "Yeni ₺",
                PlaceholderColor = Color.FromArgb("#6B7485"),
                Text = _zamYeniFiyatMetinleri.TryGetValue(musteri.Id, out var kaydedilen) ? kaydedilen : "",
                TextColor = Color.FromArgb("#FFCC80"),
                BackgroundColor = Color.FromArgb("#161A21"),
                Keyboard = Keyboard.Numeric,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalOptions = LayoutOptions.Center
            };

            cb.CheckedChanged += (s, e) =>
            {
                if (_zamListesiCiziliyor) return;
                if (e.Value) _zamSeciliMusteriIdleri.Add(musteri.Id);
                else _zamSeciliMusteriIdleri.Remove(musteri.Id);
                ZamSeciliOzetiGuncelle();
            };

            entryYeniFiyat.TextChanged += (s, e) =>
            {
                if (_zamListesiCiziliyor) return;
                string txt = e.NewTextValue?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(txt))
                {
                    _zamYeniFiyatMetinleri.Remove(musteri.Id);
                }
                else
                {
                    _zamYeniFiyatMetinleri[musteri.Id] = txt;
                    if (!cb.IsChecked)
                    {
                        _zamSeciliMusteriIdleri.Add(musteri.Id);
                        cb.IsChecked = true;
                    }
                }
                ZamSeciliOzetiGuncelle();
            };

            satir.Add(cb, 0, 0);
            satir.Add(adStack, 1, 0);
            satir.Add(lblMevcutFiyat, 2, 0);
            satir.Add(entryYeniFiyat, 3, 0);

            ZamMusteriContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(8, 5),
                Content = satir
            });

            _zamSatirKontrolleri[musteri.Id] = (cb, entryYeniFiyat);
        }
        _zamListesiCiziliyor = false;

        ZamSeciliOzetiGuncelle();
    }

    private Dictionary<int, decimal> GecerliZamFiyatlariniTopla()
    {
        var sonuc = new Dictionary<int, decimal>();
        foreach (var (musteriId, metin) in _zamYeniFiyatMetinleri)
        {
            if (!_zamSeciliMusteriIdleri.Contains(musteriId)) continue;
            if (decimal.TryParse(metin.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal fiyat)
                && fiyat > 0)
            {
                sonuc[musteriId] = fiyat;
            }
        }
        return sonuc;
    }

    private void ZamSeciliOzetiGuncelle()
    {
        int hazirSayisi = GecerliZamFiyatlariniTopla().Count;
        string tarihMetin = (PickerZamTarih.Date ?? DateTime.Today).ToString("dd.MM.yyyy");
        LblZamSeciliOzet.Text = $"{hazirSayisi} dükkan için yeni fiyat girildi ({tarihMetin} itibarıyla)";
    }

    private void OnTopluZamIptalClicked(object? sender, EventArgs e)
        => TopluZamPopupOverlay.IsVisible = false;

    private async void OnTopluZamUygulaClicked(object? sender, EventArgs e)
    {
        if (PickerZamUrun.SelectedIndex < 0 || PickerZamUrun.SelectedIndex >= _tumUrunler.Count)
            return;

        var yeniFiyatlar = GecerliZamFiyatlariniTopla();
        if (yeniFiyatlar.Count == 0)
        {
            await DisplayAlertAsync("Fiyat Girilmedi", "Lütfen zam yapılacak dükkanların yanına yeni fiyat girin (boş bırakılanların fiyatı değişmez).", "Tamam");
            return;
        }

        var urun = _tumUrunler[PickerZamUrun.SelectedIndex];
        DateTime seciliTarih = PickerZamTarih.Date ?? DateTime.Today;
        string tarihIso = seciliTarih.ToString("yyyy-MM-dd");
        string tarihGosterim = seciliTarih.ToString("dd.MM.yyyy");

        string aciklama = $"'{urun.Ad}' için {yeniFiyatlar.Count} dükkanın fiyatı {tarihGosterim} tarihinden itibaren güncellenecek.\n\n" +
                          $"{tarihGosterim} öncesi kayıtlar değişmez; bu gün ve sonrası yeni fiyattan hesaplanır.\n\nOnaylıyor musunuz?";

        bool onay = await DisplayAlertAsync("Tarihli Zam Onayı", aciklama, "Uygula", "İptal");
        if (!onay) return;

        var (guncellenenMusteri, guncellenenKayit) = await DatabaseService.Instance.MusteriTarihliZamUygulaAsync(
            urun.Id,
            tarihIso,
            yeniFiyatlar);

        TopluZamPopupOverlay.IsVisible = false;
        await VerileriYukleAsync();

        string kayitNotu = guncellenenKayit > 0
            ? $"\n({tarihGosterim} ve sonrasındaki {guncellenenKayit} mevcut satış kaydı da yeni fiyata güncellendi.)"
            : "";
        await DisplayAlertAsync("Güncellendi", $"{guncellenenMusteri} dükkanın '{urun.Ad}' fiyatı {tarihGosterim} itibarıyla güncellendi.{kayitNotu}", "Tamam");
    }
}