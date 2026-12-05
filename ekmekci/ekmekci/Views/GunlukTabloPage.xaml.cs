using System.Globalization;
using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;
using Microsoft.Maui.Controls.Shapes;

namespace ekmekci.Views;

[QueryProperty(nameof(SeciliGrupAdi), "grupAdi")]
public partial class GunlukTabloPage : ContentPage
{
    private string? _seciliGrupAdi;

    public string? SeciliGrupAdi
    {
        get => _seciliGrupAdi;
        set
        {
            _seciliGrupAdi = string.IsNullOrWhiteSpace(value) ? null : Uri.UnescapeDataString(value);
            BasligiGuncelle();
        }
    }

    private List<Urun> _urunler = new();
    private List<Musteri> _musteriler = new();
    private Dictionary<int, List<MusteriUrunAyar>> _musteriAyarlari = new();
    private List<MusteriFiyatGecmisi> _fiyatGecmisi = new();
    private List<GunlukSatis> _gunlukSatislar = new();
    private List<Tahsilat> _gunlukTahsilatlar = new();
    private Dictionary<int, decimal> _sonSatisToplamByMusteri = new();
    private Dictionary<int, decimal> _sonTahsilatToplamByMusteri = new();
    private string _sonTarihIso = DateTime.Today.ToString("yyyy-MM-dd");
    private IsletmeAyar? _isletmeAyar;
    private int _tabloVersiyonu;

    // Hücre giriş popup durumu
    private enum GirisTipi { Verilen, Iade, Tahsilat }
    private GirisTipi _aktifGirisTipi;
    private Musteri? _aktifMusteri;
    private Urun? _aktifUrun;
    private decimal _aktifBirimFiyat;
    private decimal _aktifGunlukTutar;
    private decimal _aktifToplamBorc;
    private decimal _aktifKusuratFarki;
    private List<int> _aktifSeferler = new();

    // Müşteri hızlı ayar popup durumu
    private Musteri? _ayarMusteri;
    private readonly Dictionary<int, (Switch AktifSw, CheckBox IadeCb, Entry FiyatEntry)> _ayarKontrolleri = new();

    public GunlukTabloPage() : this(null) { }

    public GunlukTabloPage(string? grupAdi)
    {
        InitializeComponent();
        _seciliGrupAdi = grupAdi;
        BasligiGuncelle();

        TarihSecici.Date = DateTime.Today;
    }

    private void BasligiGuncelle()
    {
        bool tumu = string.IsNullOrWhiteSpace(_seciliGrupAdi)
                    || _seciliGrupAdi == "Tüm Gruplar"
                    || _seciliGrupAdi == "Tüm Müşteriler";
        Title = tumu ? "Günlük Tablo" : $"Günlük Tablo — {_seciliGrupAdi}";
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await TabloyuYukleVeCizAsync();
    }

    private string SeciliTarihIso => (TarihSecici.Date ?? DateTime.Today).ToString("yyyy-MM-dd");

    private void OnOncekiGunClicked(object? sender, EventArgs e)
        => TarihSecici.Date = (TarihSecici.Date ?? DateTime.Today).AddDays(-1);

    private void OnSonrakiGunClicked(object? sender, EventArgs e)
        => TarihSecici.Date = (TarihSecici.Date ?? DateTime.Today).AddDays(1);

    private async void OnTarihSecildi(object? sender, DateChangedEventArgs e)
        => await TabloyuYukleVeCizAsync();

    private void OnDukkanAraDegisti(object? sender, TextChangedEventArgs e)
        => TabloyuCiz(_sonTarihIso, _sonSatisToplamByMusteri, _sonTahsilatToplamByMusteri);

    private async Task TabloyuYukleVeCizAsync()
    {
        int versiyon = ++_tabloVersiyonu;
        string tarih = SeciliTarihIso;

        var urunler = await DatabaseService.Instance.UrunleriGetirAsync(sadeceAktif: true);
        var tumMusteriler = await DatabaseService.Instance.MusterileriGetirAsync(sadeceAktif: true);

        List<Musteri> musteriler;
        if (!string.IsNullOrWhiteSpace(_seciliGrupAdi)
            && _seciliGrupAdi != "Tüm Gruplar"
            && _seciliGrupAdi != "Tüm Müşteriler")
        {
            var gruplar = await DatabaseService.Instance.MusteriGruplariniGetirAsync();
            var grup = gruplar.FirstOrDefault(g => g.Ad == _seciliGrupAdi);
            musteriler = grup != null ? tumMusteriler.Where(m => m.GrupId == grup.Id).ToList() : tumMusteriler;
        }
        else
        {
            musteriler = tumMusteriler;
        }

        var musteriAyarlari = new Dictionary<int, List<MusteriUrunAyar>>();
        foreach (var m in musteriler)
            musteriAyarlari[m.Id] = await DatabaseService.Instance.MusteriUrunAyarlariniGetirAsync(m.Id);

        var gunlukSatislar = await DatabaseService.Instance.GunlukSatislariGetirAsync(tarih);
        var gunlukTahsilatlar = await DatabaseService.Instance.GunlukTahsilatlariGetirAsync(tarih);
        var tumSatislar = await DatabaseService.Instance.TumSatislariTariheKadarGetirAsync(tarih);
        var tumTahsilatlar = await DatabaseService.Instance.TumTahsilatlariTariheKadarGetirAsync(tarih);
        var fiyatGecmisi = await DatabaseService.Instance.TumMusteriFiyatGecmisiniGetirAsync();
        var isletmeAyar = await DatabaseService.Instance.IsletmeAyarGetirAsync();

        if (versiyon != _tabloVersiyonu) return;

        _urunler = urunler;
        _musteriler = musteriler;
        _musteriAyarlari = musteriAyarlari;
        _fiyatGecmisi = fiyatGecmisi;
        _isletmeAyar = isletmeAyar;
        _gunlukSatislar = gunlukSatislar;
        _gunlukTahsilatlar = gunlukTahsilatlar;

        var satisToplamByMusteri = tumSatislar
            .GroupBy(s => s.MusteriId)
            .ToDictionary(g => g.Key, g => g.Sum(x =>
            {
                decimal bf = x.BirimFiyat;
                if (bf <= 0 && musteriAyarlari.TryGetValue(x.MusteriId, out var aList))
                {
                    decimal ozel = aList.FirstOrDefault(a => a.UrunId == x.UrunId)?.OzelFiyat ?? 0;
                    bf = DatabaseService.GecerliFiyatBul(fiyatGecmisi, x.MusteriId, x.UrunId, x.Tarih, ozel);
                }
                return (x.VerilenAdet - x.IadeAdet) * bf;
            }));

        var tahsilatToplamByMusteri = tumTahsilatlar
            .GroupBy(t => t.MusteriId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.CariDusum));

        _sonTarihIso = tarih;
        _sonSatisToplamByMusteri = satisToplamByMusteri;
        _sonTahsilatToplamByMusteri = tahsilatToplamByMusteri;

        TabloyuCiz(tarih, satisToplamByMusteri, tahsilatToplamByMusteri);
    }

    private void TabloyuCiz(
        string tarihIso,
        Dictionary<int, decimal> satisToplamByMusteri,
        Dictionary<int, decimal> tahsilatToplamByMusteri)
    {
        TabloGrid.Children.Clear();
        TabloGrid.RowDefinitions.Clear();
        TabloGrid.ColumnDefinitions.Clear();

        string arama = EntryDukkanAra?.Text?.Trim() ?? "";
        var gorunurMusteriler = string.IsNullOrWhiteSpace(arama)
            ? _musteriler
            : _musteriler.Where(m => m.Ad.Contains(arama, StringComparison.CurrentCultureIgnoreCase)).ToList();

        if (_musteriler.Count == 0)
        {
            TabloGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = 320 });
            TabloGrid.RowDefinitions.Add(new RowDefinition { Height = 60 });
            TabloGrid.Add(new Label
            {
                Text = "Henüz müşteri eklenmemiş. Önce Müşteri Yönetimi'nden dükkan ekleyin.",
                TextColor = Color.FromArgb("#9E9E9E"),
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            }, 0, 0);
            LblGunToplamAlinan.Text = "0 ₺";
            return;
        }

        if (gorunurMusteriler.Count == 0)
        {
            TabloGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = 320 });
            TabloGrid.RowDefinitions.Add(new RowDefinition { Height = 60 });
            TabloGrid.Add(new Label
            {
                Text = $"'{arama}' ile eşleşen dükkan bulunamadı.",
                TextColor = Color.FromArgb("#9AA3B2"),
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            }, 0, 0);
            LblGunToplamAlinan.Text = $"{ParaFormat.Sayi(_gunlukTahsilatlar.Sum(t => t.Tutar))} ₺";
            return;
        }

        // Sütunlar: Dükkan Adı + [Her Ürün] + Toplam + Alınan + Top. Borç
        TabloGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = 130 }); // Dükkan Adı
        foreach (var _ in _urunler)
            TabloGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = 120 }); // Ürün sütunu
        TabloGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = 92 });  // Gün Toplam
        TabloGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = 115 }); // Alınan
        TabloGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = 105 }); // Top. Borç

        TabloGrid.RowDefinitions.Add(new RowDefinition { Height = 44 }); // Başlık
        foreach (var _ in gorunurMusteriler)
            TabloGrid.RowDefinitions.Add(new RowDefinition { Height = 48 });

        // Başlık satırı
        int col = 0;
        BaslikHucreEkle("Dükkan Adı", col++);
        foreach (var u in _urunler)
            BaslikHucreEkle(u.Ad, col++);
        BaslikHucreEkle("Toplam", col++);
        BaslikHucreEkle("Alınan", col++);
        BaslikHucreEkle("Top. Borç", col);

        decimal genelToplamAlinan = _gunlukTahsilatlar.Sum(t => t.Tutar);

        for (int r = 0; r < gorunurMusteriler.Count; r++)
        {
            var musteri = gorunurMusteriler[r];
            int row = r + 1;
            int c = 0;

            var ayarlar = _musteriAyarlari.TryGetValue(musteri.Id, out var a) ? a : new List<MusteriUrunAyar>();

            // 1. Dükkan Adı (Tıklayınca Müşteri Hızlı Ayar açılır)
            var dukkanBorder = new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                StrokeThickness = 0,
                Padding = new Thickness(10, 4),
                Content = new Label
                {
                    Text = musteri.Ad,
                    TextColor = Color.FromArgb("#90CAF9"),
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    VerticalTextAlignment = TextAlignment.Center,
                    LineBreakMode = LineBreakMode.TailTruncation
                }
            };
            var dukkanTap = new TapGestureRecognizer();
            dukkanTap.Tapped += async (s, e) =>
            {
                await UiAnimasyon.TiklamaEfektiAsync(dukkanBorder);
                MusteriHizliAyarAc(musteri);
            };
            dukkanBorder.GestureRecognizers.Add(dukkanTap);
            TabloGrid.Add(dukkanBorder, c++, row);

            decimal gunlukTutar = 0;

            // 2. Ürün Sütunları
            foreach (var urun in _urunler)
            {
                var ayar = ayarlar.FirstOrDefault(x => x.UrunId == urun.Id);
                var satis = _gunlukSatislar.FirstOrDefault(x => x.MusteriId == musteri.Id && x.UrunId == urun.Id);

                bool aktif = ayar?.AktifMi ?? false;
                bool iadeVar = ayar?.IadeAlinirMi ?? false;
                decimal gecerliFiyat = DatabaseService.GecerliFiyatBul(_fiyatGecmisi, musteri.Id, urun.Id, tarihIso, ayar?.OzelFiyat ?? 0);
                decimal fiyat = (satis != null && satis.BirimFiyat > 0) ? satis.BirimFiyat : gecerliFiyat;

                if (!aktif && satis == null)
                {
                    // Pasif ürün hücresi
                    TabloGrid.Add(new Border
                    {
                        BackgroundColor = Color.FromArgb("#1C1F26"),
                        StrokeThickness = 0,
                        Content = new Label
                        {
                            Text = "—",
                            TextColor = Color.FromArgb("#4E5666"),
                            HorizontalTextAlignment = TextAlignment.Center,
                            VerticalTextAlignment = TextAlignment.Center
                        }
                    }, c++, row);
                    continue;
                }

                int verilen = satis?.VerilenAdet ?? 0;
                int iade = satis?.IadeAdet ?? 0;
                gunlukTutar += (verilen - iade) * fiyat;

                string verilenMetin = !string.IsNullOrWhiteSpace(satis?.VerilenDetay)
                    ? satis.VerilenDetay
                    : (verilen > 0 ? verilen.ToString() : "");

                if (iadeVar)
                {
                    // İadeli iç içe hücre (Sol: İade, Sağ: Verilen)
                    var icGrid = new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = 40 },
                            new ColumnDefinition { Width = GridLength.Star }
                        },
                        ColumnSpacing = 1,
                        BackgroundColor = Color.FromArgb("#232833")
                    };

                    var iadeBorder = new Border
                    {
                        BackgroundColor = Color.FromArgb("#3D1C22"),
                        StrokeThickness = 0,
                        Content = new Label
                        {
                            Text = iade > 0 ? iade.ToString() : "0",
                            TextColor = iade > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#7D4A50"),
                            FontSize = 12,
                            FontAttributes = FontAttributes.Bold,
                            HorizontalTextAlignment = TextAlignment.Center,
                            VerticalTextAlignment = TextAlignment.Center
                        }
                    };
                    var iadeTap = new TapGestureRecognizer();
                    iadeTap.Tapped += (s, e) => GirisPopupAc(GirisTipi.Iade, musteri, urun, fiyat, iade.ToString());
                    iadeBorder.GestureRecognizers.Add(iadeTap);

                    var verilenBorder = new Border
                    {
                        BackgroundColor = Color.FromArgb("#15181E"),
                        StrokeThickness = 0,
                        Padding = new Thickness(2, 0),
                        Content = new Label
                        {
                            Text = verilenMetin,
                            TextColor = Color.FromArgb("#F5F7FA"),
                            FontSize = verilenMetin.Length > 8 ? 11 : (verilenMetin.Contains('+') ? 12 : 14),
                            FontAttributes = FontAttributes.Bold,
                            HorizontalTextAlignment = TextAlignment.Center,
                            VerticalTextAlignment = TextAlignment.Center,
                            LineBreakMode = LineBreakMode.TailTruncation
                        }
                    };
                    var verilenTap = new TapGestureRecognizer();
                    verilenTap.Tapped += (s, e) => GirisPopupAc(GirisTipi.Verilen, musteri, urun, fiyat, verilen > 0 ? verilen.ToString() : "");
                    verilenBorder.GestureRecognizers.Add(verilenTap);

                    icGrid.Add(iadeBorder, 0, 0);
                    icGrid.Add(verilenBorder, 1, 0);
                    TabloGrid.Add(icGrid, c++, row);
                }
                else
                {
                    // Sadece Verilen hücresi
                    var verilenBorder = new Border
                    {
                        BackgroundColor = Color.FromArgb("#15181E"),
                        StrokeThickness = 0,
                        Padding = new Thickness(2, 0),
                        Content = new Label
                        {
                            Text = verilenMetin,
                            TextColor = Color.FromArgb("#F5F7FA"),
                            FontSize = verilenMetin.Length > 10 ? 11 : (verilenMetin.Contains('+') ? 12 : 14),
                            FontAttributes = FontAttributes.Bold,
                            HorizontalTextAlignment = TextAlignment.Center,
                            VerticalTextAlignment = TextAlignment.Center,
                            LineBreakMode = LineBreakMode.TailTruncation
                        }
                    };
                    var verilenTap = new TapGestureRecognizer();
                    verilenTap.Tapped += (s, e) => GirisPopupAc(GirisTipi.Verilen, musteri, urun, fiyat, verilen > 0 ? verilen.ToString() : "");
                    verilenBorder.GestureRecognizers.Add(verilenTap);
                    TabloGrid.Add(verilenBorder, c++, row);
                }
            }

            // 3. Günlük Toplam
            TabloGrid.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                StrokeThickness = 0,
                Content = new Label
                {
                    Text = $"{ParaFormat.Sayi(gunlukTutar)} ₺",
                    TextColor = Color.FromArgb("#90CAF9"),
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                }
            }, c++, row);

            // 4. Alınan (Tahsilat - Aynı gün hem Nakit hem IBAN destekli)
            var musteriTahsilatlari = _gunlukTahsilatlar.Where(x => x.MusteriId == musteri.Id).ToList();
            decimal nakitAlinan = musteriTahsilatlari.Where(x => x.OdemeTipi != "IBAN").Sum(x => x.Tutar);
            decimal ibanAlinan = musteriTahsilatlari.Where(x => x.OdemeTipi == "IBAN").Sum(x => x.Tutar);
            decimal gunKusurat = musteriTahsilatlari.Sum(x => x.KusuratSilinen);
            decimal alinan = nakitAlinan + ibanAlinan;

            string tipEk = (nakitAlinan > 0, ibanAlinan > 0) switch
            {
                (true, true) => " (N+İ)",
                (false, true) => " (İ)",
                _ => ""
            };
            string kusuratEk = gunKusurat > 0 ? $" (-{ParaFormat.Sayi(gunKusurat)})" : "";
            string alinanMetin = alinan > 0 || gunKusurat > 0 ? $"{ParaFormat.Sayi(alinan)} ₺{tipEk}{kusuratEk}" : "—";

            var alinanBorder = new Border
            {
                BackgroundColor = Color.FromArgb("#152B1E"),
                StrokeThickness = 0,
                Content = new Label
                {
                    Text = alinanMetin,
                    TextColor = Color.FromArgb("#81C784"),
                    FontSize = tipEk == " (N+İ)" ? 12 : 13,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                }
            };
            var alinanTap = new TapGestureRecognizer();
            alinanTap.Tapped += (s, e) =>
            {
                GirisPopupAc(GirisTipi.Tahsilat, musteri, null, 0, "");
            };
            alinanBorder.GestureRecognizers.Add(alinanTap);
            TabloGrid.Add(alinanBorder, c++, row);

            // 5. Toplam Borç (Seçilen güne kadarki gerçek bakiye)
            decimal guncelBorc = ParaFormat.Yuvarla(musteri.DevredenBorc
                                 + (satisToplamByMusteri.TryGetValue(musteri.Id, out var sTop) ? sTop : 0)
                                 - (tahsilatToplamByMusteri.TryGetValue(musteri.Id, out var tTop) ? tTop : 0));
            TabloGrid.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                StrokeThickness = 0,
                Content = new Label
                {
                    Text = $"{ParaFormat.Sayi(guncelBorc)} ₺",
                    TextColor = guncelBorc > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#81C784"),
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                }
            }, c, row);
        }

        LblGunToplamAlinan.Text = $"{ParaFormat.Sayi(genelToplamAlinan)} ₺";
    }

    private void BaslikHucreEkle(string metin, int col)
    {
        TabloGrid.Add(new Border
        {
            BackgroundColor = Color.FromArgb("#1E2430"),
            StrokeThickness = 0,
            Padding = new Thickness(6, 4),
            Content = new Label
            {
                Text = metin,
                TextColor = Color.FromArgb("#E2E8F0"),
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.TailTruncation
            }
        }, col, 0);
    }

    private bool ServisciMi => _isletmeAyar?.Rol == "Servisci";
    private bool GecmisGunMu(string tarihIso) => string.CompareOrdinal(tarihIso, DateTime.Today.ToString("yyyy-MM-dd")) < 0;

    // --- SAYI & TAHSİLAT GİRİŞ POPUP ---
    private async void GirisPopupAc(GirisTipi tip, Musteri musteri, Urun? urun, decimal birimFiyat, string mevcutDeger)
    {
        if (ServisciMi && GecmisGunMu(SeciliTarihIso) && !(_isletmeAyar?.YetkiGecmisDegistir ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Geçmiş gün kayıtlarını değiştirme yetkiniz kapalı. Patron Servisçi Kontrol ekranından açabilir.", "Tamam");
            return;
        }
        if (ServisciMi && (tip == GirisTipi.Verilen || tip == GirisTipi.Iade) && !(_isletmeAyar?.YetkiSatisIade ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Günlük satış / iade giriş yetkiniz kapalı.", "Tamam");
            return;
        }
        if (ServisciMi && tip == GirisTipi.Tahsilat && !(_isletmeAyar?.YetkiTahsilat ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Tahsilat (ödeme) giriş yetkiniz kapalı.", "Tamam");
            return;
        }

        _aktifGirisTipi = tip;
        _aktifMusteri = musteri;
        _aktifUrun = urun;
        _aktifBirimFiyat = birimFiyat;

        LblGirisBaslik.Text = tip switch
        {
            GirisTipi.Verilen => $"{musteri.Ad} — {urun?.Ad} (Sefer Ekle)",
            GirisTipi.Iade => $"{musteri.Ad} — {urun?.Ad} (İade)",
            _ => $"{musteri.Ad} — Tahsilat (₺)"
        };

        bool tahsilatMi = tip == GirisTipi.Tahsilat;
        TekDegerWrapper.IsVisible = !tahsilatMi;
        OdemeTipiPanel.IsVisible = tahsilatMi;
        SeferlerScroll.IsVisible = tip == GirisTipi.Verilen;

        if (tahsilatMi)
        {
            var mTah = _gunlukTahsilatlar.Where(x => x.MusteriId == musteri.Id).ToList();
            decimal nakit = mTah.Where(x => x.OdemeTipi != "IBAN").Sum(x => x.Tutar);
            decimal iban = mTah.Where(x => x.OdemeTipi == "IBAN").Sum(x => x.Tutar);
            decimal mevcutCariDusum = mTah.Sum(x => x.CariDusum);

            // Bugünkü tutar ve bugün ödeme öncesi toplam borç
            decimal gunlukTutar = 0;
            var ayarList = _musteriAyarlari.TryGetValue(musteri.Id, out var aL) ? aL : new List<MusteriUrunAyar>();
            foreach (var s in _gunlukSatislar.Where(x => x.MusteriId == musteri.Id))
            {
                decimal bf = s.BirimFiyat > 0
                    ? s.BirimFiyat
                    : DatabaseService.GecerliFiyatBul(_fiyatGecmisi, musteri.Id, s.UrunId, SeciliTarihIso, ayarList.FirstOrDefault(a => a.UrunId == s.UrunId)?.OzelFiyat ?? 0);
                gunlukTutar += (s.VerilenAdet - s.IadeAdet) * bf;
            }
            _aktifGunlukTutar = ParaFormat.Yuvarla(gunlukTutar);

            decimal guncelBorc = musteri.DevredenBorc
                + (_sonSatisToplamByMusteri.TryGetValue(musteri.Id, out var sT) ? sT : 0)
                - (_sonTahsilatToplamByMusteri.TryGetValue(musteri.Id, out var tT) ? tT : 0);
            _aktifToplamBorc = ParaFormat.Yuvarla(guncelBorc + mevcutCariDusum);

            LblTahsilatHesapBilgi.Text = $"Bugünkü hesap: {ParaFormat.Tl(_aktifGunlukTutar)}  •  Ödeme öncesi toplam borç: {ParaFormat.Tl(_aktifToplamBorc)}";

            EntryTahsilatNakit.Text = ParaFormat.GirisMetni(nakit);
            EntryTahsilatIban.Text = ParaFormat.GirisMetni(iban);
            KusuratButonuGuncelle();
            BtnGirisKaydet.Text = "Kaydet";
            GirisPopupOverlay.IsVisible = true;
            EntryTahsilatNakit.Focus();
            return;
        }

        if (tip == GirisTipi.Verilen && urun != null)
        {
            var mevcut = _gunlukSatislar.FirstOrDefault(x => x.MusteriId == musteri.Id && x.UrunId == urun.Id);
            _aktifSeferler = SeferleriCoz(mevcut);
            SeferListesiniCiz();
            EntryGirisDeger.Text = string.Empty;
            EntryGirisDeger.Placeholder = "Yeni sefer adedi...";
            BtnGirisKaydet.Text = "+ Ekle";
        }
        else
        {
            EntryGirisDeger.Text = mevcutDeger;
            EntryGirisDeger.Placeholder = "0";
            BtnGirisKaydet.Text = "Kaydet";
        }

        GirisPopupOverlay.IsVisible = true;
        EntryGirisDeger.Focus();
    }

    private static List<int> SeferleriCoz(GunlukSatis? satis)
    {
        var liste = new List<int>();
        if (satis == null) return liste;

        if (!string.IsNullOrWhiteSpace(satis.VerilenDetay))
        {
            foreach (var parca in satis.VerilenDetay.Split('+', StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(parca.Trim(), out int adet) && adet > 0)
                    liste.Add(adet);
            }
        }
        else if (satis.VerilenAdet > 0)
        {
            liste.Add(satis.VerilenAdet);
        }

        return liste;
    }

    private void SeferListesiniCiz()
    {
        SeferlerPanel.Children.Clear();

        if (_aktifSeferler.Count == 0)
        {
            SeferlerPanel.Children.Add(new Label
            {
                Text = "Henüz sefer girilmedi.",
                TextColor = Color.FromArgb("#888888"),
                FontSize = 12,
                HorizontalTextAlignment = TextAlignment.Center
            });
            return;
        }

        for (int i = 0; i < _aktifSeferler.Count; i++)
        {
            int index = i;
            int adet = _aktifSeferler[i];

            var satir = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                }
            };

            satir.Add(new Label
            {
                Text = $"{index + 1}. Sefer:  {adet} adet",
                TextColor = Color.FromArgb("#F5F7FA"),
                FontSize = 13,
                VerticalOptions = LayoutOptions.Center
            }, 0, 0);

            var btnSil = new Button
            {
                Text = "✕",
                BackgroundColor = Color.FromArgb("#3D1C22"),
                TextColor = Color.FromArgb("#F28B82"),
                FontSize = 12,
                WidthRequest = 32,
                HeightRequest = 28,
                Padding = 0,
                CornerRadius = 8
            };
            btnSil.Clicked += async (s, e) =>
            {
                _aktifSeferler.RemoveAt(index);
                await AktifSeferleriKaydetAsync();
                SeferListesiniCiz();
            };

            satir.Add(btnSil, 1, 0);
            SeferlerPanel.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(12, 6),
                Content = satir
            });
        }

        SeferlerPanel.Children.Add(new Label
        {
            Text = $"Toplam: {_aktifSeferler.Sum()} adet",
            TextColor = Color.FromArgb("#90CAF9"),
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.End
        });
    }

    private async Task AktifSeferleriKaydetAsync()
    {
        if (_aktifMusteri == null || _aktifUrun == null) return;

        string tarih = SeciliTarihIso;
        var mevcut = _gunlukSatislar.FirstOrDefault(x => x.MusteriId == _aktifMusteri.Id && x.UrunId == _aktifUrun.Id);
        int eskiVerilen = mevcut?.VerilenAdet ?? 0;
        int yeniVerilen = _aktifSeferler.Sum();
        int iade = mevcut?.IadeAdet ?? 0;

        await DatabaseService.Instance.GunlukSatisKaydetAsync(new GunlukSatis
        {
            Tarih = tarih,
            MusteriId = _aktifMusteri.Id,
            UrunId = _aktifUrun.Id,
            VerilenAdet = yeniVerilen,
            VerilenDetay = string.Join("+", _aktifSeferler),
            IadeAdet = iade,
            BirimFiyat = _aktifBirimFiyat
        });

        if (eskiVerilen != yeniVerilen)
        {
            await DatabaseService.Instance.IslemLoglaAsync(
                "Servis",
                "Satış",
                $"{_aktifMusteri.Ad} — {_aktifUrun.Ad}",
                $"Verilen: {eskiVerilen} adet",
                $"Verilen: {yeniVerilen} adet ({ParaFormat.Tl(_aktifBirimFiyat)})",
                hedefTarihIso: tarih,
                kritikMi: ServisciMi && GecmisGunMu(tarih));
        }

        SupabaseSyncService.Instance.ArkaPlandaEsitle();
        await TabloyuYukleVeCizAsync();
    }

    private void OnTahsilatMetinDegisti(object? sender, TextChangedEventArgs e)
        => KusuratButonuGuncelle();

    private void KusuratButonuGuncelle()
    {
        if (BtnKusuratSilKaydet == null) return;
        decimal nakit = Math.Max(0, ParaFormat.Oku(EntryTahsilatNakit?.Text));
        decimal iban = Math.Max(0, ParaFormat.Oku(EntryTahsilatIban?.Text));
        decimal girilen = ParaFormat.Yuvarla(nakit + iban);

        decimal farkGun = ParaFormat.Yuvarla(_aktifGunlukTutar - girilen);
        decimal farkToplam = ParaFormat.Yuvarla(_aktifToplamBorc - girilen);
        decimal fark = (girilen > 0 && _aktifGunlukTutar > 0 && farkGun > 0 && farkGun <= 5m)
            ? farkGun
            : (girilen > 0 && _aktifToplamBorc > 0 && farkToplam > 0 && farkToplam <= 5m ? farkToplam : 0m);

        bool yetkili = !ServisciMi || (_isletmeAyar?.YetkiKusuratSil ?? true);
        _aktifKusuratFarki = yetkili ? fark : 0m;

        bool aktif = _aktifKusuratFarki > 0;
        BtnKusuratSilKaydet.IsEnabled = aktif;
        BtnKusuratSilKaydet.Opacity = aktif ? 1.0 : 0.35;
        BtnKusuratSilKaydet.BackgroundColor = Color.FromArgb(aktif ? "#D97706" : "#2A2F3A");
        BtnKusuratSilKaydet.Text = aktif
            ? $"{ParaFormat.Tl(_aktifKusuratFarki)} Küsüratı Sil & Kaydet"
            : (!yetkili ? "Küsürat Silme Yetkisi Kapalı" : "Küsüratı Sil & Kaydet (fark ≤ 5 ₺)");
    }

    private async void OnKusuratSilKaydetClicked(object? sender, EventArgs e)
    {
        if (_aktifMusteri == null || _aktifKusuratFarki <= 0) return;
        await TahsilatKaydetAsync(_aktifKusuratFarki);
    }

    private async Task TahsilatKaydetAsync(decimal kusuratSilinen)
    {
        if (_aktifMusteri == null) return;
        string tarih = SeciliTarihIso;
        decimal nakit = Math.Max(0, ParaFormat.Oku(EntryTahsilatNakit.Text));
        decimal iban = Math.Max(0, ParaFormat.Oku(EntryTahsilatIban.Text));

        var eskiTah = _gunlukTahsilatlar.Where(x => x.MusteriId == _aktifMusteri.Id).ToList();
        decimal eskiNakit = eskiTah.Where(x => x.OdemeTipi != "IBAN").Sum(x => x.Tutar);
        decimal eskiIban = eskiTah.Where(x => x.OdemeTipi == "IBAN").Sum(x => x.Tutar);
        decimal eskiKusurat = eskiTah.Sum(x => x.KusuratSilinen);

        await DatabaseService.Instance.GunlukTahsilatNakitIbanKaydetAsync(tarih, _aktifMusteri.Id, nakit, iban, kusuratSilinen);

        if (eskiNakit != nakit || eskiIban != iban || eskiKusurat != kusuratSilinen)
        {
            string kusuratNot = kusuratSilinen > 0 ? $" + {ParaFormat.Tl(kusuratSilinen)} küsürat silindi" : "";
            string eskiKusuratNot = eskiKusurat > 0 ? $" + {ParaFormat.Tl(eskiKusurat)} küsürat" : "";
            await DatabaseService.Instance.IslemLoglaAsync(
                "Servis",
                kusuratSilinen > 0 ? "Küsürat" : "Tahsilat",
                _aktifMusteri.Ad,
                $"Nakit {ParaFormat.TlBitisik(eskiNakit)} / IBAN {ParaFormat.TlBitisik(eskiIban)}{eskiKusuratNot}",
                $"Nakit {ParaFormat.TlBitisik(nakit)} / IBAN {ParaFormat.TlBitisik(iban)}{kusuratNot}",
                hedefTarihIso: tarih,
                kritikMi: kusuratSilinen > 0 || (ServisciMi && GecmisGunMu(tarih)));
        }

        SupabaseSyncService.Instance.ArkaPlandaEsitle();
        GirisPopupOverlay.IsVisible = false;
        await TabloyuYukleVeCizAsync();
    }

    private void OnGirisIptalClicked(object? sender, EventArgs e)
        => GirisPopupOverlay.IsVisible = false;

    private async void OnGirisKaydetClicked(object? sender, EventArgs e)
    {
        if (_aktifMusteri == null) return;

        string tarih = SeciliTarihIso;

        if (_aktifGirisTipi == GirisTipi.Tahsilat)
        {
            await TahsilatKaydetAsync(0m);
            return;
        }

        ParaFormat.TryOku(EntryGirisDeger.Text, out decimal deger);

        if (_aktifGirisTipi == GirisTipi.Iade && _aktifUrun != null)
        {
            var mevcut = _gunlukSatislar.FirstOrDefault(x => x.MusteriId == _aktifMusteri.Id && x.UrunId == _aktifUrun.Id);
            int eskiIade = mevcut?.IadeAdet ?? 0;
            int yeniIade = Math.Max(0, (int)deger);

            await DatabaseService.Instance.GunlukSatisKaydetAsync(new GunlukSatis
            {
                Tarih = tarih,
                MusteriId = _aktifMusteri.Id,
                UrunId = _aktifUrun.Id,
                VerilenAdet = mevcut?.VerilenAdet ?? 0,
                VerilenDetay = mevcut?.VerilenDetay ?? string.Empty,
                IadeAdet = yeniIade,
                BirimFiyat = _aktifBirimFiyat
            });

            if (eskiIade != yeniIade)
            {
                await DatabaseService.Instance.IslemLoglaAsync(
                    "Servis",
                    "İade",
                    $"{_aktifMusteri.Ad} — {_aktifUrun.Ad}",
                    $"İade: {eskiIade} adet",
                    $"İade: {yeniIade} adet",
                    hedefTarihIso: tarih,
                    kritikMi: ServisciMi && GecmisGunMu(tarih));
            }

            SupabaseSyncService.Instance.ArkaPlandaEsitle();
            GirisPopupOverlay.IsVisible = false;
            await TabloyuYukleVeCizAsync();
        }
        else if (_aktifGirisTipi == GirisTipi.Verilen && _aktifUrun != null)
        {
            int yeniSefer = (int)deger;
            if (yeniSefer > 0)
            {
                _aktifSeferler.Add(yeniSefer);
                await AktifSeferleriKaydetAsync();
                EntryGirisDeger.Text = string.Empty;
                SeferListesiniCiz();
                EntryGirisDeger.Focus();
            }
            else
            {
                GirisPopupOverlay.IsVisible = false;
            }
        }
    }

    // --- MÜŞTERİ HIZLI AYAR POPUP (Dükkan adına tıklayınca açılır) ---
    private void MusteriHizliAyarAc(Musteri musteri)
    {
        bool musteriYetkili = !ServisciMi || (_isletmeAyar?.YetkiMusteriYonetim ?? true);
        bool fiyatYetkili = !ServisciMi || (_isletmeAyar?.YetkiFiyatDegistir ?? true);
        if (!musteriYetkili && !fiyatYetkili)
        {
            _ = DisplayAlertAsync("Yetki Kapalı", "Dükkan ürün ve fiyat ayarlarını değiştirme yetkiniz kapalı.", "Tamam");
            return;
        }

        _ayarMusteri = musteri;
        LblMusteriAyarBaslik.Text = $"{musteri.Ad} — Ürün Ayarları";
        MusteriAyarUrunContainer.Children.Clear();
        _ayarKontrolleri.Clear();

        var mevcutAyarlar = _musteriAyarlari.TryGetValue(musteri.Id, out var a) ? a : new List<MusteriUrunAyar>();

        foreach (var urun in _urunler)
        {
            var mevcut = mevcutAyarlar.FirstOrDefault(x => x.UrunId == urun.Id);
            bool aktif = mevcut?.AktifMi ?? false;
            bool iade = mevcut?.IadeAlinirMi ?? false;
            decimal fiyat = DatabaseService.GecerliFiyatBul(_fiyatGecmisi, musteri.Id, urun.Id, DateTime.Today.ToString("yyyy-MM-dd"), mevcut?.OzelFiyat ?? 0);

            var satir = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = 76 }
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

            bool fiyatDegistirebilir = !ServisciMi || (_isletmeAyar?.YetkiFiyatDegistir ?? true);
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

            MusteriAyarUrunContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(8, 5),
                Content = satir
            });
            _ayarKontrolleri[urun.Id] = (sw, cbIade, entry);
        }

        MusteriAyarPopupOverlay.IsVisible = true;
    }

    private void OnMusteriAyarIptalClicked(object? sender, EventArgs e)
        => MusteriAyarPopupOverlay.IsVisible = false;

    private async void OnMusteriAyarKaydetClicked(object? sender, EventArgs e)
    {
        if (_ayarMusteri == null) return;

        bool fiyatDegistirebilir = !ServisciMi || (_isletmeAyar?.YetkiFiyatDegistir ?? true);
        bool musteriYetkili = !ServisciMi || (_isletmeAyar?.YetkiMusteriYonetim ?? true);
        if (!fiyatDegistirebilir && !musteriYetkili) return;

        var mevcutListe = _musteriAyarlari.TryGetValue(_ayarMusteri.Id, out var m) ? m : new List<MusteriUrunAyar>();

        var yeniAyarlar = new List<MusteriUrunAyar>();
        foreach (var urun in _urunler)
        {
            if (!_ayarKontrolleri.TryGetValue(urun.Id, out var k)) continue;
            var eski = mevcutListe.FirstOrDefault(x => x.UrunId == urun.Id);
            ParaFormat.TryOku(k.FiyatEntry.Text, out decimal fiyat);
            decimal eskiFiyat = eski?.OzelFiyat ?? 0;
            decimal kayitFiyat = fiyatDegistirebilir ? Math.Max(0, fiyat) : eskiFiyat;
            bool aktifMi = musteriYetkili ? k.AktifSw.IsToggled : (eski?.AktifMi ?? false);
            bool iadeMi = musteriYetkili ? (aktifMi && k.IadeCb.IsChecked) : (eski?.IadeAlinirMi ?? false);

            yeniAyarlar.Add(new MusteriUrunAyar
            {
                UrunId = urun.Id,
                AktifMi = aktifMi,
                IadeAlinirMi = iadeMi,
                OzelFiyat = aktifMi ? kayitFiyat : 0
            });

            if (fiyatDegistirebilir && aktifMi && eskiFiyat != kayitFiyat)
            {
                await DatabaseService.Instance.IslemLoglaAsync(
                    "Servis", "Fiyat", $"{_ayarMusteri.Ad} — {urun.Ad}",
                    ParaFormat.Tl(eskiFiyat), ParaFormat.Tl(kayitFiyat), kritikMi: true);
            }
        }

        var fiyatsizAktifler = yeniAyarlar
            .Where(a => a.AktifMi && a.OzelFiyat <= 0)
            .Select(a => _urunler.FirstOrDefault(u => u.Id == a.UrunId)?.Ad ?? "Ürün")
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

        await DatabaseService.Instance.MusteriUrunAyarlariniKaydetAsync(_ayarMusteri.Id, yeniAyarlar);
        MusteriAyarPopupOverlay.IsVisible = false;
        await TabloyuYukleVeCizAsync();
    }
}