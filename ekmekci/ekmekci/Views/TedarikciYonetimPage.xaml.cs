using System.Globalization;
using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;
using Microsoft.Maui.Controls.Shapes;

namespace ekmekci.Views;

[QueryProperty(nameof(ZamAc), "zamAc")]
public partial class TedarikciYonetimPage : ContentPage
{
    private bool _otomatikZamAc;
    public string? ZamAc
    {
        set => _otomatikZamAc = value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    private List<KasaUrun> _kasaUrunler = new();
    private List<Tedarikci> _tumTedarikciler = new();
    private List<Tedarikci> _aktifTedarikciler = new();
    private Dictionary<int, List<TedarikciUrunAyar>> _tedarikciAyarlari = new();
    private List<TedarikciFiyatGecmisi> _tedarikciFiyatGecmisi = new();
    private Dictionary<int, decimal> _tedarikciBorclari = new();

    private Tedarikci? _duzenlenenTedarikci;
    private readonly Dictionary<int, (Switch AktifSw, CheckBox IadeCb, Entry FiyatEntry)> _popupUrunKontrolleri = new();

    // Tedarikçi Tarihli Zam popup durumu
    private readonly Dictionary<int, string> _tedZamYeniFiyatMetinleri = new();
    private bool _tedZamCiziliyor;

    public TedarikciYonetimPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (ayar == null || (!ayar.PatronMu && !(ayar.KasiyerMu && (ayar.YetkiTedarikciYonetim || ayar.YetkiTedarikciFiyat))))
        {
            await Shell.Current.GoToAsync("//MainPage");
            return;
        }
        await VerileriYukleAsync();

        if (_otomatikZamAc)
        {
            _otomatikZamAc = false;
            await TedZamPopupAcAsync();
        }
    }

    private async Task VerileriYukleAsync()
    {
        _kasaUrunler = await DatabaseService.Instance.KasaUrunleriniGetirAsync(sadeceAktif: true);
        _tumTedarikciler = await DatabaseService.Instance.TedarikcileriGetirAsync(sadeceAktif: false);
        _aktifTedarikciler = _tumTedarikciler.Where(t => t.AktifMi).ToList();

        var tumAyarlar = await DatabaseService.Instance.TumTedarikciUrunAyarlariniGetirAsync();
        _tedarikciAyarlari = tumAyarlar
            .GroupBy(a => a.TedarikciId)
            .ToDictionary(g => g.Key, g => g.ToList());
        _tedarikciFiyatGecmisi = await DatabaseService.Instance.TumTedarikciFiyatGecmisiniGetirAsync();

        string bugunIso = DateTime.Today.ToString("yyyy-MM-dd");
        var tumGelenler = await DatabaseService.Instance.TumGelenUrunlerTariheKadarGetirAsync(bugunIso);
        var tumOdemeler = await DatabaseService.Instance.TumTedarikciOdemeleriTariheKadarGetirAsync(bugunIso);

        _tedarikciBorclari.Clear();
        decimal genelToplamBorc = 0;
        foreach (var t in _tumTedarikciler)
        {
            decimal gelenTutar = tumGelenler.Where(g => g.TedarikciId == t.Id).Sum(g => (g.GelenAdet - g.IadeAdet) * g.BirimFiyat);
            decimal odenen = tumOdemeler.Where(o => o.TedarikciId == t.Id).Sum(o => o.CariDusum);
            decimal borc = t.DevredenBorc + gelenTutar - odenen;
            _tedarikciBorclari[t.Id] = borc;
            if (t.AktifMi || borc > 0)
                genelToplamBorc += borc;
        }

        LblToplamOdenecek.Text = $"{ParaFormat.Sayi(genelToplamBorc)} ₺";
        LblToplamOdenecek.TextColor = genelToplamBorc > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#81C784");

        int pasifSayisi = _tumTedarikciler.Count(t => !t.AktifMi);
        LblPasifTedarikciFiltre.Text = $"Pasif Tedarikçileri Göster ({pasifSayisi})";

        TedarikciListesiniCiz();
    }

    private void TedarikciListesiniCiz()
    {
        TedarikciListesiContainer.Children.Clear();

        bool pasifleriGoster = SwPasifTedarikciGoster.IsToggled;
        string arama = EntryTedarikciAra?.Text?.Trim() ?? "";
        var gosterilecekler = _tumTedarikciler
            .Where(t => (pasifleriGoster || t.AktifMi)
                     && (string.IsNullOrWhiteSpace(arama) || t.Ad.Contains(arama, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(t => t.AktifMi)
            .ThenBy(t => t.SiraNo)
            .ThenBy(t => t.Id)
            .ToList();

        var aktifler = gosterilecekler.Where(t => t.AktifMi).ToList();

        if (gosterilecekler.Count == 0)
        {
            TedarikciListesiContainer.Children.Add(new Label
            {
                Text = "Henüz tedarikçi eklenmedi. Önce 'Kasa Ürünleri'nden ürünleri ekleyip buradan tedarikçi tanımlayabilirsiniz.",
                TextColor = Color.FromArgb("#8A94A6"),
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 24, 0, 0)
            });
            return;
        }

        foreach (var tedarikci in gosterilecekler)
        {
            int aktifIndex = aktifler.FindIndex(x => x.Id == tedarikci.Id);
            decimal borc = _tedarikciBorclari.TryGetValue(tedarikci.Id, out var b) ? b : 0;

            string bugunIso = DateTime.Today.ToString("yyyy-MM-dd");
            var ayarlar = _tedarikciAyarlari.TryGetValue(tedarikci.Id, out var a) ? a : new List<TedarikciUrunAyar>();
            var urunMetinleri = ayarlar
                .Where(u => u.AktifMi)
                .Select(u =>
                {
                    string uAd = _kasaUrunler.FirstOrDefault(x => x.Id == u.KasaUrunId)?.Ad ?? "Ürün";
                    decimal bugunFiyat = DatabaseService.TedarikciGecerliFiyatBul(_tedarikciFiyatGecmisi, tedarikci.Id, u.KasaUrunId, bugunIso, u.OzelFiyat);
                    var gelecek = DatabaseService.GelecekTedarikciZamiBul(_tedarikciFiyatGecmisi, tedarikci.Id, u.KasaUrunId, bugunIso);
                    string gelecekEk = gelecek != null && DateTime.TryParseExact(gelecek.BaslangicTarihi, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var gTarih)
                        ? $" [{gTarih:dd.MM}→{gelecek.Fiyat:0.##}₺]"
                        : "";
                    return $"{uAd}: {bugunFiyat:0.##}₺{(u.IadeAlinirMi ? " (İadeli)" : "")}{gelecekEk}";
                });

            string urunOzeti = urunMetinleri.Any() ? string.Join("  •  ", urunMetinleri) : "Aktif ürün atanmadı";

            var kart = new Border
            {
                BackgroundColor = tedarikci.AktifMi ? Color.FromArgb("#191C22") : Color.FromArgb("#15171C"),
                Stroke = tedarikci.AktifMi ? Color.FromArgb("#2A2F3A") : Color.FromArgb("#3D2529"),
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

            var bilgiStack = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };

            var ustSatir = new HorizontalStackLayout { Spacing = 8 };
            ustSatir.Children.Add(new Label
            {
                Text = tedarikci.Ad,
                TextColor = tedarikci.AktifMi ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#8A94A6"),
                FontSize = 16,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center
            });
            ustSatir.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                Padding = new Thickness(8, 2),
                VerticalOptions = LayoutOptions.Center,
                Content = new Label
                {
                    Text = $"Ödenecek: {ParaFormat.Sayi(borc)} ₺",
                    TextColor = borc > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#81C784"),
                    FontSize = 11,
                    FontAttributes = FontAttributes.Bold
                }
            });

            if (!tedarikci.AktifMi)
            {
                ustSatir.Children.Add(new Border
                {
                    BackgroundColor = Color.FromArgb("#3D1C22"),
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Padding = new Thickness(6, 2),
                    VerticalOptions = LayoutOptions.Center,
                    Content = new Label { Text = "PASİF", TextColor = Color.FromArgb("#F28B82"), FontSize = 10, FontAttributes = FontAttributes.Bold }
                });
            }

            bilgiStack.Children.Add(ustSatir);
            bilgiStack.Children.Add(new Label
            {
                Text = urunOzeti,
                TextColor = tedarikci.AktifMi ? Color.FromArgb("#FFCC80") : Color.FromArgb("#636B7B"),
                FontSize = 12
            });

            var tap = new TapGestureRecognizer();
            tap.Tapped += async (s, e) =>
            {
                await UiAnimasyon.TiklamaEfektiAsync(kart);
                DuzenlePopupAc(tedarikci);
            };
            bilgiStack.GestureRecognizers.Add(tap);
            UiAnimasyon.HoverEkle(kart);

            var swAktif = new Switch
            {
                IsToggled = tedarikci.AktifMi,
                OnColor = Color.FromArgb("#2E7D32"),
                ThumbColor = Colors.White,
                VerticalOptions = LayoutOptions.Center
            };
            swAktif.Toggled += async (s, e) =>
            {
                if (e.Value == tedarikci.AktifMi) return;
                await DatabaseService.Instance.TedarikciAktiflikAyarlaAsync(tedarikci.Id, e.Value);
                await VerileriYukleAsync();
            };

            var siraStack = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center, IsVisible = tedarikci.AktifMi };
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
            btnYukari.Clicked += async (s, e) => await TedarikciSirasiDegistirAsync(aktifler, aktifIndex, aktifIndex - 1);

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
                BackgroundColor = aktifIndex >= 0 && aktifIndex < aktifler.Count - 1 ? Color.FromArgb("#222731") : Color.FromArgb("#15181E"),
                TextColor = aktifIndex >= 0 && aktifIndex < aktifler.Count - 1 ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#454D5C"),
                IsEnabled = aktifIndex >= 0 && aktifIndex < aktifler.Count - 1
            };
            btnAsagi.Clicked += async (s, e) => await TedarikciSirasiDegistirAsync(aktifler, aktifIndex, aktifIndex + 1);

            siraStack.Children.Add(btnYukari);
            siraStack.Children.Add(btnAsagi);

            anaGrid.Add(bilgiStack, 0, 0);
            anaGrid.Add(swAktif, 1, 0);
            anaGrid.Add(siraStack, 2, 0);

            kart.Content = anaGrid;
            TedarikciListesiContainer.Children.Add(kart);
        }
    }

    private async Task TedarikciSirasiDegistirAsync(List<Tedarikci> liste, int eskiIndex, int yeniIndex)
    {
        if (yeniIndex < 0 || yeniIndex >= liste.Count) return;
        var t1 = liste[eskiIndex];
        var t2 = liste[yeniIndex];
        (t1.SiraNo, t2.SiraNo) = (t2.SiraNo, t1.SiraNo);
        await DatabaseService.Instance.TedarikciKaydetAsync(t1);
        await DatabaseService.Instance.TedarikciKaydetAsync(t2);
        await VerileriYukleAsync();
    }

    private void OnPasifGosterToggled(object? sender, ToggledEventArgs e)
        => TedarikciListesiniCiz();

    private void OnTedarikciAraDegisti(object? sender, TextChangedEventArgs e)
        => TedarikciListesiniCiz();

    private void PopupUrunListesiniOlustur(List<TedarikciUrunAyar>? mevcutAyarlar)
    {
        UrunAtamaContainer.Children.Clear();
        _popupUrunKontrolleri.Clear();

        if (_kasaUrunler.Count == 0)
        {
            UrunAtamaContainer.Children.Add(new Label
            {
                Text = "Henüz gelen ürün eklenmemiş. Önce 'Kasa Ürünleri' ekranından Açma, Poğaça, Simit vb. ürünleri ekleyin.",
                TextColor = Color.FromArgb("#F28B82"),
                FontSize = 12
            });
            return;
        }

        foreach (var urun in _kasaUrunler)
        {
            var mevcut = mevcutAyarlar?.FirstOrDefault(x => x.KasaUrunId == urun.Id);
            bool aktif = mevcut?.AktifMi ?? false;
            bool iade = mevcut?.IadeAlinirMi ?? true;
            decimal fiyat = _duzenlenenTedarikci != null
                ? DatabaseService.TedarikciGecerliFiyatBul(_tedarikciFiyatGecmisi, _duzenlenenTedarikci.Id, urun.Id, DateTime.Today.ToString("yyyy-MM-dd"), mevcut?.OzelFiyat ?? 0)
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

            var sw = new Switch { IsToggled = aktif, OnColor = Color.FromArgb("#1976D2"), ThumbColor = Colors.White, VerticalOptions = LayoutOptions.Center };
            var lbl = new Label { Text = urun.Ad, TextColor = aktif ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#6B7485"), FontSize = 13, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation };

            var iadeStack = new HorizontalStackLayout { Spacing = 0, VerticalOptions = LayoutOptions.Center };
            var cbIade = new CheckBox { IsChecked = iade, Color = Color.FromArgb("#E57373"), IsEnabled = aktif, VerticalOptions = LayoutOptions.Center };
            var lblIade = new Label { Text = "İade", TextColor = aktif ? Color.FromArgb("#F28B82") : Color.FromArgb("#555D6E"), FontSize = 11, VerticalOptions = LayoutOptions.Center };
            iadeStack.Children.Add(cbIade);
            iadeStack.Children.Add(lblIade);

            var entry = new Entry
            {
                Placeholder = "Alış ₺",
                PlaceholderColor = Color.FromArgb("#6B7485"),
                Text = fiyat > 0 ? fiyat.ToString("0.##", CultureInfo.InvariantCulture) : "",
                TextColor = Color.FromArgb("#F5F7FA"),
                BackgroundColor = Color.FromArgb("#161A21"),
                Keyboard = Keyboard.Numeric,
                IsEnabled = aktif,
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

    private List<TedarikciUrunAyar> MevcutPopupAyarlariniOku()
    {
        var liste = new List<TedarikciUrunAyar>();
        foreach (var urun in _kasaUrunler)
        {
            if (!_popupUrunKontrolleri.TryGetValue(urun.Id, out var k)) continue;
            ParaFormat.TryOku(k.FiyatEntry.Text, out decimal fiyat);
            liste.Add(new TedarikciUrunAyar
            {
                KasaUrunId = urun.Id,
                AktifMi = k.AktifSw.IsToggled,
                IadeAlinirMi = k.AktifSw.IsToggled && k.IadeCb.IsChecked,
                OzelFiyat = k.AktifSw.IsToggled ? Math.Max(0, fiyat) : 0
            });
        }
        return liste;
    }

    private void OnYeniTedarikciClicked(object? sender, EventArgs e)
    {
        _duzenlenenTedarikci = null;
        LblPopupBaslik.Text = "Yeni Tedarikçi Ekle";
        EntryTedarikciAd.Text = "";
        EntryDevredenBorc.Text = "0";
        AktifDurumPanel.IsVisible = false;
        PasifTedarikcilerPanel.IsVisible = true;
        PopupUrunListesiniOlustur(null);
        PasifTedarikcileriPopupIcindeCiz();
        PopupOverlay.IsVisible = true;
    }

    private void DuzenlePopupAc(Tedarikci tedarikci)
    {
        _duzenlenenTedarikci = tedarikci;
        LblPopupBaslik.Text = "Tedarikçiyi Düzenle";
        EntryTedarikciAd.Text = tedarikci.Ad;
        EntryDevredenBorc.Text = tedarikci.DevredenBorc.ToString("0.##", CultureInfo.InvariantCulture);
        SwTedarikciAktif.IsToggled = tedarikci.AktifMi;
        PopupAktifEtiketiniGuncelle(tedarikci.AktifMi);
        AktifDurumPanel.IsVisible = true;
        PasifTedarikcilerPanel.IsVisible = false;

        var mevcut = _tedarikciAyarlari.TryGetValue(tedarikci.Id, out var a) ? a : new List<TedarikciUrunAyar>();
        PopupUrunListesiniOlustur(mevcut);
        PopupOverlay.IsVisible = true;
    }

    private void OnPopupAktifToggled(object? sender, ToggledEventArgs e)
        => PopupAktifEtiketiniGuncelle(e.Value);

    private void PopupAktifEtiketiniGuncelle(bool aktifMi)
    {
        LblTedarikciAktifDurum.Text = aktifMi ? "Durum: Aktif" : "Durum: Pasif";
        LblTedarikciAktifDurum.TextColor = aktifMi ? Color.FromArgb("#81C784") : Color.FromArgb("#F28B82");
    }

    private void PasifTedarikcileriPopupIcindeCiz()
    {
        PasifTedarikcilerContainer.Children.Clear();
        var pasifler = _tumTedarikciler.Where(t => !t.AktifMi).OrderBy(t => t.Ad).ToList();
        LblPasifTedarikcilerBaslik.Text = $"Pasif Tedarikçiler ({pasifler.Count})";

        if (pasifler.Count == 0)
        {
            PasifTedarikcilerContainer.Children.Add(new Label { Text = "Pasif tedarikçi bulunmuyor.", TextColor = Color.FromArgb("#6B7485"), FontSize = 12, HorizontalTextAlignment = TextAlignment.Center });
            return;
        }

        foreach (var ted in pasifler)
        {
            var g = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } }, ColumnSpacing = 8 };
            var adStack = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 1 };
            adStack.Children.Add(new Label { Text = ted.Ad, TextColor = Color.FromArgb("#F5F7FA"), FontSize = 13, FontAttributes = FontAttributes.Bold });
            adStack.Children.Add(new Label { Text = $"Devreden: {ParaFormat.Sayi(ted.DevredenBorc)} ₺", TextColor = Color.FromArgb("#90CAF9"), FontSize = 11 });
            var tap = new TapGestureRecognizer();
            tap.Tapped += (s, e) => DuzenlePopupAc(ted);
            adStack.GestureRecognizers.Add(tap);

            var btn = new Button { Text = "Aktif Et", BackgroundColor = Color.FromArgb("#2E7D32"), TextColor = Colors.White, FontSize = 12, FontAttributes = FontAttributes.Bold, HeightRequest = 34, Padding = new Thickness(12, 0), CornerRadius = 10 };
            btn.Clicked += async (s, e) =>
            {
                await DatabaseService.Instance.TedarikciAktiflikAyarlaAsync(ted.Id, true);
                await VerileriYukleAsync();
                PasifTedarikcileriPopupIcindeCiz();
            };

            g.Add(adStack, 0, 0);
            g.Add(btn, 1, 0);
            PasifTedarikcilerContainer.Children.Add(new Border { BackgroundColor = Color.FromArgb("#222731"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(12, 8), Content = g });
        }
    }

    private void OnPopupIptalClicked(object? sender, EventArgs e) => PopupOverlay.IsVisible = false;

    private async void OnPopupKaydetClicked(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(EntryTedarikciAd.Text))
        {
            await DisplayAlertAsync("Eksik Bilgi", "Lütfen tedarikçi adını girin.", "Tamam");
            return;
        }

        string ad = EntryTedarikciAd.Text.Trim();
        ParaFormat.TryOku(EntryDevredenBorc.Text, out decimal borc);
        var yeniAyarlar = MevcutPopupAyarlariniOku();

        int haricId = _duzenlenenTedarikci?.Id ?? 0;
        var ayni = await DatabaseService.Instance.TedarikciAdlaGetirAsync(ad, haricId);
        if (ayni != null)
        {
            if (ayni.AktifMi)
            {
                await DisplayAlertAsync("Aynı İsimde Tedarikçi Var", $"'{ayni.Ad}' adında aktif bir tedarikçi zaten kayıtlı.", "Tamam");
                return;
            }

            if (_duzenlenenTedarikci == null)
            {
                bool aktifEt = await DisplayAlertAsync("Pasif Kayıt Bulundu", $"'{ayni.Ad}' adında pasif bir tedarikçi kaydı zaten var.\n\nTekrar aktif edip girdiğiniz ürün/fiyat ayarlarıyla güncellemek ister misiniz?", "Tekrar Aktif Et", "İptal");
                if (!aktifEt) return;

                ayni.Ad = ad;
                ayni.DevredenBorc = borc;
                ayni.AktifMi = true;
                int id = await DatabaseService.Instance.TedarikciKaydetAsync(ayni);
                await DatabaseService.Instance.TedarikciUrunAyarlariniKaydetAsync(id, yeniAyarlar);
                PopupOverlay.IsVisible = false;
                await VerileriYukleAsync();
                return;
            }

            await DisplayAlertAsync("Aynı İsimde Pasif Kayıt Var", $"'{ayni.Ad}' adında pasif bir tedarikçi zaten kayıtlı.", "Tamam");
            return;
        }

        int tedId;
        if (_duzenlenenTedarikci == null)
            tedId = await DatabaseService.Instance.TedarikciKaydetAsync(new Tedarikci { Ad = ad, DevredenBorc = borc, AktifMi = true });
        else
        {
            _duzenlenenTedarikci.Ad = ad;
            _duzenlenenTedarikci.DevredenBorc = borc;
            _duzenlenenTedarikci.AktifMi = SwTedarikciAktif.IsToggled;
            tedId = await DatabaseService.Instance.TedarikciKaydetAsync(_duzenlenenTedarikci);
        }

        await DatabaseService.Instance.TedarikciUrunAyarlariniKaydetAsync(tedId, yeniAyarlar);
        PopupOverlay.IsVisible = false;
        await VerileriYukleAsync();
    }

    // =========================================================================
    // TEDARİKÇİ TARİHLİ ZAM (YENİ ALIŞ FİYATI)
    // =========================================================================
    private async void OnTedZamAcClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        await TedZamPopupAcAsync();
    }

    private async Task TedZamPopupAcAsync()
    {
        if (_aktifTedarikciler.Count == 0)
        {
            await DisplayAlertAsync("Uyarı", "Önce en az bir aktif tedarikçi eklemelisiniz.", "Tamam");
            return;
        }

        if (_kasaUrunler.Count == 0)
        {
            await DisplayAlertAsync("Uyarı", "Önce 'Kasa Ürünleri' ekranından ürün eklemelisiniz.", "Tamam");
            return;
        }

        _tedZamCiziliyor = true;
        _tedZamYeniFiyatMetinleri.Clear();
        PickerTedZamTarih.Date = DateTime.Today;
        PickerTedZamTedarikci.ItemsSource = _aktifTedarikciler.Select(t => t.Ad).ToList();
        PickerTedZamTedarikci.SelectedIndex = 0;
        _tedZamCiziliyor = false;

        TedZamUrunListesiniCiz();
        TedZamSekmeGoster(gecmisMi: false);
        TedZamPopupOverlay.IsVisible = true;
    }

    private void OnTedZamTabYeniClicked(object? sender, EventArgs e) => TedZamSekmeGoster(gecmisMi: false);

    private void OnTedZamTabGecmisClicked(object? sender, EventArgs e)
    {
        TedZamSekmeGoster(gecmisMi: true);
        TedZamGecmisListesiniCiz();
    }

    private void TedZamSekmeGoster(bool gecmisMi)
    {
        TedZamYeniPanel.IsVisible = !gecmisMi;
        TedZamGecmisPanel.IsVisible = gecmisMi;
        BtnTedZamTabYeni.BackgroundColor = !gecmisMi ? Color.FromArgb("#C87008") : Color.FromArgb("#222731");
        BtnTedZamTabYeni.TextColor = !gecmisMi ? Colors.White : Color.FromArgb("#9AA3B2");
        BtnTedZamTabGecmis.BackgroundColor = gecmisMi ? Color.FromArgb("#1976D2") : Color.FromArgb("#222731");
        BtnTedZamTabGecmis.TextColor = gecmisMi ? Colors.White : Color.FromArgb("#9AA3B2");
    }

    private void TedZamGecmisListesiniCiz()
    {
        TedZamGecmisContainer.Children.Clear();
        var kayitlar = _tedarikciFiyatGecmisi
            .Where(x => x.BaslangicTarihi != "0001-01-01")
            .OrderByDescending(x => x.BaslangicTarihi, StringComparer.Ordinal)
            .ThenByDescending(x => x.Id)
            .ToList();

        if (kayitlar.Count == 0)
        {
            TedZamGecmisContainer.Children.Add(new Label
            {
                Text = "Henüz kayıtlı tedarikçi zammı bulunmuyor.",
                TextColor = Color.FromArgb("#6B7485"),
                FontSize = 12.5,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 18)
            });
            return;
        }

        foreach (var k in kayitlar)
        {
            string tedAd = _tumTedarikciler.FirstOrDefault(t => t.Id == k.TedarikciId)?.Ad ?? $"Tedarikçi #{k.TedarikciId}";
            string urunAd = _kasaUrunler.FirstOrDefault(u => u.Id == k.KasaUrunId)?.Ad ?? $"Ürün #{k.KasaUrunId}";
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
            sol.Children.Add(new Label { Text = $"{tedAd} • {urunAd}", TextColor = Color.FromArgb("#F5F7FA"), FontSize = 13, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation });
            sol.Children.Add(new Label { Text = $"Başlangıç: {tarihGosterim}", TextColor = Color.FromArgb("#90CAF9"), FontSize = 11 });

            var lblFiyat = new Label { Text = $"{k.Fiyat:0.##} ₺", TextColor = Color.FromArgb("#FFCC80"), FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };

            var btnSil = new Button { Text = "Sil", BackgroundColor = Color.FromArgb("#3D1C22"), TextColor = Color.FromArgb("#F28B82"), FontSize = 11.5, FontAttributes = FontAttributes.Bold, HeightRequest = 30, Padding = new Thickness(10, 0), CornerRadius = 8, VerticalOptions = LayoutOptions.Center };
            btnSil.Clicked += async (s, e) =>
            {
                bool onay = await DisplayAlertAsync("Zammı Geri Al", $"'{tedAd} — {urunAd}' için {tarihGosterim} tarihli {k.Fiyat:0.##} ₺ alış zammı silinsin mi?\n\nÖnceki fiyat otomatik geri yüklenir.", "Sil", "İptal");
                if (!onay) return;
                await DatabaseService.Instance.TedarikciFiyatGecmisiSilAsync(k.Id);
                await VerileriYukleAsync();
                TedZamGecmisListesiniCiz();
            };

            grid.Add(sol, 0, 0);
            grid.Add(lblFiyat, 1, 0);
            grid.Add(btnSil, 2, 0);

            TedZamGecmisContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(10, 7),
                Content = grid
            });
        }
    }

    private string SeciliTedZamTarihIso => (PickerTedZamTarih.Date ?? DateTime.Today).ToString("yyyy-MM-dd");

    private void OnTedZamTarihDegisti(object? sender, DateChangedEventArgs e)
    {
        if (_tedZamCiziliyor) return;
        TedZamUrunListesiniCiz();
    }

    private void OnTedZamTedarikciDegisti(object? sender, EventArgs e)
    {
        if (_tedZamCiziliyor) return;
        _tedZamYeniFiyatMetinleri.Clear();
        TedZamUrunListesiniCiz();
    }

    private void OnTedZamTemizleClicked(object? sender, EventArgs e)
    {
        _tedZamYeniFiyatMetinleri.Clear();
        TedZamUrunListesiniCiz();
    }

    private void TedZamUrunListesiniCiz()
    {
        TedZamUrunContainer.Children.Clear();

        if (PickerTedZamTedarikci.SelectedIndex < 0 || PickerTedZamTedarikci.SelectedIndex >= _aktifTedarikciler.Count)
            return;

        var tedarikci = _aktifTedarikciler[PickerTedZamTedarikci.SelectedIndex];
        string tarihIso = SeciliTedZamTarihIso;
        var ayarlar = _tedarikciAyarlari.TryGetValue(tedarikci.Id, out var a) ? a : new List<TedarikciUrunAyar>();

        // Öncelik: bu tedarikçinin aktif getirdiği ürünler (hiçbiri atanmamışsa tüm kasa ürünleri gösterilir)
        var aktifUrunler = _kasaUrunler.Where(u => ayarlar.Any(x => x.KasaUrunId == u.Id && x.AktifMi)).ToList();
        var gosterilecekUrunler = aktifUrunler.Count > 0 ? aktifUrunler : _kasaUrunler;

        _tedZamCiziliyor = true;
        foreach (var urun in gosterilecekUrunler)
        {
            var ayar = ayarlar.FirstOrDefault(x => x.KasaUrunId == urun.Id);
            bool urunAktif = ayar?.AktifMi ?? false;
            decimal mevcutFiyat = urunAktif
                ? DatabaseService.TedarikciGecerliFiyatBul(_tedarikciFiyatGecmisi, tedarikci.Id, urun.Id, tarihIso, ayar?.OzelFiyat ?? 0)
                : 0;

            var satir = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = 86 }
                },
                ColumnSpacing = 8
            };

            var lblAd = new Label
            {
                Text = urun.Ad,
                TextColor = urunAktif ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#7C8798"),
                FontSize = 13.5,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center,
                LineBreakMode = LineBreakMode.TailTruncation
            };

            var lblMevcut = new Label
            {
                Text = urunAktif ? $"{mevcutFiyat:0.##} ₺" : "Pasif",
                TextColor = urunAktif ? Color.FromArgb("#81C784") : Color.FromArgb("#636B7B"),
                FontSize = 12.5,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center,
                HorizontalTextAlignment = TextAlignment.End
            };

            var entryYeni = new Entry
            {
                Placeholder = "Yeni ₺",
                PlaceholderColor = Color.FromArgb("#6B7485"),
                Text = _tedZamYeniFiyatMetinleri.TryGetValue(urun.Id, out var kayitli) ? kayitli : "",
                TextColor = Color.FromArgb("#FFCC80"),
                BackgroundColor = Color.FromArgb("#161A21"),
                Keyboard = Keyboard.Numeric,
                FontSize = 13.5,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalOptions = LayoutOptions.Center
            };

            entryYeni.TextChanged += (s, e) =>
            {
                if (_tedZamCiziliyor) return;
                string txt = e.NewTextValue?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(txt))
                    _tedZamYeniFiyatMetinleri.Remove(urun.Id);
                else
                    _tedZamYeniFiyatMetinleri[urun.Id] = txt;
                TedZamOzetGuncelle();
            };

            satir.Add(lblAd, 0, 0);
            satir.Add(lblMevcut, 1, 0);
            satir.Add(entryYeni, 2, 0);

            TedZamUrunContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(10, 6),
                Content = satir
            });
        }
        _tedZamCiziliyor = false;

        TedZamOzetGuncelle();
    }

    private Dictionary<int, decimal> GecerliTedZamFiyatlariniTopla()
    {
        var sonuc = new Dictionary<int, decimal>();
        foreach (var (urunId, metin) in _tedZamYeniFiyatMetinleri)
        {
            if (decimal.TryParse(metin.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out decimal fiyat)
                && fiyat > 0)
            {
                sonuc[urunId] = fiyat;
            }
        }
        return sonuc;
    }

    private void TedZamOzetGuncelle()
    {
        int adet = GecerliTedZamFiyatlariniTopla().Count;
        string tarihGosterim = (PickerTedZamTarih.Date ?? DateTime.Today).ToString("dd.MM.yyyy");
        LblTedZamOzet.Text = $"{adet} ürün için yeni alış fiyatı girildi ({tarihGosterim} itibarıyla)";
    }

    private void OnTedZamIptalClicked(object? sender, EventArgs e)
        => TedZamPopupOverlay.IsVisible = false;

    private async void OnTedZamUygulaClicked(object? sender, EventArgs e)
    {
        if (PickerTedZamTedarikci.SelectedIndex < 0 || PickerTedZamTedarikci.SelectedIndex >= _aktifTedarikciler.Count)
            return;

        var yeniFiyatlar = GecerliTedZamFiyatlariniTopla();
        if (yeniFiyatlar.Count == 0)
        {
            await DisplayAlertAsync("Fiyat Girilmedi", "Lütfen zam yapılacak ürünlerin yanına yeni alış fiyatı girin (boş bırakılanlar değişmez).", "Tamam");
            return;
        }

        var tedarikci = _aktifTedarikciler[PickerTedZamTedarikci.SelectedIndex];
        DateTime seciliTarih = PickerTedZamTarih.Date ?? DateTime.Today;
        string tarihIso = seciliTarih.ToString("yyyy-MM-dd");
        string tarihGosterim = seciliTarih.ToString("dd.MM.yyyy");

        string aciklama = $"'{tedarikci.Ad}' için {yeniFiyatlar.Count} ürünün alış fiyatı {tarihGosterim} tarihinden itibaren güncellenecek.\n\n" +
                          $"{tarihGosterim} öncesi kayıtlar değişmez; bu gün ve sonrası yeni fiyattan hesaplanır.\n\nOnaylıyor musunuz?";

        bool onay = await DisplayAlertAsync("Tarihli Zam Onayı", aciklama, "Uygula", "İptal");
        if (!onay) return;

        var (guncellenenUrun, guncellenenKayit) = await DatabaseService.Instance.TedarikciTarihliZamUygulaAsync(
            tedarikci.Id,
            tarihIso,
            yeniFiyatlar);

        TedZamPopupOverlay.IsVisible = false;
        await VerileriYukleAsync();

        string kayitNotu = guncellenenKayit > 0
            ? $"\n({tarihGosterim} ve sonrasındaki {guncellenenKayit} mevcut gelen ürün kaydı da yeni fiyata güncellendi.)"
            : "";
        await DisplayAlertAsync("Güncellendi", $"'{tedarikci.Ad}' için {guncellenenUrun} ürünün fiyatı {tarihGosterim} itibarıyla güncellendi.{kayitNotu}", "Tamam");
    }
}
