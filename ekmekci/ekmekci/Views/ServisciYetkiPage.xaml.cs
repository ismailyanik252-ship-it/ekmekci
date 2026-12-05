using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;

namespace ekmekci.Views;

[QueryProperty(nameof(RolModu), "rol")]
public partial class ServisciYetkiPage : ContentPage
{
    private string _rolModu = "Servisci";
    public string RolModu
    {
        get => _rolModu;
        set => _rolModu = string.Equals(value, "Kasiyer", StringComparison.OrdinalIgnoreCase) ? "Kasiyer" : "Servisci";
    }

    private IsletmeAyar? _ayar;
    private List<PersonelHesap> _liste = [];
    private PersonelHesap? _duzenlenen;
    private readonly Dictionary<string, Switch> _yetkiSwitchler = new();

    private bool KasiyerModuMu => _rolModu == "Kasiyer";

    public ServisciYetkiPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (_ayar == null || !_ayar.PatronMu)
        {
            await Shell.Current.GoToAsync("//MainPage");
            return;
        }

        BasliklariGuncelle();
        await ListeyiYukleAsync();
    }

    private void BasliklariGuncelle()
    {
        if (KasiyerModuMu)
        {
            Title = "Kasiyer Kontrolü";
            LblBaslik.Text = "Kasiyer Kontrol ve Kodları";
            LblBaslik.TextColor = Color.FromArgb("#A5D6A7");
            LblAciklama.Text = "Her kasiyer için ayrı isim ve benzersiz kod oluşturun. Kasiyer sadece yetki verdiğiniz Ana Kasa ekranlarına erişebilir. Bir kodla aynı anda 1 kişi aktif giriş yapabilir.";
            EntryYeniPersonelAd.Placeholder = "Kasiyer adı (örn: Ayşe)";
            LblListeBaslik.Text = "KAYITLI KASİYERLER";
        }
        else
        {
            Title = "Servisçi Kontrolü";
            LblBaslik.Text = "Servisçi Kontrol ve Kodları";
            LblBaslik.TextColor = Color.FromArgb("#90CAF9");
            LblAciklama.Text = "Her servisçi için ayrı isim ve benzersiz kod oluşturun. Bir kodla aynı anda 1 kişi aktif giriş yapabilir. Telefon değişirse kodu yenileyin.";
            EntryYeniPersonelAd.Placeholder = "Servisçi adı (örn: Ahmet)";
            LblListeBaslik.Text = "KAYITLI SERVİSÇİLER";
        }
    }

    private void DurumGoster(string mesaj, bool hata = false)
    {
        LblDurum.Text = mesaj;
        LblDurum.TextColor = hata ? Color.FromArgb("#FF8A80") : Color.FromArgb("#A5D6A7");
        LblDurum.IsVisible = true;
    }

    private async Task ListeyiYukleAsync()
    {
        if (_ayar == null) return;
        var (uzakListe, hata) = await SupabaseSyncService.Instance.PersonelListeleRpcAsync(_ayar, _rolModu);
        if (hata != null)
        {
            _liste = await DatabaseService.Instance.PersonelleriYerelGetirAsync(_rolModu);
            DurumGoster($"Bulut bağlantısı kurulamadı (yerel önbellek gösteriliyor): {hata}", hata: true);
        }
        else
        {
            _liste = uzakListe;
            LblDurum.IsVisible = false;
        }

        KartlariCiz();
    }

    private void KartlariCiz()
    {
        StackPersoneller.Children.Clear();
        KartBos.IsVisible = _liste.Count == 0;
        LblBosMetin.Text = KasiyerModuMu
            ? "Henüz kayıtlı kasiyer yok. Yukarıdan isim girip '+ Kod Üret' butonuna basın."
            : "Henüz kayıtlı servisçi yok. Yukarıdan isim girip '+ Kod Üret' butonuna basın.";

        foreach (var p in _liste)
            StackPersoneller.Children.Add(PersonelKartiOlustur(p));
    }

    private Border PersonelKartiOlustur(PersonelHesap p)
    {
        string durumMetni = !p.AktifMi
            ? "⛔ Pasif"
            : p.OturumAktif
                ? "🟢 Aktif Oturumda"
                : "⚪ Giriş Bekliyor";
        string durumRenk = !p.AktifMi ? "#FF8A80" : p.OturumAktif ? "#81C784" : "#9AA3B2";

        int acikYetki = YetkiSayisiHesapla(p, out int toplamYetki);

        var vStack = new VerticalStackLayout { Spacing = 10 };

        // Üst satır: İsim + Durum
        var ustGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8
        };
        ustGrid.Add(new Label
        {
            Text = p.Ad,
            TextColor = Color.FromArgb("#F5F7FA"),
            FontSize = 16.5,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center
        }, 0, 0);
        ustGrid.Add(new Label
        {
            Text = durumMetni,
            TextColor = Color.FromArgb(durumRenk),
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center
        }, 1, 0);
        vStack.Add(ustGrid);

        // Kod kutusu
        var kodKutu = new Border
        {
            BackgroundColor = Color.FromArgb("#222731"),
            Stroke = Color.FromArgb(p.AktifMi ? "#C87008" : "#3A3F4B"),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(12, 10)
        };
        var kodGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8
        };
        kodGrid.Add(new Label
        {
            Text = p.Kod,
            TextColor = Color.FromArgb("#FFCC80"),
            FontSize = 17,
            FontAttributes = FontAttributes.Bold,
            CharacterSpacing = 1,
            VerticalOptions = LayoutOptions.Center
        }, 0, 0);
        var btnKopyala = new Button
        {
            Text = "Kopyala",
            BackgroundColor = Color.FromArgb("#1976D2"),
            TextColor = Colors.White,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 34,
            Padding = new Thickness(12, 0),
            CornerRadius = 8
        };
        btnKopyala.Clicked += async (s, _) =>
        {
            await UiAnimasyon.TiklamaEfektiAsync(s);
            await Clipboard.Default.SetTextAsync(p.Kod);
            DurumGoster($"{p.Ad} için kod kopyalandı: {p.Kod}");
        };
        kodGrid.Add(btnKopyala, 1, 0);
        kodKutu.Content = kodGrid;
        vStack.Add(kodKutu);

        // Özet satırı
        string sonGiris = p.SonGirisTarihi.HasValue ? $" • Son giriş: {p.SonGirisTarihi:dd.MM HH:mm}" : "";
        vStack.Add(new Label
        {
            Text = $"Açık yetki: {acikYetki}/{toplamYetki}{sonGiris}",
            TextColor = Color.FromArgb("#9AA3B2"),
            FontSize = 12
        });

        // Aksiyon butonları
        var btnGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 8
        };

        var btnYetki = new Button
        {
            Text = "Yetkiler",
            BackgroundColor = Color.FromArgb("#1F5E3B"),
            TextColor = Colors.White,
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 38,
            CornerRadius = 10
        };
        btnYetki.Clicked += (s, _) => YetkiModalAc(p);

        var btnYenile = new Button
        {
            Text = "Kodu Yenile",
            BackgroundColor = Color.FromArgb("#3D2B14"),
            TextColor = Color.FromArgb("#FFCC80"),
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 38,
            CornerRadius = 10
        };
        btnYenile.Clicked += async (s, _) => await KodYenileAsync(p);

        var btnSil = new Button
        {
            Text = "Sil",
            BackgroundColor = Color.FromArgb("#3D1C22"),
            TextColor = Color.FromArgb("#F28B82"),
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 38,
            Padding = new Thickness(14, 0),
            CornerRadius = 10
        };
        btnSil.Clicked += async (s, _) => await PersonelSilAsync(p);

        btnGrid.Add(btnYetki, 0, 0);
        btnGrid.Add(btnYenile, 1, 0);
        btnGrid.Add(btnSil, 2, 0);
        vStack.Add(btnGrid);

        return new Border
        {
            BackgroundColor = Color.FromArgb("#191C22"),
            Stroke = Color.FromArgb(p.AktifMi ? "#2A2F3A" : "#3A2226"),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Padding = 16,
            Content = vStack
        };
    }

    private int YetkiSayisiHesapla(PersonelHesap p, out int toplam)
    {
        if (KasiyerModuMu)
        {
            bool[] d = [p.YetkiTezgahGelir, p.YetkiGelenUrun, p.YetkiTedarikciOdeme, p.YetkiKusuratSil,
                p.YetkiTedarikciYonetim, p.YetkiTedarikciFiyat, p.YetkiKasaUrunYonetim,
                p.YetkiCalisan, p.YetkiGider, p.YetkiVeresiye, p.YetkiKasaKontrol, p.YetkiGecmisDegistir];
            toplam = d.Length;
            return d.Count(x => x);
        }
        else
        {
            bool[] d = [p.YetkiSatisIade, p.YetkiTahsilat, p.YetkiKusuratSil, p.YetkiGecmisDegistir,
                p.YetkiKontrolRapor, p.YetkiMusteriYonetim, p.YetkiDevredenBorc,
                p.YetkiFiyatDegistir, p.YetkiZamYap, p.YetkiUrunYonetim];
            toplam = d.Length;
            return d.Count(x => x);
        }
    }

    private async void OnYeniPersonelEkleClicked(object? sender, EventArgs e)
    {
        if (_ayar == null) return;
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        string ad = EntryYeniPersonelAd.Text?.Trim() ?? "";
        if (ad.Length < 2)
        {
            DurumGoster("Lütfen en az 2 karakterlik bir isim girin.", hata: true);
            return;
        }

        BtnPersonelEkle.IsEnabled = false;
        try
        {
            var yeni = new PersonelHesap
            {
                SyncId = string.Empty,
                IsletmeId = _ayar.IsletmeId,
                Rol = _rolModu,
                Ad = ad,
                AktifMi = true
            };

            var (kaydedilen, msg) = await SupabaseSyncService.Instance.PersonelKaydetRpcAsync(_ayar, yeni);
            if (kaydedilen == null)
            {
                DurumGoster(msg, hata: true);
                return;
            }

            EntryYeniPersonelAd.Text = string.Empty;
            await DatabaseService.Instance.IslemLoglaAsync(
                "Sistem",
                "Personel",
                $"{(KasiyerModuMu ? "Kasiyer" : "Servisçi")} Eklendi: {kaydedilen.Ad}",
                "—",
                $"Kod: {kaydedilen.Kod}",
                kritikMi: false);

            await Clipboard.Default.SetTextAsync(kaydedilen.Kod);
            await DisplayAlertAsync(
                "Kod Oluşturuldu",
                $"{kaydedilen.Ad} için benzersiz {(KasiyerModuMu ? "kasiyer" : "servisçi")} kodu üretildi ve panoya kopyalandı:\n\n{kaydedilen.Kod}\n\nBu kodla aynı anda sadece 1 kişi giriş yapabilir.",
                "Tamam");

            await ListeyiYukleAsync();
        }
        finally
        {
            BtnPersonelEkle.IsEnabled = true;
        }
    }

    private async void OnYenileClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        await ListeyiYukleAsync();
    }

    private void YetkiModalAc(PersonelHesap p)
    {
        _duzenlenen = p;
        _yetkiSwitchler.Clear();
        StackYetkiAnahtarlari.Children.Clear();

        LblModalBaslik.Text = $"{p.Ad} — {(KasiyerModuMu ? "Kasiyer" : "Servisçi")} Yetkileri";
        EntryDuzenleAd.Text = p.Ad;
        SwPersonelAktif.IsToggled = p.AktifMi;

        var tanimlar = KasiyerModuMu
            ? new (string Anahtar, string Baslik, string Aciklama, bool Deger)[]
            {
                ("YetkiTezgahGelir", "Günlük Tezgah Geliri", "Nakit, POS ve IBAN tezgah geliri girişi", p.YetkiTezgahGelir),
                ("YetkiGelenUrun", "Gelen Ürün Tablosu", "Tedarikçiden gelen adet ve iade girişi", p.YetkiGelenUrun),
                ("YetkiTedarikciOdeme", "Tedarikçi Ödemesi", "Tedarikçiye Nakit / IBAN ödeme kaydı", p.YetkiTedarikciOdeme),
                ("YetkiKusuratSil", "Küsürat Silerek Kapatma", "Tedarikçi ödemesinde ≤ 5 ₺ küsürat silme", p.YetkiKusuratSil),
                ("YetkiTedarikciYonetim", "Tedarikçi Yönetimi", "Tedarikçi ekleme, düzenleme ve devreden borç", p.YetkiTedarikciYonetim),
                ("YetkiTedarikciFiyat", "Tedarikçi Fiyat & Zam", "Alış fiyatı değiştirme ve tarihli zam", p.YetkiTedarikciFiyat),
                ("YetkiKasaUrunYonetim", "Kasa Ürünleri", "Açma, poğaça, simit vb. ürün kataloğu", p.YetkiKasaUrunYonetim),
                ("YetkiCalisan", "Çalışanlar & Ödeme", "Çalışan ekleme, maaş ve avans kaydı", p.YetkiCalisan),
                ("YetkiGider", "Giderler", "Gider kategorisi ve günlük gider ekleme/silme", p.YetkiGider),
                ("YetkiVeresiye", "Veresiye Defteri", "Kişi ekleme, borç yazma ve tahsilat alma", p.YetkiVeresiye),
                ("YetkiKasaKontrol", "Kasa Kontrol & Raporlar", "Kasa devri, genel kâr ve rapor ekranı", p.YetkiKasaKontrol),
                ("YetkiGecmisDegistir", "Geçmiş Gün Değiştirme", "Dün ve önceki günlerin kayıtlarını düzenleme", p.YetkiGecmisDegistir)
            }
            : new (string Anahtar, string Baslik, string Aciklama, bool Deger)[]
            {
                ("YetkiSatisIade", "Günlük Satış & İade", "Günlük tabloda verilen adet ve iade girişi", p.YetkiSatisIade),
                ("YetkiTahsilat", "Tahsilat (Ödeme) Girişi", "Dükkanlardan Nakit / IBAN tahsilat kaydı", p.YetkiTahsilat),
                ("YetkiKusuratSil", "Küsürat Silerek Kapatma", "Tahsilatta ≤ 5 ₺ küsürat silerek sıfırlama", p.YetkiKusuratSil),
                ("YetkiGecmisDegistir", "Geçmiş Gün Değiştirme", "Dün ve önceki günlerin kayıtlarını düzenleme", p.YetkiGecmisDegistir),
                ("YetkiKontrolRapor", "Servis Kontrol & Raporlar", "Günlük/aylık raporlar ve ekstre paylaşımı", p.YetkiKontrolRapor),
                ("YetkiMusteriYonetim", "Müşteri Yönetimi", "Dükkan ve grup ekleme, düzenleme, sıralama", p.YetkiMusteriYonetim),
                ("YetkiDevredenBorc", "Devreden Borç Düzenleme", "Dükkanların eski devreden borcunu değiştirme", p.YetkiDevredenBorc),
                ("YetkiFiyatDegistir", "Fiyat Değiştirme", "Dükkan bazlı özel birim fiyat düzenleme", p.YetkiFiyatDegistir),
                ("YetkiZamYap", "Tarihli Zam Yapma", "Toplu tarihli zam ekranını kullanma", p.YetkiZamYap),
                ("YetkiUrunYonetim", "Ürün Yönetimi", "Ekmek/ürün ve çeşit ekleme, pasif yapma", p.YetkiUrunYonetim)
            };

        foreach (var t in tanimlar)
        {
            var sw = new Switch
            {
                IsToggled = t.Deger,
                OnColor = Color.FromArgb("#2E7D32"),
                ThumbColor = Colors.White,
                VerticalOptions = LayoutOptions.Center
            };
            _yetkiSwitchler[t.Anahtar] = sw;

            var rowGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 10
            };
            var textStack = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
            textStack.Add(new Label { Text = t.Baslik, TextColor = Color.FromArgb("#F5F7FA"), FontSize = 13.5, FontAttributes = FontAttributes.Bold });
            textStack.Add(new Label { Text = t.Aciklama, TextColor = Color.FromArgb("#8A94A6"), FontSize = 11 });
            rowGrid.Add(textStack, 0, 0);
            rowGrid.Add(sw, 1, 0);

            StackYetkiAnahtarlari.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 11 },
                Padding = new Thickness(12, 9),
                Content = rowGrid
            });
        }

        ModalYetki.IsVisible = true;
    }

    private void OnModalKapatClicked(object? sender, EventArgs e)
        => ModalYetki.IsVisible = false;

    private async void OnModalKaydetClicked(object? sender, EventArgs e)
    {
        if (_ayar == null || _duzenlenen == null) return;
        string ad = EntryDuzenleAd.Text?.Trim() ?? "";
        if (ad.Length < 2)
        {
            await DisplayAlertAsync("Uyarı", "Personel adı en az 2 karakter olmalıdır.", "Tamam");
            return;
        }

        BtnYetkiKaydet.IsEnabled = false;
        try
        {
            _duzenlenen.Ad = ad;
            _duzenlenen.AktifMi = SwPersonelAktif.IsToggled;

            bool Oku(string k, bool mevcut) => _yetkiSwitchler.TryGetValue(k, out var sw) ? sw.IsToggled : mevcut;
            _duzenlenen.YetkiSatisIade = Oku("YetkiSatisIade", _duzenlenen.YetkiSatisIade);
            _duzenlenen.YetkiTahsilat = Oku("YetkiTahsilat", _duzenlenen.YetkiTahsilat);
            _duzenlenen.YetkiKusuratSil = Oku("YetkiKusuratSil", _duzenlenen.YetkiKusuratSil);
            _duzenlenen.YetkiGecmisDegistir = Oku("YetkiGecmisDegistir", _duzenlenen.YetkiGecmisDegistir);
            _duzenlenen.YetkiKontrolRapor = Oku("YetkiKontrolRapor", _duzenlenen.YetkiKontrolRapor);
            _duzenlenen.YetkiMusteriYonetim = Oku("YetkiMusteriYonetim", _duzenlenen.YetkiMusteriYonetim);
            _duzenlenen.YetkiDevredenBorc = Oku("YetkiDevredenBorc", _duzenlenen.YetkiDevredenBorc);
            _duzenlenen.YetkiFiyatDegistir = Oku("YetkiFiyatDegistir", _duzenlenen.YetkiFiyatDegistir);
            _duzenlenen.YetkiZamYap = Oku("YetkiZamYap", _duzenlenen.YetkiZamYap);
            _duzenlenen.YetkiUrunYonetim = Oku("YetkiUrunYonetim", _duzenlenen.YetkiUrunYonetim);
            _duzenlenen.YetkiTezgahGelir = Oku("YetkiTezgahGelir", _duzenlenen.YetkiTezgahGelir);
            _duzenlenen.YetkiGelenUrun = Oku("YetkiGelenUrun", _duzenlenen.YetkiGelenUrun);
            _duzenlenen.YetkiTedarikciOdeme = Oku("YetkiTedarikciOdeme", _duzenlenen.YetkiTedarikciOdeme);
            _duzenlenen.YetkiTedarikciYonetim = Oku("YetkiTedarikciYonetim", _duzenlenen.YetkiTedarikciYonetim);
            _duzenlenen.YetkiTedarikciFiyat = Oku("YetkiTedarikciFiyat", _duzenlenen.YetkiTedarikciFiyat);
            _duzenlenen.YetkiKasaUrunYonetim = Oku("YetkiKasaUrunYonetim", _duzenlenen.YetkiKasaUrunYonetim);
            _duzenlenen.YetkiCalisan = Oku("YetkiCalisan", _duzenlenen.YetkiCalisan);
            _duzenlenen.YetkiGider = Oku("YetkiGider", _duzenlenen.YetkiGider);
            _duzenlenen.YetkiVeresiye = Oku("YetkiVeresiye", _duzenlenen.YetkiVeresiye);
            _duzenlenen.YetkiKasaKontrol = Oku("YetkiKasaKontrol", _duzenlenen.YetkiKasaKontrol);

            var (kaydedilen, msg) = await SupabaseSyncService.Instance.PersonelKaydetRpcAsync(_ayar, _duzenlenen);
            if (kaydedilen == null)
            {
                await DisplayAlertAsync("Hata", msg, "Tamam");
                return;
            }

            ModalYetki.IsVisible = false;
            DurumGoster($"{kaydedilen.Ad} yetkileri buluta kaydedildi.");
            await ListeyiYukleAsync();
        }
        finally
        {
            BtnYetkiKaydet.IsEnabled = true;
        }
    }

    private async Task KodYenileAsync(PersonelHesap p)
    {
        if (_ayar == null) return;
        bool onay = await DisplayAlertAsync(
            "Kodu Yenile",
            $"'{p.Ad}' için yeni kod üretilecek.\n\nEski kodla açık olan cihazın erişimi anında kesilir ve yeni kod yeni bir cihazdan girişe hazır hale gelir. Devam edilsin mi?",
            "Kodu Yenile",
            "İptal");
        if (!onay) return;

        var (yenilenen, msg) = await SupabaseSyncService.Instance.PersonelKodYenileRpcAsync(_ayar, p.SyncId);
        if (yenilenen == null)
        {
            DurumGoster(msg, hata: true);
            return;
        }

        await Clipboard.Default.SetTextAsync(yenilenen.Kod);
        await DisplayAlertAsync("Yeni Kod Hazır", $"{yenilenen.Ad} için yeni kod panoya kopyalandı:\n\n{yenilenen.Kod}", "Tamam");
        await ListeyiYukleAsync();
    }

    private async Task PersonelSilAsync(PersonelHesap p)
    {
        if (_ayar == null) return;
        bool onay = await DisplayAlertAsync(
            "Personeli Sil",
            $"'{p.Ad}' ({p.Kod}) silinecek ve bu kodla erişim kalıcı olarak kesilecek. Emin misiniz?",
            "Sil",
            "İptal");
        if (!onay) return;

        var (ok, msg) = await SupabaseSyncService.Instance.PersonelSilRpcAsync(_ayar, p.SyncId);
        if (!ok)
        {
            DurumGoster(msg, hata: true);
            return;
        }

        DurumGoster($"{p.Ad} silindi.");
        await ListeyiYukleAsync();
    }
}
