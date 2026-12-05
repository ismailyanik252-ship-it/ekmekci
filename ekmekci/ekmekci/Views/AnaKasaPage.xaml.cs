using System.Globalization;
using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;
using Microsoft.Maui.Controls.Shapes;

namespace ekmekci.Views;

[QueryProperty(nameof(BaslangicSekme), "sekme")]
public partial class AnaKasaPage : ContentPage
{
    private enum KasaSekme { GunlukKasa, GelenUrun, Calisanlar, Giderler, Veresiye }
    private enum GelenGirisTipi { Gelen, Iade, Odeme }

    private KasaSekme _aktifSekme = KasaSekme.GunlukKasa;

    public string? BaslangicSekme
    {
        set
        {
            _aktifSekme = value?.ToLowerInvariant() switch
            {
                "gelen" => KasaSekme.GelenUrun,
                "calisan" => KasaSekme.Calisanlar,
                "gider" => KasaSekme.Giderler,
                "veresiye" => KasaSekme.Veresiye,
                _ => KasaSekme.GunlukKasa
            };
        }
    }
    private int _yuklemeVersiyonu;
    private static readonly CultureInfo TrKultur = new("tr-TR");

    // Veriler
    private List<Tedarikci> _aktifTedarikciler = new();
    private List<KasaUrun> _kasaUrunler = new();
    private Dictionary<int, List<TedarikciUrunAyar>> _tedarikciAyarlari = new();
    private List<TedarikciFiyatGecmisi> _tedarikciFiyatGecmisi = new();
    private List<GelenUrunKayit> _gunlukGelenler = new();
    private List<TedarikciOdeme> _gunlukTedOdemeler = new();
    private List<Calisan> _tumCalisanlar = new();
    private List<CalisanOdeme> _gunlukCalOdemeler = new();
    private List<GiderKategorisi> _giderKategorileri = new();
    private List<GiderKaydi> _gunlukGiderler = new();
    private List<VeresiyeKisi> _tumVeresiyeKisiler = new();
    private List<VeresiyeHareket> _gunlukVeresiyeHareketler = new();
    private List<VeresiyeHareket> _tumVeresiyeTariheKadar = new();

    // Tedarikçi hızlı ayar popup durumu
    private Tedarikci? _ayarTedarikci;
    private readonly Dictionary<int, (Switch AktifSw, CheckBox IadeCb, Entry FiyatEntry)> _tedHizliKontroller = new();

    // Gelen ürün / İade / Tedarikçi ödeme popup durumu
    private GelenGirisTipi _gelenGirisTipi;
    private Tedarikci? _aktifTedarikci;
    private KasaUrun? _aktifKasaUrun;
    private decimal _aktifTedBirimFiyat;
    private decimal _aktifTedGunlukGider;
    private decimal _aktifTedToplamBorc;
    private decimal _aktifTedKusuratFarki;
    private List<int> _aktifGelenSeferler = new();
    private Dictionary<int, decimal> _sonGelenTutarByTed = new();
    private Dictionary<int, decimal> _sonOdemeToplamByTed = new();
    private IsletmeAyar? _isletmeAyar;
    private bool KasiyerMi => _isletmeAyar?.KasiyerMu == true;
    private bool GecmisGunMu(string tarihIso) => string.CompareOrdinal(tarihIso, DateTime.Today.ToString("yyyy-MM-dd")) < 0;

    // Çalışan popup durumu
    private Calisan? _duzenlenenCalisan;
    private Calisan? _odemeCalisan;
    private CalisanOdeme? _duzenlenenCalisanOdeme;
    private string _calOdemeTur = "Ödeme";
    private string _calOdemeTipi = "Nakit";
    private Calisan? _gecmisCalisan;
    private DateTime _calGecmisAy = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    // Gider popup durumu
    private GiderKaydi? _duzenlenenGider;
    private bool _giderGeciciMi;
    private string _giderOdemeTipi = "Nakit";

    // Veresiye popup durumu
    private VeresiyeKisi? _duzenlenenVeresiyeKisi;
    private VeresiyeKisi? _hareketVeresiyeKisi;
    private VeresiyeHareket? _duzenlenenVeresiyeHareket;
    private string _veresiyeHareketTur = "Borç";

    // Tezgah geliri otomatik kaydetme durumu
    private bool _tezgahYukleniyor;
    private bool _tezgahDegisti;
    private string _tezgahYukluTarihIso = DateTime.Today.ToString("yyyy-MM-dd");

    public AnaKasaPage()
    {
        InitializeComponent();
        TarihSecici.Date = DateTime.Today;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isletmeAyar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (_isletmeAyar == null || (!_isletmeAyar.PatronMu && !_isletmeAyar.KasiyerMu))
        {
            await Shell.Current.GoToAsync("//MainPage");
            return;
        }

        bool patronMu = _isletmeAyar.PatronMu;
        BtnSekmeKasa.IsVisible = patronMu || _isletmeAyar.YetkiTezgahGelir;
        BtnSekmeGelen.IsVisible = patronMu || _isletmeAyar.YetkiGelenUrun || _isletmeAyar.YetkiTedarikciOdeme;
        BtnSekmeCalisan.IsVisible = patronMu || _isletmeAyar.YetkiCalisan;
        BtnSekmeGider.IsVisible = patronMu || _isletmeAyar.YetkiGider;
        BtnSekmeVeresiye.IsVisible = patronMu || _isletmeAyar.YetkiVeresiye;

        if (!SekmeYetkiliMi(_aktifSekme))
        {
            if (BtnSekmeKasa.IsVisible) _aktifSekme = KasaSekme.GunlukKasa;
            else if (BtnSekmeGelen.IsVisible) _aktifSekme = KasaSekme.GelenUrun;
            else if (BtnSekmeCalisan.IsVisible) _aktifSekme = KasaSekme.Calisanlar;
            else if (BtnSekmeGider.IsVisible) _aktifSekme = KasaSekme.Giderler;
            else if (BtnSekmeVeresiye.IsVisible) _aktifSekme = KasaSekme.Veresiye;
        }

        await SekmeyiAyarlaAsync(_aktifSekme);
    }

    private bool SekmeYetkiliMi(KasaSekme sekme)
    {
        if (!KasiyerMi || _isletmeAyar == null) return true;
        return sekme switch
        {
            KasaSekme.GunlukKasa => _isletmeAyar.YetkiTezgahGelir,
            KasaSekme.GelenUrun => _isletmeAyar.YetkiGelenUrun || _isletmeAyar.YetkiTedarikciOdeme,
            KasaSekme.Calisanlar => _isletmeAyar.YetkiCalisan,
            KasaSekme.Giderler => _isletmeAyar.YetkiGider,
            KasaSekme.Veresiye => _isletmeAyar.YetkiVeresiye,
            _ => true
        };
    }

    protected override async void OnDisappearing()
    {
        base.OnDisappearing();
        await TezgahDegisiklikVarsaKaydetAsync();
    }

    private string SeciliTarihIso => (TarihSecici.Date ?? DateTime.Today).ToString("yyyy-MM-dd");

    private async void OnOncekiGunClicked(object? sender, EventArgs e)
    {
        await TezgahDegisiklikVarsaKaydetAsync();
        TarihSecici.Date = (TarihSecici.Date ?? DateTime.Today).AddDays(-1);
    }

    private async void OnSonrakiGunClicked(object? sender, EventArgs e)
    {
        await TezgahDegisiklikVarsaKaydetAsync();
        TarihSecici.Date = (TarihSecici.Date ?? DateTime.Today).AddDays(1);
    }

    private async void OnTarihSecildi(object? sender, DateChangedEventArgs e)
    {
        await TezgahDegisiklikVarsaKaydetAsync();
        await TumunuYukleVeCizAsync();
    }

    private async void OnSekmeKasaClicked(object? sender, EventArgs e) => await SekmeyiAyarlaAsync(KasaSekme.GunlukKasa);
    private async void OnSekmeGelenClicked(object? sender, EventArgs e) => await SekmeyiAyarlaAsync(KasaSekme.GelenUrun);
    private async void OnSekmeCalisanClicked(object? sender, EventArgs e) => await SekmeyiAyarlaAsync(KasaSekme.Calisanlar);
    private async void OnSekmeGiderClicked(object? sender, EventArgs e) => await SekmeyiAyarlaAsync(KasaSekme.Giderler);
    private async void OnSekmeVeresiyeClicked(object? sender, EventArgs e) => await SekmeyiAyarlaAsync(KasaSekme.Veresiye);

    private async Task SekmeyiAyarlaAsync(KasaSekme sekme)
    {
        await TezgahDegisiklikVarsaKaydetAsync();
        _aktifSekme = sekme;

        SekmeButonRengi(BtnSekmeKasa, sekme == KasaSekme.GunlukKasa);
        SekmeButonRengi(BtnSekmeGelen, sekme == KasaSekme.GelenUrun);
        SekmeButonRengi(BtnSekmeCalisan, sekme == KasaSekme.Calisanlar);
        SekmeButonRengi(BtnSekmeGider, sekme == KasaSekme.Giderler);
        SekmeButonRengi(BtnSekmeVeresiye, sekme == KasaSekme.Veresiye);

        PanelGunlukKasa.IsVisible = sekme == KasaSekme.GunlukKasa;
        PanelGelenUrun.IsVisible = sekme == KasaSekme.GelenUrun;
        PanelCalisanlar.IsVisible = sekme == KasaSekme.Calisanlar;
        PanelGiderler.IsVisible = sekme == KasaSekme.Giderler;
        PanelVeresiye.IsVisible = sekme == KasaSekme.Veresiye;

        await TumunuYukleVeCizAsync();
    }

    private static void SekmeButonRengi(Button btn, bool aktif)
    {
        btn.BackgroundColor = aktif ? Color.FromArgb("#1976D2") : Color.FromArgb("#222731");
        btn.TextColor = aktif ? Colors.White : Color.FromArgb("#9AA3B2");
    }

    private async Task TumunuYukleVeCizAsync()
    {
        int versiyon = ++_yuklemeVersiyonu;
        string tarih = SeciliTarihIso;

        try
        {
            var kasaGelir = await DatabaseService.Instance.GunlukKasaGelirGetirAsync(tarih);
            var servisTahsilatlar = await DatabaseService.Instance.GunlukTahsilatlariGetirAsync(tarih);

            var tedarikciler = await DatabaseService.Instance.TedarikcileriGetirAsync(sadeceAktif: true);
            var kasaUrunler = await DatabaseService.Instance.KasaUrunleriniGetirAsync(sadeceAktif: true);
            var tumTedAyarlar = await DatabaseService.Instance.TumTedarikciUrunAyarlariniGetirAsync();
            var tedFiyatGecmisi = await DatabaseService.Instance.TumTedarikciFiyatGecmisiniGetirAsync();
            var gunlukGelenler = await DatabaseService.Instance.GunlukGelenUrunleriGetirAsync(tarih);
            var gunlukTedOdemeler = await DatabaseService.Instance.GunlukTedarikciOdemeleriGetirAsync(tarih);
            var tumGelenTariheKadar = await DatabaseService.Instance.TumGelenUrunlerTariheKadarGetirAsync(tarih);
            var tumTedOdemeTariheKadar = await DatabaseService.Instance.TumTedarikciOdemeleriTariheKadarGetirAsync(tarih);

            var calisanlar = await DatabaseService.Instance.CalisanlariGetirAsync(sadeceAktif: false);
            var gunlukCalOdemeler = await DatabaseService.Instance.GunlukCalisanOdemeleriGetirAsync(tarih);

            var giderKatlar = await DatabaseService.Instance.GiderKategorileriniGetirAsync(sadeceAktif: true);
            var gunlukGiderler = await DatabaseService.Instance.GunlukGiderleriGetirAsync(tarih);

            var veresiyeKisiler = await DatabaseService.Instance.VeresiyeKisileriniGetirAsync(sadeceAktif: false);
            var gunlukVeresiyeHareketler = await DatabaseService.Instance.GunlukVeresiyeHareketleriGetirAsync(tarih);
            var tumVeresiyeTariheKadar = await DatabaseService.Instance.TumVeresiyeHareketleriTariheKadarGetirAsync(tarih);

            if (versiyon != _yuklemeVersiyonu) return;

            _aktifTedarikciler = tedarikciler;
            _kasaUrunler = kasaUrunler;
            _tedarikciAyarlari = tumTedAyarlar.GroupBy(a => a.TedarikciId).ToDictionary(g => g.Key, g => g.ToList());
            _tedarikciFiyatGecmisi = tedFiyatGecmisi;
            _gunlukGelenler = gunlukGelenler;
            _gunlukTedOdemeler = gunlukTedOdemeler;
            _tumCalisanlar = calisanlar;
            _gunlukCalOdemeler = gunlukCalOdemeler;
            _giderKategorileri = giderKatlar;
            _gunlukGiderler = gunlukGiderler;
            _tumVeresiyeKisiler = veresiyeKisiler;
            _gunlukVeresiyeHareketler = gunlukVeresiyeHareketler;
            _tumVeresiyeTariheKadar = tumVeresiyeTariheKadar;

            GunlukKasaOzetiniCiz(kasaGelir, servisTahsilatlar);
            GelenUrunTablosunuCiz(tarih, tumGelenTariheKadar, tumTedOdemeTariheKadar);
            CalisanlariCiz();
            GiderKategoriFiltreYenile();
            GiderleriCiz();
            VeresiyeleriCiz();
        }
        catch (Exception ex)
        {
            if (versiyon == _yuklemeVersiyonu)
                await DisplayAlertAsync("Hata", $"Kasa verileri yüklenemedi:\n{ex.Message}", "Tamam");
        }
    }

    // =========================================================================
    // SEKME 1: GÜNLÜK KASA ÖZETİ & TEZGAH GELİRİ
    // =========================================================================
    private void GunlukKasaOzetiniCiz(GunlukKasaGelir? kasaGelir, List<Tahsilat> servisTahsilatlar)
    {
        decimal servisNakit = servisTahsilatlar.Where(t => t.OdemeTipi != "IBAN").Sum(t => t.Tutar);
        decimal servisIban = servisTahsilatlar.Where(t => t.OdemeTipi == "IBAN").Sum(t => t.Tutar);

        decimal tezgahNakit = kasaGelir?.TezgahNakit ?? 0;
        decimal tezgahPos = kasaGelir?.TezgahPos ?? 0;
        decimal tezgahIban = kasaGelir?.TezgahIban ?? 0;

        _tezgahYukleniyor = true;
        _tezgahYukluTarihIso = SeciliTarihIso;
        EntryTezgahNakit.Text = tezgahNakit > 0 ? tezgahNakit.ToString("0.##", CultureInfo.InvariantCulture) : "";
        EntryTezgahPos.Text = tezgahPos > 0 ? tezgahPos.ToString("0.##", CultureInfo.InvariantCulture) : "";
        EntryTezgahIban.Text = tezgahIban > 0 ? tezgahIban.ToString("0.##", CultureInfo.InvariantCulture) : "";
        EntryKasaNot.Text = kasaGelir?.Not ?? "";
        _tezgahYukleniyor = false;
        _tezgahDegisti = false;
        TezgahButonDurumunuGuncelle();

        decimal tedNakit = _gunlukTedOdemeler.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar);
        decimal tedIban = _gunlukTedOdemeler.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar);

        decimal calNakit = _gunlukCalOdemeler.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar);
        decimal calIban = _gunlukCalOdemeler.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar);

        decimal gidNakit = _gunlukGiderler.Where(g => g.OdemeTipi != "IBAN").Sum(g => g.Tutar);
        decimal gidIban = _gunlukGiderler.Where(g => g.OdemeTipi == "IBAN").Sum(g => g.Tutar);

        decimal toplamNakitGelir = servisNakit + tezgahNakit;
        decimal toplamNakitCikis = tedNakit + calNakit + gidNakit;
        decimal gunSonuNetNakit = toplamNakitGelir - toplamNakitCikis;

        decimal toplamTumGelir = servisNakit + servisIban + tezgahNakit + tezgahPos + tezgahIban;
        decimal toplamTumCikis = toplamNakitCikis + tedIban + calIban + gidIban;
        decimal genelGunlukNet = toplamTumGelir - toplamTumCikis;

        LblGunSonuNetNakit.Text = $"{ParaFormat.Sayi(gunSonuNetNakit)} ₺";
        LblGunSonuNetNakit.TextColor = gunSonuNetNakit >= 0 ? Color.FromArgb("#81C784") : Color.FromArgb("#F28B82");

        LblServisOzet.Text = servisIban > 0
            ? $"Nakit {ParaFormat.Sayi(servisNakit)} ₺ • IBAN {ParaFormat.Sayi(servisIban)} ₺"
            : $"{ParaFormat.Sayi(servisNakit)} ₺ (Nakit)";

        LblTezgahOzet.Text = $"Nakit {ParaFormat.Sayi(tezgahNakit)} ₺ • POS {ParaFormat.Sayi(tezgahPos)} ₺" + (tezgahIban > 0 ? $" • IBAN {ParaFormat.Sayi(tezgahIban)} ₺" : "");
        LblNakitCikisOzet.Text = $"{ParaFormat.Sayi(toplamNakitCikis)} ₺";
        LblGenelNetOzet.Text = $"{ParaFormat.Sayi(genelGunlukNet)} ₺";
        LblGenelNetOzet.TextColor = genelGunlukNet >= 0 ? Color.FromArgb("#FFCC80") : Color.FromArgb("#F28B82");

        KasaCikisDagilimContainer.Children.Clear();
        decimal bugunGelenGideri = _gunlukGelenler.Sum(g => (g.GelenAdet - g.IadeAdet) * g.BirimFiyat);
        KasaCikisSatiriEkle($"Gelen Ürün Gideri (Alım: {ParaFormat.Sayi(bugunGelenGideri)} ₺)", tedNakit, tedIban, KasaSekme.GelenUrun);
        KasaCikisSatiriEkle("Çalışan Ödemeleri & Avans", calNakit, calIban, KasaSekme.Calisanlar);
        KasaCikisSatiriEkle("Kategorili & Geçici Giderler", gidNakit, gidIban, KasaSekme.Giderler);
    }

    private void KasaCikisSatiriEkle(string baslik, decimal nakit, decimal iban, KasaSekme hedefSekme)
    {
        var border = new Border
        {
            BackgroundColor = Color.FromArgb("#222731"),
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(12, 10)
        };

        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };

        grid.Add(new Label
        {
            Text = baslik,
            TextColor = Color.FromArgb("#F5F7FA"),
            FontSize = 13.5,
            VerticalOptions = LayoutOptions.Center
        }, 0, 0);

        string tutarMetin = iban > 0
            ? $"Nakit {ParaFormat.Sayi(nakit)} ₺  •  IBAN {ParaFormat.Sayi(iban)} ₺"
            : $"{ParaFormat.Sayi(nakit)} ₺ (Nakit)";

        grid.Add(new Label
        {
            Text = tutarMetin,
            TextColor = (nakit + iban) > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#6B7485"),
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center
        }, 1, 0);

        border.Content = grid;
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (s, e) =>
        {
            await UiAnimasyon.TiklamaEfektiAsync(border);
            await SekmeyiAyarlaAsync(hedefSekme);
        };
        border.GestureRecognizers.Add(tap);

        KasaCikisDagilimContainer.Children.Add(border);
    }

    private void OnTezgahMetinDegisti(object? sender, TextChangedEventArgs e)
    {
        if (_tezgahYukleniyor) return;
        _tezgahDegisti = true;
        TezgahButonDurumunuGuncelle();
    }

    private void TezgahButonDurumunuGuncelle()
    {
        BtnTezgahKaydet.Text = _tezgahDegisti ? "Tezgah Gelirini Kaydet • (Kaydedilmedi)" : "Tezgah Gelirini Kaydet";
        BtnTezgahKaydet.BackgroundColor = _tezgahDegisti ? Color.FromArgb("#C87008") : Color.FromArgb("#2E7D32");
    }

    private async Task TezgahDegisiklikVarsaKaydetAsync()
    {
        if (!_tezgahDegisti) return;
        _tezgahDegisti = false;
        TezgahButonDurumunuGuncelle();

        // GÜVENLİK: Yetkisiz Kasiyer otomatik kayıtla tezgah veya geçmiş gün verisini değiştiremez!
        if (KasiyerMi && (!(_isletmeAyar?.YetkiTezgahGelir ?? true) || (GecmisGunMu(_tezgahYukluTarihIso) && !(_isletmeAyar?.YetkiGecmisDegistir ?? true))))
            return;

        ParaFormat.TryOku(EntryTezgahNakit.Text, out decimal nakit);
        ParaFormat.TryOku(EntryTezgahPos.Text, out decimal pos);
        ParaFormat.TryOku(EntryTezgahIban.Text, out decimal iban);

        await DatabaseService.Instance.GunlukKasaGelirKaydetAsync(
            _tezgahYukluTarihIso,
            Math.Max(0, nakit),
            Math.Max(0, pos),
            Math.Max(0, iban),
            EntryKasaNot.Text?.Trim() ?? "");
    }

    private async void OnTezgahGelirKaydetClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        if (KasiyerMi && !(_isletmeAyar?.YetkiTezgahGelir ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Tezgah geliri kaydetme yetkiniz kapalı.", "Tamam");
            return;
        }
        if (KasiyerMi && GecmisGunMu(SeciliTarihIso) && !(_isletmeAyar?.YetkiGecmisDegistir ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Geçmiş gün kayıtlarını değiştirme yetkiniz kapalı.", "Tamam");
            return;
        }

        var eski = await DatabaseService.Instance.GunlukKasaGelirGetirAsync(SeciliTarihIso);
        ParaFormat.TryOku(EntryTezgahNakit.Text, out decimal nakit);
        ParaFormat.TryOku(EntryTezgahPos.Text, out decimal pos);
        ParaFormat.TryOku(EntryTezgahIban.Text, out decimal iban);
        nakit = Math.Max(0, nakit);
        pos = Math.Max(0, pos);
        iban = Math.Max(0, iban);

        _tezgahDegisti = false;
        await DatabaseService.Instance.GunlukKasaGelirKaydetAsync(
            SeciliTarihIso,
            nakit,
            pos,
            iban,
            EntryKasaNot.Text?.Trim() ?? "");

        await DatabaseService.Instance.IslemLoglaAsync(
            "AnaKasa",
            "Tezgah Geliri",
            "Günlük Tezgah Geliri",
            $"N:{ParaFormat.TlBitisik(eski?.TezgahNakit ?? 0)} / P:{ParaFormat.TlBitisik(eski?.TezgahPos ?? 0)} / İ:{ParaFormat.TlBitisik(eski?.TezgahIban ?? 0)}",
            $"N:{ParaFormat.TlBitisik(nakit)} / P:{ParaFormat.TlBitisik(pos)} / İ:{ParaFormat.TlBitisik(iban)}",
            hedefTarihIso: SeciliTarihIso,
            kritikMi: KasiyerMi && GecmisGunMu(SeciliTarihIso));

        await TumunuYukleVeCizAsync();
    }

    // =========================================================================
    // SEKME 2: DIŞARIDAN GELEN ÜRÜN TABLOSU (SERVİS MANTIĞI — GİDER)
    // =========================================================================
    private async void OnGelenZamGitClicked(object? sender, EventArgs e)
        => await Shell.Current.GoToAsync($"{nameof(TedarikciYonetimPage)}?zamAc=1");

    private async void OnKasaUrunlerineGitClicked(object? sender, EventArgs e)
        => await Shell.Current.GoToAsync(nameof(KasaUrunYonetimPage));

    private async void OnTedarikcilereGitClicked(object? sender, EventArgs e)
        => await Shell.Current.GoToAsync(nameof(TedarikciYonetimPage));

    private void GelenUrunTablosunuCiz(string tarihIso, List<GelenUrunKayit> tumGelenTariheKadar, List<TedarikciOdeme> tumTedOdemeTariheKadar)
    {
        GelenTablolarContainer.Children.Clear();

        decimal gunToplamGider = _gunlukGelenler.Sum(g => (g.GelenAdet - g.IadeAdet) * g.BirimFiyat);
        decimal gunToplamOdenen = _gunlukTedOdemeler.Sum(o => o.Tutar);

        var gelenTutarByTed = tumGelenTariheKadar
            .GroupBy(g => g.TedarikciId)
            .ToDictionary(g => g.Key, g => g.Sum(x => (x.GelenAdet - x.IadeAdet) * x.BirimFiyat));

        var odemeToplamByTed = tumTedOdemeTariheKadar
            .GroupBy(o => o.TedarikciId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.CariDusum));

        _sonGelenTutarByTed = gelenTutarByTed;
        _sonOdemeToplamByTed = odemeToplamByTed;

        decimal toplamOdenecekBorc = 0;

        if (_aktifTedarikciler.Count == 0)
        {
            GelenTablolarContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                Stroke = Color.FromArgb("#2A2F3A"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(18, 22),
                Content = new Label
                {
                    Text = "Henüz tedarikçi eklenmemiş. Önce 'Ürünler' ve 'Tedarikçiler' butonlarından tanımlama yapın.",
                    TextColor = Color.FromArgb("#9AA3B2"),
                    FontSize = 13,
                    HorizontalTextAlignment = TextAlignment.Center
                }
            });

            LblGelenGunGider.Text = $"{ParaFormat.Sayi(gunToplamGider)} ₺";
            LblGelenGunOdenen.Text = $"{ParaFormat.Sayi(gunToplamOdenen)} ₺";
            LblGelenToplamOdenecek.Text = "0 ₺";
            return;
        }

        foreach (var tedarikci in _aktifTedarikciler)
        {
            var ayarlar = _tedarikciAyarlari.TryGetValue(tedarikci.Id, out var a) ? a : new List<TedarikciUrunAyar>();
            var tedGunKayitlari = _gunlukGelenler.Where(x => x.TedarikciId == tedarikci.Id).ToList();

            // Sadece bu tedarikçinin getirdiği aktif ürünler (veya bugün kaydı olan ürünler)
            var tedUrunleri = _kasaUrunler
                .Where(u => ayarlar.Any(x => x.KasaUrunId == u.Id && x.AktifMi)
                         || tedGunKayitlari.Any(k => k.KasaUrunId == u.Id))
                .ToList();

            decimal gunlukGider = 0;
            foreach (var urun in tedUrunleri)
            {
                var ayar = ayarlar.FirstOrDefault(x => x.KasaUrunId == urun.Id);
                var kayit = tedGunKayitlari.FirstOrDefault(x => x.KasaUrunId == urun.Id);
                decimal gecerliFiyat = DatabaseService.TedarikciGecerliFiyatBul(_tedarikciFiyatGecmisi, tedarikci.Id, urun.Id, tarihIso, ayar?.OzelFiyat ?? 0);
                decimal fiyat = (kayit != null && kayit.BirimFiyat > 0) ? kayit.BirimFiyat : gecerliFiyat;
                int gelen = kayit?.GelenAdet ?? 0;
                int iade = kayit?.IadeAdet ?? 0;
                gunlukGider += (gelen - iade) * fiyat;
            }

            var tedOdemeleri = _gunlukTedOdemeler.Where(o => o.TedarikciId == tedarikci.Id).ToList();
            decimal nakitOdenen = tedOdemeleri.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar);
            decimal ibanOdenen = tedOdemeleri.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar);
            decimal tedKusurat = tedOdemeleri.Sum(o => o.KusuratSilinen);
            decimal odenen = nakitOdenen + ibanOdenen;
            string odemeTipEk = (nakitOdenen > 0, ibanOdenen > 0) switch
            {
                (true, true) => " (N+İ)",
                (false, true) => " (İ)",
                _ => ""
            };
            string kusuratEk = tedKusurat > 0 ? $" (-{ParaFormat.Sayi(tedKusurat)})" : "";
            string odenenMetin = odenen > 0 || tedKusurat > 0 ? $"{ParaFormat.Sayi(odenen)} ₺{odemeTipEk}{kusuratEk}" : "—";

            decimal kalanBorc = ParaFormat.Yuvarla(tedarikci.DevredenBorc
                                + (gelenTutarByTed.TryGetValue(tedarikci.Id, out var gt) ? gt : 0)
                                - (odemeToplamByTed.TryGetValue(tedarikci.Id, out var ot) ? ot : 0));
            toplamOdenecekBorc += kalanBorc;

            // Tedarikçi Kartı (Üstte Tedarikçi Adı + Altında Kendi Özel Tablosu)
            var kartStack = new VerticalStackLayout { Spacing = 10 };

            // 1. Üst Başlık: Tedarikçi Adı + Ürün Ayarı + Ödenecek Borç
            var ustGrid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 10
            };

            var adStack = new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center };
            adStack.Children.Add(new Label
            {
                Text = tedarikci.Ad,
                TextColor = Color.FromArgb("#90CAF9"),
                FontSize = 16,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center
            });
            adStack.Children.Add(new Label
            {
                Text = "⚙",
                TextColor = Color.FromArgb("#6B7485"),
                FontSize = 13,
                VerticalOptions = LayoutOptions.Center
            });
            var adTap = new TapGestureRecognizer();
            adTap.Tapped += async (s, e) =>
            {
                await UiAnimasyon.TiklamaEfektiAsync(adStack);
                TedHizliAyarAc(tedarikci);
            };
            adStack.GestureRecognizers.Add(adTap);

            var borcRozet = new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(10, 5),
                Content = new Label
                {
                    Text = $"Ödenecek: {ParaFormat.Sayi(kalanBorc)} ₺",
                    TextColor = kalanBorc > 0 ? Color.FromArgb("#FFCC80") : Color.FromArgb("#81C784"),
                    FontSize = 12,
                    FontAttributes = FontAttributes.Bold
                }
            };

            ustGrid.Add(adStack, 0, 0);
            ustGrid.Add(borcRozet, 1, 0);
            kartStack.Add(ustGrid);

            // 2. Bu Tedarikçiye Özel Kompakt Tablo (Sadece Kendi Ürünleri + Gider Top. + Ödenen + Ödenecek)
            var tablo = new Grid
            {
                RowSpacing = 1,
                ColumnSpacing = 1,
                BackgroundColor = Color.FromArgb("#232833"),
                HorizontalOptions = LayoutOptions.Start
            };

            tablo.RowDefinitions.Add(new RowDefinition { Height = 40 });
            tablo.RowDefinitions.Add(new RowDefinition { Height = 48 });

            foreach (var u in tedUrunleri)
            {
                var ayar = ayarlar.FirstOrDefault(x => x.KasaUrunId == u.Id);
                bool iadeVar = ayar?.IadeAlinirMi ?? false;
                tablo.ColumnDefinitions.Add(new ColumnDefinition { Width = iadeVar ? 124 : 96 });
            }
            tablo.ColumnDefinitions.Add(new ColumnDefinition { Width = 94 });  // Gider Top.
            tablo.ColumnDefinitions.Add(new ColumnDefinition { Width = 104 }); // Ödenen
            tablo.ColumnDefinitions.Add(new ColumnDefinition { Width = 104 }); // Ödenecek

            int c = 0;
            foreach (var urun in tedUrunleri)
            {
                var ayar = ayarlar.FirstOrDefault(x => x.KasaUrunId == urun.Id);
                var kayit = tedGunKayitlari.FirstOrDefault(x => x.KasaUrunId == urun.Id);
                bool iadeVar = (ayar?.IadeAlinirMi ?? false) || (kayit?.IadeAdet ?? 0) > 0;
                decimal gecerliFiyat = DatabaseService.TedarikciGecerliFiyatBul(_tedarikciFiyatGecmisi, tedarikci.Id, urun.Id, tarihIso, ayar?.OzelFiyat ?? 0);
                decimal fiyat = (kayit != null && kayit.BirimFiyat > 0) ? kayit.BirimFiyat : gecerliFiyat;
                int gelen = kayit?.GelenAdet ?? 0;
                int iade = kayit?.IadeAdet ?? 0;

                GelenBaslikHucreEkle(tablo, urun.Ad, c);

                string gelenMetin = !string.IsNullOrWhiteSpace(kayit?.GelenDetay)
                    ? kayit.GelenDetay
                    : (gelen > 0 ? gelen.ToString() : "");

                if (iadeVar)
                {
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
                    iadeTap.Tapped += (s, e) => GelenSayiPopupAc(GelenGirisTipi.Iade, tedarikci, urun, fiyat, iade.ToString());
                    iadeBorder.GestureRecognizers.Add(iadeTap);

                    var gelenBorder = new Border
                    {
                        BackgroundColor = Color.FromArgb("#15181E"),
                        StrokeThickness = 0,
                        Padding = new Thickness(2, 0),
                        Content = new Label
                        {
                            Text = gelenMetin,
                            TextColor = Color.FromArgb("#F5F7FA"),
                            FontSize = gelenMetin.Length > 8 ? 11 : (gelenMetin.Contains('+') ? 12 : 14),
                            FontAttributes = FontAttributes.Bold,
                            HorizontalTextAlignment = TextAlignment.Center,
                            VerticalTextAlignment = TextAlignment.Center,
                            LineBreakMode = LineBreakMode.TailTruncation
                        }
                    };
                    var gelenTap = new TapGestureRecognizer();
                    gelenTap.Tapped += (s, e) => GelenSayiPopupAc(GelenGirisTipi.Gelen, tedarikci, urun, fiyat, "");
                    gelenBorder.GestureRecognizers.Add(gelenTap);

                    icGrid.Add(iadeBorder, 0, 0);
                    icGrid.Add(gelenBorder, 1, 0);
                    tablo.Add(icGrid, c, 1);
                }
                else
                {
                    var gelenBorder = new Border
                    {
                        BackgroundColor = Color.FromArgb("#15181E"),
                        StrokeThickness = 0,
                        Padding = new Thickness(2, 0),
                        Content = new Label
                        {
                            Text = gelenMetin,
                            TextColor = Color.FromArgb("#F5F7FA"),
                            FontSize = gelenMetin.Length > 10 ? 11 : (gelenMetin.Contains('+') ? 12 : 14),
                            FontAttributes = FontAttributes.Bold,
                            HorizontalTextAlignment = TextAlignment.Center,
                            VerticalTextAlignment = TextAlignment.Center,
                            LineBreakMode = LineBreakMode.TailTruncation
                        }
                    };
                    var gelenTap = new TapGestureRecognizer();
                    gelenTap.Tapped += (s, e) => GelenSayiPopupAc(GelenGirisTipi.Gelen, tedarikci, urun, fiyat, "");
                    gelenBorder.GestureRecognizers.Add(gelenTap);
                    tablo.Add(gelenBorder, c, 1);
                }

                c++;
            }

            // Gider Top.
            GelenBaslikHucreEkle(tablo, "Gider Top.", c);
            tablo.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                StrokeThickness = 0,
                Content = new Label
                {
                    Text = $"{ParaFormat.Sayi(gunlukGider)} ₺",
                    TextColor = gunlukGider > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#6B7485"),
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                }
            }, c++, 1);

            // Ödenen
            GelenBaslikHucreEkle(tablo, "Ödenen", c);
            var odemeBorder = new Border
            {
                BackgroundColor = Color.FromArgb("#152B1E"),
                StrokeThickness = 0,
                Content = new Label
                {
                    Text = odenenMetin,
                    TextColor = Color.FromArgb("#81C784"),
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                }
            };
            var odemeTap = new TapGestureRecognizer();
            odemeTap.Tapped += (s, e) =>
            {
                GelenSayiPopupAc(GelenGirisTipi.Odeme, tedarikci, null, 0, "");
            };
            odemeBorder.GestureRecognizers.Add(odemeTap);
            tablo.Add(odemeBorder, c++, 1);

            // Ödenecek Borç
            GelenBaslikHucreEkle(tablo, "Ödenecek", c);
            tablo.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                StrokeThickness = 0,
                Content = new Label
                {
                    Text = $"{ParaFormat.Sayi(kalanBorc)} ₺",
                    TextColor = kalanBorc > 0 ? Color.FromArgb("#FFCC80") : Color.FromArgb("#81C784"),
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                }
            }, c, 1);

            if (tedUrunleri.Count == 0)
            {
                kartStack.Add(new Label
                {
                    Text = "Henüz ürün atanmamış — tedarikçi adına dokunup getirdiği ürünleri seçebilirsiniz.",
                    TextColor = Color.FromArgb("#7C8798"),
                    FontSize = 12
                });
            }

            kartStack.Add(new ScrollView
            {
                Orientation = ScrollOrientation.Horizontal,
                Content = new Border
                {
                    BackgroundColor = Color.FromArgb("#232833"),
                    Stroke = Color.FromArgb("#2A2F3A"),
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 12 },
                    Padding = 1,
                    HorizontalOptions = LayoutOptions.Start,
                    Content = tablo
                }
            });

            GelenTablolarContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                Stroke = Color.FromArgb("#2A2F3A"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 18 },
                Padding = new Thickness(14, 12),
                Content = kartStack
            });
        }

        LblGelenGunGider.Text = $"{ParaFormat.Sayi(gunToplamGider)} ₺";
        LblGelenGunOdenen.Text = $"{ParaFormat.Sayi(gunToplamOdenen)} ₺";
        LblGelenToplamOdenecek.Text = $"{ParaFormat.Sayi(toplamOdenecekBorc)} ₺";
        LblGelenToplamOdenecek.TextColor = toplamOdenecekBorc > 0 ? Color.FromArgb("#FFCC80") : Color.FromArgb("#81C784");
    }

    private static void GelenBaslikHucreEkle(Grid hedefTablo, string metin, int col)
    {
        hedefTablo.Add(new Border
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

    // Tedarikçi Hızlı Ayar Popup (Adına tıklayınca açılır)
    private void TedHizliAyarAc(Tedarikci tedarikci)
    {
        bool yonetimYetkili = !KasiyerMi || (_isletmeAyar?.YetkiTedarikciYonetim ?? true);
        bool fiyatYetkili = !KasiyerMi || (_isletmeAyar?.YetkiTedarikciFiyat ?? true);
        if (!yonetimYetkili && !fiyatYetkili)
        {
            _ = DisplayAlertAsync("Yetki Kapalı", "Tedarikçi ürün ve fiyat ayarlarını değiştirme yetkiniz kapalı.", "Tamam");
            return;
        }

        _ayarTedarikci = tedarikci;
        LblTedHizliAyarBaslik.Text = $"{tedarikci.Ad} — Ürün Ayarları";
        TedHizliAyarUrunContainer.Children.Clear();
        _tedHizliKontroller.Clear();

        var mevcutAyarlar = _tedarikciAyarlari.TryGetValue(tedarikci.Id, out var a) ? a : new List<TedarikciUrunAyar>();

        if (_kasaUrunler.Count == 0)
        {
            TedHizliAyarUrunContainer.Children.Add(new Label
            {
                Text = "Henüz Kasa Ürünü eklenmemiş. Üstteki 'Ürünler' butonundan ekleyin.",
                TextColor = Color.FromArgb("#F28B82"),
                FontSize = 12
            });
        }

        foreach (var urun in _kasaUrunler)
        {
            var mevcut = mevcutAyarlar.FirstOrDefault(x => x.KasaUrunId == urun.Id);
            bool aktif = mevcut?.AktifMi ?? false;
            bool iade = mevcut?.IadeAlinirMi ?? true;
            decimal fiyat = DatabaseService.TedarikciGecerliFiyatBul(_tedarikciFiyatGecmisi, tedarikci.Id, urun.Id, DateTime.Today.ToString("yyyy-MM-dd"), mevcut?.OzelFiyat ?? 0);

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

            TedHizliAyarUrunContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(8, 5),
                Content = satir
            });

            _tedHizliKontroller[urun.Id] = (sw, cbIade, entry);
        }

        TedHizliAyarPopupOverlay.IsVisible = true;
    }

    private void OnTedHizliAyarIptalClicked(object? sender, EventArgs e)
        => TedHizliAyarPopupOverlay.IsVisible = false;

    private async void OnTedHizliAyarKaydetClicked(object? sender, EventArgs e)
    {
        if (_ayarTedarikci == null) return;
        bool yonetimYetkili = !KasiyerMi || (_isletmeAyar?.YetkiTedarikciYonetim ?? true);
        bool fiyatYetkili = !KasiyerMi || (_isletmeAyar?.YetkiTedarikciFiyat ?? true);
        if (!yonetimYetkili && !fiyatYetkili) return;

        var mevcutListe = _tedarikciAyarlari.TryGetValue(_ayarTedarikci.Id, out var ml) ? ml : new List<TedarikciUrunAyar>();
        var yeniAyarlar = new List<TedarikciUrunAyar>();
        foreach (var urun in _kasaUrunler)
        {
            if (!_tedHizliKontroller.TryGetValue(urun.Id, out var k)) continue;
            var eski = mevcutListe.FirstOrDefault(x => x.KasaUrunId == urun.Id);
            ParaFormat.TryOku(k.FiyatEntry.Text, out decimal fiyat);
            decimal kayitFiyat = fiyatYetkili ? Math.Max(0, fiyat) : (eski?.OzelFiyat ?? 0);
            bool aktifMi = yonetimYetkili ? k.AktifSw.IsToggled : (eski?.AktifMi ?? false);
            bool iadeMi = yonetimYetkili ? (aktifMi && k.IadeCb.IsChecked) : (eski?.IadeAlinirMi ?? false);

            yeniAyarlar.Add(new TedarikciUrunAyar
            {
                KasaUrunId = urun.Id,
                AktifMi = aktifMi,
                IadeAlinirMi = iadeMi,
                OzelFiyat = aktifMi ? kayitFiyat : 0
            });

            if (fiyatYetkili && aktifMi && (eski?.OzelFiyat ?? 0) != kayitFiyat)
            {
                await DatabaseService.Instance.IslemLoglaAsync(
                    "AnaKasa", "Fiyat", $"{_ayarTedarikci.Ad} — {urun.Ad}",
                    ParaFormat.Tl(eski?.OzelFiyat ?? 0), ParaFormat.Tl(kayitFiyat), kritikMi: true);
            }
        }

        await DatabaseService.Instance.TedarikciUrunAyarlariniKaydetAsync(_ayarTedarikci.Id, yeniAyarlar);
        TedHizliAyarPopupOverlay.IsVisible = false;
        await TumunuYukleVeCizAsync();
    }

    // Gelen Ürün Sefer / İade / Tedarikçi Ödeme Popup
    private void GelenSayiPopupAc(GelenGirisTipi tip, Tedarikci tedarikci, KasaUrun? urun, decimal birimFiyat, string mevcutDeger)
    {
        _gelenGirisTipi = tip;
        _aktifTedarikci = tedarikci;
        _aktifKasaUrun = urun;
        _aktifTedBirimFiyat = birimFiyat;

        if (KasiyerMi && GecmisGunMu(SeciliTarihIso) && !(_isletmeAyar?.YetkiGecmisDegistir ?? true))
        {
            _ = DisplayAlertAsync("Yetki Kapalı", "Geçmiş gün kayıtlarını değiştirme yetkiniz kapalı.", "Tamam");
            return;
        }
        if (KasiyerMi && (tip == GelenGirisTipi.Gelen || tip == GelenGirisTipi.Iade) && !(_isletmeAyar?.YetkiGelenUrun ?? true))
        {
            _ = DisplayAlertAsync("Yetki Kapalı", "Gelen ürün / iade giriş yetkiniz kapalı.", "Tamam");
            return;
        }
        if (KasiyerMi && tip == GelenGirisTipi.Odeme && !(_isletmeAyar?.YetkiTedarikciOdeme ?? true))
        {
            _ = DisplayAlertAsync("Yetki Kapalı", "Tedarikçi ödeme giriş yetkiniz kapalı.", "Tamam");
            return;
        }

        LblGelenSayiBaslik.Text = tip switch
        {
            GelenGirisTipi.Gelen => $"{tedarikci.Ad} — {urun?.Ad} (Gelen Sefer)",
            GelenGirisTipi.Iade => $"{tedarikci.Ad} — {urun?.Ad} (İade Verilen)",
            _ => $"{tedarikci.Ad} — Ödeme (₺)"
        };

        bool odemeMi = tip == GelenGirisTipi.Odeme;
        GelenTekDegerWrapper.IsVisible = !odemeMi;
        GelenSeferlerScroll.IsVisible = tip == GelenGirisTipi.Gelen;
        TedOdemeTipiPanel.IsVisible = odemeMi;

        if (odemeMi)
        {
            var tedOd = _gunlukTedOdemeler.Where(o => o.TedarikciId == tedarikci.Id).ToList();
            decimal nakit = tedOd.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar);
            decimal iban = tedOd.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar);
            decimal mevcutCariDusum = tedOd.Sum(o => o.CariDusum);

            // Bugünkü tedarikçi gideri ve ödeme öncesi toplam borç
            decimal gunlukGider = 0;
            var ayarlar = _tedarikciAyarlari.TryGetValue(tedarikci.Id, out var aL) ? aL : new List<TedarikciUrunAyar>();
            foreach (var g in _gunlukGelenler.Where(x => x.TedarikciId == tedarikci.Id))
            {
                decimal bf = g.BirimFiyat > 0
                    ? g.BirimFiyat
                    : DatabaseService.TedarikciGecerliFiyatBul(_tedarikciFiyatGecmisi, tedarikci.Id, g.KasaUrunId, SeciliTarihIso, ayarlar.FirstOrDefault(a => a.KasaUrunId == g.KasaUrunId)?.OzelFiyat ?? 0);
                gunlukGider += (g.GelenAdet - g.IadeAdet) * bf;
            }
            _aktifTedGunlukGider = ParaFormat.Yuvarla(gunlukGider);

            decimal kalanBorc = tedarikci.DevredenBorc
                + (_sonGelenTutarByTed.TryGetValue(tedarikci.Id, out var gt) ? gt : 0)
                - (_sonOdemeToplamByTed.TryGetValue(tedarikci.Id, out var ot) ? ot : 0);
            _aktifTedToplamBorc = ParaFormat.Yuvarla(kalanBorc + mevcutCariDusum);

            LblTedHesapBilgi.Text = $"Bugünkü alım: {ParaFormat.Tl(_aktifTedGunlukGider)}  •  Ödeme öncesi toplam borç: {ParaFormat.Tl(_aktifTedToplamBorc)}";

            EntryTedOdemeNakit.Text = ParaFormat.GirisMetni(nakit);
            EntryTedOdemeIban.Text = ParaFormat.GirisMetni(iban);
            TedKusuratButonuGuncelle();
            BtnGelenSayiKaydet.Text = "Kaydet";
            GelenSayiPopupOverlay.IsVisible = true;
            EntryTedOdemeNakit.Focus();
            return;
        }

        if (tip == GelenGirisTipi.Gelen && urun != null)
        {
            var mevcut = _gunlukGelenler.FirstOrDefault(x => x.TedarikciId == tedarikci.Id && x.KasaUrunId == urun.Id);
            _aktifGelenSeferler = GelenSeferleriCoz(mevcut);
            GelenSeferListesiniCiz();
            EntryGelenSayiDeger.Text = "";
            EntryGelenSayiDeger.Placeholder = "Gelen adet...";
            BtnGelenSayiKaydet.Text = "+ Ekle";
        }
        else
        {
            EntryGelenSayiDeger.Text = mevcutDeger;
            EntryGelenSayiDeger.Placeholder = "0";
            BtnGelenSayiKaydet.Text = "Kaydet";
        }

        GelenSayiPopupOverlay.IsVisible = true;
        EntryGelenSayiDeger.Focus();
    }

    private static List<int> GelenSeferleriCoz(GelenUrunKayit? kayit)
    {
        var liste = new List<int>();
        if (kayit == null) return liste;
        if (!string.IsNullOrWhiteSpace(kayit.GelenDetay))
        {
            foreach (var parca in kayit.GelenDetay.Split('+', StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(parca.Trim(), out int adet) && adet > 0)
                    liste.Add(adet);
        }
        else if (kayit.GelenAdet > 0)
        {
            liste.Add(kayit.GelenAdet);
        }
        return liste;
    }

    private void GelenSeferListesiniCiz()
    {
        GelenSeferlerPanel.Children.Clear();
        if (_aktifGelenSeferler.Count == 0)
        {
            GelenSeferlerPanel.Children.Add(new Label { Text = "Henüz gelen giriş yapılmadı.", TextColor = Color.FromArgb("#8A94A6"), FontSize = 12, HorizontalTextAlignment = TextAlignment.Center });
            return;
        }

        for (int i = 0; i < _aktifGelenSeferler.Count; i++)
        {
            int idx = i;
            int adet = _aktifGelenSeferler[i];
            var g = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } } };
            g.Add(new Label { Text = $"{idx + 1}. Gelen:  {adet} adet", TextColor = Color.FromArgb("#F5F7FA"), FontSize = 13, VerticalOptions = LayoutOptions.Center }, 0, 0);
            var btn = new Button { Text = "✕", BackgroundColor = Color.FromArgb("#3D1C22"), TextColor = Color.FromArgb("#F28B82"), FontSize = 12, WidthRequest = 32, HeightRequest = 28, Padding = 0, CornerRadius = 8 };
            btn.Clicked += async (s, e) =>
            {
                _aktifGelenSeferler.RemoveAt(idx);
                await AktifGelenSeferleriKaydetAsync();
                GelenSeferListesiniCiz();
            };
            g.Add(btn, 1, 0);
            GelenSeferlerPanel.Children.Add(new Border { BackgroundColor = Color.FromArgb("#222731"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(12, 6), Content = g });
        }

        GelenSeferlerPanel.Children.Add(new Label { Text = $"Toplam: {_aktifGelenSeferler.Sum()} adet", TextColor = Color.FromArgb("#90CAF9"), FontSize = 13, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.End });
    }

    private async Task AktifGelenSeferleriKaydetAsync()
    {
        if (_aktifTedarikci == null || _aktifKasaUrun == null) return;
        var mevcut = _gunlukGelenler.FirstOrDefault(x => x.TedarikciId == _aktifTedarikci.Id && x.KasaUrunId == _aktifKasaUrun.Id);
        int eskiGelen = mevcut?.GelenAdet ?? 0;
        int yeniGelen = _aktifGelenSeferler.Sum();

        await DatabaseService.Instance.GelenUrunKaydetAsync(new GelenUrunKayit
        {
            Tarih = SeciliTarihIso,
            TedarikciId = _aktifTedarikci.Id,
            KasaUrunId = _aktifKasaUrun.Id,
            GelenAdet = yeniGelen,
            GelenDetay = string.Join("+", _aktifGelenSeferler),
            IadeAdet = mevcut?.IadeAdet ?? 0,
            BirimFiyat = _aktifTedBirimFiyat
        });

        if (eskiGelen != yeniGelen)
        {
            await DatabaseService.Instance.IslemLoglaAsync(
                "AnaKasa",
                "Gelen Ürün",
                $"{_aktifTedarikci.Ad} — {_aktifKasaUrun.Ad}",
                $"Gelen: {eskiGelen} adet",
                $"Gelen: {yeniGelen} adet ({ParaFormat.Tl(_aktifTedBirimFiyat)})",
                hedefTarihIso: SeciliTarihIso,
                kritikMi: KasiyerMi && GecmisGunMu(SeciliTarihIso));
        }
        await TumunuYukleVeCizAsync();
    }

    private void OnTedOdemeMetinDegisti(object? sender, TextChangedEventArgs e)
        => TedKusuratButonuGuncelle();

    private void TedKusuratButonuGuncelle()
    {
        if (BtnTedKusuratSilKaydet == null) return;
        decimal nakit = Math.Max(0, ParaFormat.Oku(EntryTedOdemeNakit?.Text));
        decimal iban = Math.Max(0, ParaFormat.Oku(EntryTedOdemeIban?.Text));
        decimal girilen = ParaFormat.Yuvarla(nakit + iban);

        decimal farkGun = ParaFormat.Yuvarla(_aktifTedGunlukGider - girilen);
        decimal farkToplam = ParaFormat.Yuvarla(_aktifTedToplamBorc - girilen);
        decimal fark = (girilen > 0 && _aktifTedGunlukGider > 0 && farkGun > 0 && farkGun <= 5m)
            ? farkGun
            : (girilen > 0 && _aktifTedToplamBorc > 0 && farkToplam > 0 && farkToplam <= 5m ? farkToplam : 0m);

        bool yetkili = !KasiyerMi || (_isletmeAyar?.YetkiKusuratSil ?? true);
        _aktifTedKusuratFarki = yetkili ? fark : 0m;

        bool aktif = _aktifTedKusuratFarki > 0;
        BtnTedKusuratSilKaydet.IsEnabled = aktif;
        BtnTedKusuratSilKaydet.Opacity = aktif ? 1.0 : 0.35;
        BtnTedKusuratSilKaydet.BackgroundColor = Color.FromArgb(aktif ? "#D97706" : "#2A2F3A");
        BtnTedKusuratSilKaydet.Text = aktif
            ? $"{ParaFormat.Tl(_aktifTedKusuratFarki)} Küsüratı Sil & Kaydet"
            : (!yetkili ? "Küsürat Silme Yetkisi Kapalı" : "Küsüratı Sil & Kaydet (fark ≤ 5 ₺)");
    }

    private async void OnTedKusuratSilKaydetClicked(object? sender, EventArgs e)
    {
        if (_aktifTedarikci == null || _aktifTedKusuratFarki <= 0) return;
        await TedarikciOdemeKaydetAsync(_aktifTedKusuratFarki);
    }

    private async Task TedarikciOdemeKaydetAsync(decimal kusuratSilinen)
    {
        if (_aktifTedarikci == null) return;
        decimal nakit = Math.Max(0, ParaFormat.Oku(EntryTedOdemeNakit.Text));
        decimal iban = Math.Max(0, ParaFormat.Oku(EntryTedOdemeIban.Text));

        var eskiOd = _gunlukTedOdemeler.Where(o => o.TedarikciId == _aktifTedarikci.Id).ToList();
        decimal eskiNakit = eskiOd.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar);
        decimal eskiIban = eskiOd.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar);
        decimal eskiKusurat = eskiOd.Sum(o => o.KusuratSilinen);

        await DatabaseService.Instance.TedarikciOdemeNakitIbanKaydetAsync(SeciliTarihIso, _aktifTedarikci.Id, nakit, iban, kusuratSilinen);

        if (eskiNakit != nakit || eskiIban != iban || eskiKusurat != kusuratSilinen)
        {
            string kusuratNot = kusuratSilinen > 0 ? $" + {ParaFormat.Tl(kusuratSilinen)} küsürat silindi" : "";
            string eskiKusuratNot = eskiKusurat > 0 ? $" + {ParaFormat.Tl(eskiKusurat)} küsürat" : "";
            await DatabaseService.Instance.IslemLoglaAsync(
                "AnaKasa",
                kusuratSilinen > 0 ? "Küsürat" : "Tedarikçi Ödeme",
                _aktifTedarikci.Ad,
                $"Nakit {ParaFormat.TlBitisik(eskiNakit)} / IBAN {ParaFormat.TlBitisik(eskiIban)}{eskiKusuratNot}",
                $"Nakit {ParaFormat.TlBitisik(nakit)} / IBAN {ParaFormat.TlBitisik(iban)}{kusuratNot}",
                hedefTarihIso: SeciliTarihIso,
                kritikMi: kusuratSilinen > 0 || (KasiyerMi && GecmisGunMu(SeciliTarihIso)));
        }

        GelenSayiPopupOverlay.IsVisible = false;
        await TumunuYukleVeCizAsync();
    }

    private void OnGelenSayiIptalClicked(object? sender, EventArgs e) => GelenSayiPopupOverlay.IsVisible = false;

    private async void OnGelenSayiKaydetClicked(object? sender, EventArgs e)
    {
        if (_aktifTedarikci == null) return;

        if (_gelenGirisTipi == GelenGirisTipi.Odeme)
        {
            await TedarikciOdemeKaydetAsync(0m);
            return;
        }

        ParaFormat.TryOku(EntryGelenSayiDeger.Text, out decimal deger);

        if (_gelenGirisTipi == GelenGirisTipi.Iade && _aktifKasaUrun != null)
        {
            var mevcut = _gunlukGelenler.FirstOrDefault(x => x.TedarikciId == _aktifTedarikci.Id && x.KasaUrunId == _aktifKasaUrun.Id);
            int eskiIade = mevcut?.IadeAdet ?? 0;
            int yeniIade = Math.Max(0, (int)deger);

            await DatabaseService.Instance.GelenUrunKaydetAsync(new GelenUrunKayit
            {
                Tarih = SeciliTarihIso,
                TedarikciId = _aktifTedarikci.Id,
                KasaUrunId = _aktifKasaUrun.Id,
                GelenAdet = mevcut?.GelenAdet ?? 0,
                GelenDetay = mevcut?.GelenDetay ?? "",
                IadeAdet = yeniIade,
                BirimFiyat = _aktifTedBirimFiyat
            });

            if (eskiIade != yeniIade)
            {
                await DatabaseService.Instance.IslemLoglaAsync(
                    "AnaKasa",
                    "Tedarikçi İade",
                    $"{_aktifTedarikci.Ad} — {_aktifKasaUrun.Ad}",
                    $"İade: {eskiIade} adet",
                    $"İade: {yeniIade} adet",
                    hedefTarihIso: SeciliTarihIso,
                    kritikMi: KasiyerMi && GecmisGunMu(SeciliTarihIso));
            }
            GelenSayiPopupOverlay.IsVisible = false;
            await TumunuYukleVeCizAsync();
        }
        else if (_gelenGirisTipi == GelenGirisTipi.Gelen && _aktifKasaUrun != null)
        {
            int yeni = (int)deger;
            if (yeni > 0)
            {
                _aktifGelenSeferler.Add(yeni);
                await AktifGelenSeferleriKaydetAsync();
                EntryGelenSayiDeger.Text = "";
                GelenSeferListesiniCiz();
                EntryGelenSayiDeger.Focus();
            }
            else
            {
                GelenSayiPopupOverlay.IsVisible = false;
            }
        }
    }

    // =========================================================================
    // SEKME 3: ÇALIŞANLAR (ÖDENEN GÜNLER & AVANS)
    // =========================================================================
    private void CalisanlariCiz()
    {
        CalisanlarContainer.Children.Clear();

        int pasifSayisi = _tumCalisanlar.Count(c => !c.AktifMi);
        LblPasifCalisanFiltre.Text = $"Pasif Çalışanları Göster ({pasifSayisi})";

        decimal gunOdeme = _gunlukCalOdemeler.Where(o => o.Tur != "Avans").Sum(o => o.Tutar);
        decimal gunAvans = _gunlukCalOdemeler.Where(o => o.Tur == "Avans").Sum(o => o.Tutar);
        LblCalisanGunOzet.Text = $"Bugün Ödenen: {ParaFormat.Sayi(gunOdeme)} ₺  •  Avans: {ParaFormat.Sayi(gunAvans)} ₺";

        bool pasifleriGoster = SwPasifCalisanGoster.IsToggled;
        var liste = _tumCalisanlar
            .Where(c => pasifleriGoster || c.AktifMi)
            .OrderByDescending(c => c.AktifMi)
            .ThenBy(c => c.Ad)
            .ToList();

        if (liste.Count == 0)
        {
            CalisanlarContainer.Children.Add(new Label
            {
                Text = "Henüz çalışan eklenmedi. '+ Çalışan' butonundan çalışan ekleyebilirsiniz.",
                TextColor = Color.FromArgb("#8A94A6"),
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 20)
            });
            return;
        }

        foreach (var calisan in liste)
        {
            var bugunKayitlar = _gunlukCalOdemeler.Where(o => o.CalisanId == calisan.Id).ToList();

            var kart = new Border
            {
                BackgroundColor = calisan.AktifMi ? Color.FromArgb("#191C22") : Color.FromArgb("#15171C"),
                Stroke = bugunKayitlar.Count > 0 ? Color.FromArgb("#2E7D32") : (calisan.AktifMi ? Color.FromArgb("#2A2F3A") : Color.FromArgb("#3D2529")),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(16, 13)
            };

            var stack = new VerticalStackLayout { Spacing = 8 };

            var ustGrid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 8
            };

            var adStack = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
            var adSatir = new HorizontalStackLayout { Spacing = 8 };
            adSatir.Children.Add(new Label
            {
                Text = calisan.Ad,
                TextColor = calisan.AktifMi ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#8A94A6"),
                FontSize = 15.5,
                FontAttributes = FontAttributes.Bold
            });
            if (!calisan.AktifMi)
            {
                adSatir.Children.Add(new Border
                {
                    BackgroundColor = Color.FromArgb("#3D1C22"),
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Padding = new Thickness(6, 2),
                    Content = new Label { Text = "PASİF", TextColor = Color.FromArgb("#F28B82"), FontSize = 10, FontAttributes = FontAttributes.Bold }
                });
            }
            adStack.Children.Add(adSatir);
            if (!string.IsNullOrWhiteSpace(calisan.Gorev))
                adStack.Children.Add(new Label { Text = calisan.Gorev, TextColor = Color.FromArgb("#8A94A6"), FontSize = 12 });

            var adTap = new TapGestureRecognizer();
            adTap.Tapped += (s, e) => CalisanDuzenlePopupAc(calisan);
            adStack.GestureRecognizers.Add(adTap);

            var btnGunler = new Button
            {
                Text = "Günler",
                BackgroundColor = Color.FromArgb("#262D3B"),
                TextColor = Color.FromArgb("#90CAF9"),
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 36,
                Padding = new Thickness(12, 0),
                CornerRadius = 10
            };
            btnGunler.Clicked += async (s, e) => await CalisanGecmisAcAsync(calisan);

            var btnOde = new Button
            {
                Text = "+ Öde / Avans",
                BackgroundColor = Color.FromArgb("#2E7D32"),
                TextColor = Colors.White,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 36,
                Padding = new Thickness(12, 0),
                CornerRadius = 10
            };
            btnOde.Clicked += (s, e) => CalisanOdemePopupAc(calisan);

            ustGrid.Add(adStack, 0, 0);
            ustGrid.Add(btnGunler, 1, 0);
            ustGrid.Add(btnOde, 2, 0);
            stack.Add(ustGrid);

            foreach (var odeme in bugunKayitlar)
            {
                var oGrid = new Grid
                {
                    ColumnDefinitions =
                    {
                        new ColumnDefinition { Width = GridLength.Auto },
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = GridLength.Auto },
                        new ColumnDefinition { Width = GridLength.Auto }
                    },
                    ColumnSpacing = 8
                };

                bool avansMi = odeme.Tur == "Avans";
                oGrid.Add(new Border
                {
                    BackgroundColor = avansMi ? Color.FromArgb("#3D2B12") : Color.FromArgb("#152B1E"),
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Padding = new Thickness(8, 3),
                    VerticalOptions = LayoutOptions.Center,
                    Content = new Label
                    {
                        Text = avansMi ? "AVANS" : "ÖDENDİ",
                        TextColor = avansMi ? Color.FromArgb("#FFCC80") : Color.FromArgb("#81C784"),
                        FontSize = 10.5,
                        FontAttributes = FontAttributes.Bold
                    }
                }, 0, 0);

                string detay = string.IsNullOrWhiteSpace(odeme.Not) ? odeme.OdemeTipi : $"{odeme.OdemeTipi} • {odeme.Not}";
                oGrid.Add(new Label { Text = detay, TextColor = Color.FromArgb("#9AA3B2"), FontSize = 12, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation }, 1, 0);
                oGrid.Add(new Label { Text = $"{ParaFormat.Sayi(odeme.Tutar)} ₺", TextColor = Color.FromArgb("#F5F7FA"), FontSize = 13.5, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }, 2, 0);

                var btnSil = new Button { Text = "✕", BackgroundColor = Color.FromArgb("#3D1C22"), TextColor = Color.FromArgb("#F28B82"), FontSize = 11, WidthRequest = 30, HeightRequest = 28, Padding = 0, CornerRadius = 8 };
                btnSil.Clicked += async (s, e) =>
                {
                    await DatabaseService.Instance.CalisanOdemeSilAsync(odeme.Id);
                    await TumunuYukleVeCizAsync();
                };
                oGrid.Add(btnSil, 3, 0);

                var odemeSatir = new Border
                {
                    BackgroundColor = Color.FromArgb("#222731"),
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 10 },
                    Padding = new Thickness(10, 6),
                    Content = oGrid
                };
                var oTap = new TapGestureRecognizer();
                oTap.Tapped += (s, e) => CalisanOdemePopupAc(calisan, odeme);
                odemeSatir.GestureRecognizers.Add(oTap);
                stack.Add(odemeSatir);
            }

            kart.Content = stack;
            CalisanlarContainer.Children.Add(kart);
        }
    }

    private void OnPasifCalisanToggled(object? sender, ToggledEventArgs e)
        => CalisanlariCiz();

    private void OnYeniCalisanClicked(object? sender, EventArgs e)
    {
        _duzenlenenCalisan = null;
        LblCalisanPopupBaslik.Text = "Yeni Çalışan Ekle";
        EntryCalisanAd.Text = "";
        EntryCalisanGorev.Text = "";
        CalisanAktifPanel.IsVisible = false;
        PasifCalisanlarPanel.IsVisible = true;
        PasifCalisanlariCiz();
        CalisanPopupOverlay.IsVisible = true;
    }

    private void CalisanDuzenlePopupAc(Calisan calisan)
    {
        _duzenlenenCalisan = calisan;
        LblCalisanPopupBaslik.Text = "Çalışanı Düzenle";
        EntryCalisanAd.Text = calisan.Ad;
        EntryCalisanGorev.Text = calisan.Gorev;
        SwCalisanAktif.IsToggled = calisan.AktifMi;
        LblCalisanAktif.Text = calisan.AktifMi ? "Durum: Aktif" : "Durum: Pasif";
        LblCalisanAktif.TextColor = calisan.AktifMi ? Color.FromArgb("#81C784") : Color.FromArgb("#F28B82");
        CalisanAktifPanel.IsVisible = true;
        PasifCalisanlarPanel.IsVisible = false;
        CalisanPopupOverlay.IsVisible = true;
    }

    private void OnCalisanPopupAktifToggled(object? sender, ToggledEventArgs e)
    {
        LblCalisanAktif.Text = e.Value ? "Durum: Aktif" : "Durum: Pasif";
        LblCalisanAktif.TextColor = e.Value ? Color.FromArgb("#81C784") : Color.FromArgb("#F28B82");
    }

    private void PasifCalisanlariCiz()
    {
        PasifCalisanlarContainer.Children.Clear();
        var pasifler = _tumCalisanlar.Where(c => !c.AktifMi).OrderBy(c => c.Ad).ToList();
        LblPasifCalisanlarBaslik.Text = $"Pasif Çalışanlar ({pasifler.Count})";

        if (pasifler.Count == 0)
        {
            PasifCalisanlarContainer.Children.Add(new Label { Text = "Pasif çalışan yok.", TextColor = Color.FromArgb("#6B7485"), FontSize = 12 });
            return;
        }

        foreach (var c in pasifler)
        {
            var g = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } } };
            g.Add(new Label { Text = c.Ad, TextColor = Color.FromArgb("#F5F7FA"), FontSize = 13, VerticalOptions = LayoutOptions.Center }, 0, 0);
            var btn = new Button { Text = "Aktif Et", BackgroundColor = Color.FromArgb("#2E7D32"), TextColor = Colors.White, FontSize = 12, HeightRequest = 32, Padding = new Thickness(10, 0), CornerRadius = 8 };
            btn.Clicked += async (s, e) =>
            {
                await DatabaseService.Instance.CalisanAktiflikAyarlaAsync(c.Id, true);
                await TumunuYukleVeCizAsync();
                PasifCalisanlariCiz();
            };
            g.Add(btn, 1, 0);
            PasifCalisanlarContainer.Children.Add(new Border { BackgroundColor = Color.FromArgb("#222731"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(10, 6), Content = g });
        }
    }

    private void OnCalisanPopupIptalClicked(object? sender, EventArgs e) => CalisanPopupOverlay.IsVisible = false;

    private async void OnCalisanPopupKaydetClicked(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(EntryCalisanAd.Text))
        {
            await DisplayAlertAsync("Eksik Bilgi", "Çalışan adını girin.", "Tamam");
            return;
        }

        string ad = EntryCalisanAd.Text.Trim();
        string gorev = EntryCalisanGorev.Text?.Trim() ?? "";
        int haricId = _duzenlenenCalisan?.Id ?? 0;

        var ayni = await DatabaseService.Instance.CalisanAdlaGetirAsync(ad, haricId);
        if (ayni != null)
        {
            if (ayni.AktifMi)
            {
                await DisplayAlertAsync("Aynı İsimde Çalışan Var", $"'{ayni.Ad}' adında aktif bir çalışan zaten kayıtlı.", "Tamam");
                return;
            }

            if (_duzenlenenCalisan == null)
            {
                bool aktifEt = await DisplayAlertAsync("Pasif Kayıt Bulundu", $"'{ayni.Ad}' adında pasif bir çalışan kaydı var. Tekrar aktif edilsin mi?", "Tekrar Aktif Et", "İptal");
                if (!aktifEt) return;
                ayni.Ad = ad;
                ayni.Gorev = gorev;
                ayni.AktifMi = true;
                await DatabaseService.Instance.CalisanKaydetAsync(ayni);
                CalisanPopupOverlay.IsVisible = false;
                await TumunuYukleVeCizAsync();
                return;
            }

            await DisplayAlertAsync("Aynı İsimde Pasif Kayıt Var", $"'{ayni.Ad}' adında pasif bir çalışan zaten var.", "Tamam");
            return;
        }

        if (_duzenlenenCalisan == null)
            await DatabaseService.Instance.CalisanKaydetAsync(new Calisan { Ad = ad, Gorev = gorev, AktifMi = true });
        else
        {
            _duzenlenenCalisan.Ad = ad;
            _duzenlenenCalisan.Gorev = gorev;
            _duzenlenenCalisan.AktifMi = SwCalisanAktif.IsToggled;
            await DatabaseService.Instance.CalisanKaydetAsync(_duzenlenenCalisan);
        }

        CalisanPopupOverlay.IsVisible = false;
        await TumunuYukleVeCizAsync();
    }

    // Çalışan Ödeme / Avans Popup (Yeni veya Düzenleme)
    private void CalisanOdemePopupAc(Calisan calisan, CalisanOdeme? duzenlenecek = null)
    {
        _odemeCalisan = calisan;
        _duzenlenenCalisanOdeme = duzenlenecek;
        _calOdemeTur = duzenlenecek?.Tur ?? "Ödeme";
        _calOdemeTipi = duzenlenecek?.OdemeTipi ?? "Nakit";

        string tarihEtiket = duzenlenecek != null && DateTime.TryParseExact(duzenlenecek.Tarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
            ? dt.ToString("dd MMM yyyy", TrKultur)
            : (TarihSecici.Date ?? DateTime.Today).ToString("dd MMM yyyy", TrKultur);

        LblCalisanOdemeBaslik.Text = duzenlenecek == null
            ? $"{calisan.Ad} — {tarihEtiket}"
            : $"{calisan.Ad} — Ödemeyi Düzenle ({tarihEtiket})";
        EntryCalisanOdemeTutar.Text = duzenlenecek != null ? duzenlenecek.Tutar.ToString("0.##", CultureInfo.InvariantCulture) : "";
        EntryCalisanOdemeNot.Text = duzenlenecek?.Not ?? "";
        CalOdemeButonlariniGuncelle();
        CalisanOdemePopupOverlay.IsVisible = true;
        EntryCalisanOdemeTutar.Focus();
    }

    private void OnCalTurOdemeClicked(object? sender, EventArgs e) { _calOdemeTur = "Ödeme"; CalOdemeButonlariniGuncelle(); }
    private void OnCalTurAvansClicked(object? sender, EventArgs e) { _calOdemeTur = "Avans"; CalOdemeButonlariniGuncelle(); }
    private void OnCalNakitClicked(object? sender, EventArgs e) { _calOdemeTipi = "Nakit"; CalOdemeButonlariniGuncelle(); }
    private void OnCalIbanClicked(object? sender, EventArgs e) { _calOdemeTipi = "IBAN"; CalOdemeButonlariniGuncelle(); }

    private void CalOdemeButonlariniGuncelle()
    {
        BtnCalTurOdeme.BackgroundColor = _calOdemeTur == "Ödeme" ? Color.FromArgb("#1976D2") : Color.FromArgb("#222731");
        BtnCalTurOdeme.TextColor = _calOdemeTur == "Ödeme" ? Colors.White : Color.FromArgb("#9AA3B2");
        BtnCalTurAvans.BackgroundColor = _calOdemeTur == "Avans" ? Color.FromArgb("#C87008") : Color.FromArgb("#222731");
        BtnCalTurAvans.TextColor = _calOdemeTur == "Avans" ? Colors.White : Color.FromArgb("#9AA3B2");

        BtnCalNakit.BackgroundColor = _calOdemeTipi == "Nakit" ? Color.FromArgb("#2E7D32") : Color.FromArgb("#222731");
        BtnCalNakit.TextColor = _calOdemeTipi == "Nakit" ? Colors.White : Color.FromArgb("#9AA3B2");
        BtnCalIban.BackgroundColor = _calOdemeTipi == "IBAN" ? Color.FromArgb("#1976D2") : Color.FromArgb("#222731");
        BtnCalIban.TextColor = _calOdemeTipi == "IBAN" ? Colors.White : Color.FromArgb("#9AA3B2");
    }

    private void OnCalisanOdemeIptalClicked(object? sender, EventArgs e) => CalisanOdemePopupOverlay.IsVisible = false;

    private async void OnCalisanOdemeKaydetClicked(object? sender, EventArgs e)
    {
        if (_odemeCalisan == null) return;
        if (!ParaFormat.TryOku(EntryCalisanOdemeTutar.Text, out decimal tutar) || tutar <= 0)
        {
            await DisplayAlertAsync("Geçersiz Tutar", "Lütfen 0'dan büyük bir tutar girin.", "Tamam");
            return;
        }

        if (KasiyerMi && !(_isletmeAyar?.YetkiCalisan ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Çalışan ödeme yetkiniz kapalı.", "Tamam");
            return;
        }
        string hedefTarihCal = _duzenlenenCalisanOdeme?.Tarih ?? SeciliTarihIso;
        if (KasiyerMi && GecmisGunMu(hedefTarihCal) && !(_isletmeAyar?.YetkiGecmisDegistir ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Geçmiş gün kayıtlarını değiştirme yetkiniz kapalı.", "Tamam");
            return;
        }

        string eskiCalMetin = _duzenlenenCalisanOdeme != null
            ? $"{_duzenlenenCalisanOdeme.Tur}: {ParaFormat.Tl(_duzenlenenCalisanOdeme.Tutar)} ({_duzenlenenCalisanOdeme.OdemeTipi})"
            : "Yeni kayıt";

        if (_duzenlenenCalisanOdeme != null)
        {
            _duzenlenenCalisanOdeme.Tur = _calOdemeTur;
            _duzenlenenCalisanOdeme.Tutar = tutar;
            _duzenlenenCalisanOdeme.OdemeTipi = _calOdemeTipi;
            _duzenlenenCalisanOdeme.Not = EntryCalisanOdemeNot.Text?.Trim() ?? "";
            await DatabaseService.Instance.CalisanOdemeKaydetAsync(_duzenlenenCalisanOdeme);
            _duzenlenenCalisanOdeme = null;
        }
        else
        {
            await DatabaseService.Instance.CalisanOdemeKaydetAsync(new CalisanOdeme
            {
                Tarih = SeciliTarihIso,
                CalisanId = _odemeCalisan.Id,
                Tur = _calOdemeTur,
                Tutar = tutar,
                OdemeTipi = _calOdemeTipi,
                Not = EntryCalisanOdemeNot.Text?.Trim() ?? ""
            });
        }

        await DatabaseService.Instance.IslemLoglaAsync(
            "AnaKasa",
            "Çalışan",
            _odemeCalisan.Ad,
            eskiCalMetin,
            $"{_calOdemeTur}: {ParaFormat.Tl(tutar)} ({_calOdemeTipi})",
            hedefTarihIso: hedefTarihCal,
            kritikMi: KasiyerMi && GecmisGunMu(hedefTarihCal));

        CalisanOdemePopupOverlay.IsVisible = false;
        await TumunuYukleVeCizAsync();
        if (CalisanGecmisPopupOverlay.IsVisible)
            await CalisanGecmisCizAsync();
    }

    // Çalışan Ödenen Günler Geçmişi Popup
    private async Task CalisanGecmisAcAsync(Calisan calisan)
    {
        _gecmisCalisan = calisan;
        var dt = TarihSecici.Date ?? DateTime.Today;
        _calGecmisAy = new DateTime(dt.Year, dt.Month, 1);
        LblCalisanGecmisBaslik.Text = $"{calisan.Ad} — Ödenen Günler";
        await CalisanGecmisCizAsync();
        CalisanGecmisPopupOverlay.IsVisible = true;
    }

    private async void OnCalGecmisOncekiAyClicked(object? sender, EventArgs e)
    {
        _calGecmisAy = _calGecmisAy.AddMonths(-1);
        await CalisanGecmisCizAsync();
    }

    private async void OnCalGecmisSonrakiAyClicked(object? sender, EventArgs e)
    {
        _calGecmisAy = _calGecmisAy.AddMonths(1);
        await CalisanGecmisCizAsync();
    }

    private void OnCalisanGecmisKapatClicked(object? sender, EventArgs e) => CalisanGecmisPopupOverlay.IsVisible = false;

    private async Task CalisanGecmisCizAsync()
    {
        if (_gecmisCalisan == null) return;
        LblCalGecmisAy.Text = _calGecmisAy.ToString("MMMM yyyy", TrKultur);

        int gunSayisi = DateTime.DaysInMonth(_calGecmisAy.Year, _calGecmisAy.Month);
        string bas = new DateTime(_calGecmisAy.Year, _calGecmisAy.Month, 1).ToString("yyyy-MM-dd");
        string bit = new DateTime(_calGecmisAy.Year, _calGecmisAy.Month, gunSayisi).ToString("yyyy-MM-dd");

        var odemeler = await DatabaseService.Instance.CalisanKisiOdemeleriGetirAsync(_gecmisCalisan.Id, bas, bit);

        int odenenGunSayisi = odemeler.Select(o => o.Tarih).Distinct().Count();
        decimal topOdeme = odemeler.Where(o => o.Tur != "Avans").Sum(o => o.Tutar);
        decimal topAvans = odemeler.Where(o => o.Tur == "Avans").Sum(o => o.Tutar);

        LblCalGecmisOzet.Text = $"{odenenGunSayisi} gün ödeme yapıldı  •  Ödeme: {ParaFormat.Sayi(topOdeme)} ₺  •  Avans: {ParaFormat.Sayi(topAvans)} ₺";

        CalisanGecmisContainer.Children.Clear();
        if (odemeler.Count == 0)
        {
            CalisanGecmisContainer.Children.Add(new Label { Text = "Bu ayda ödeme kaydı bulunmuyor.", TextColor = Color.FromArgb("#6B7485"), FontSize = 12.5, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 14) });
            return;
        }

        foreach (var o in odemeler)
        {
            string tarihEtiket = DateTime.TryParseExact(o.Tarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
                ? dt.ToString("dd MMM ddd", TrKultur)
                : o.Tarih;

            bool avansMi = o.Tur == "Avans";
            var g = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = 92 },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 8
            };

            g.Add(new Label { Text = tarihEtiket, TextColor = Color.FromArgb("#F5F7FA"), FontSize = 12.5, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }, 0, 0);
            g.Add(new Border
            {
                BackgroundColor = avansMi ? Color.FromArgb("#3D2B12") : Color.FromArgb("#152B1E"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                Padding = new Thickness(6, 2),
                VerticalOptions = LayoutOptions.Center,
                Content = new Label { Text = avansMi ? "AVANS" : "ÖDEME", TextColor = avansMi ? Color.FromArgb("#FFCC80") : Color.FromArgb("#81C784"), FontSize = 10, FontAttributes = FontAttributes.Bold }
            }, 1, 0);

            string aciklama = string.IsNullOrWhiteSpace(o.Not) ? o.OdemeTipi : $"{o.OdemeTipi} • {o.Not}";
            g.Add(new Label { Text = aciklama, TextColor = Color.FromArgb("#9AA3B2"), FontSize = 11.5, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation }, 2, 0);
            g.Add(new Label { Text = $"{ParaFormat.Sayi(o.Tutar)} ₺", TextColor = Color.FromArgb("#F5F7FA"), FontSize = 13, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }, 3, 0);

            var btnSil = new Button { Text = "✕", BackgroundColor = Color.FromArgb("#3D1C22"), TextColor = Color.FromArgb("#F28B82"), FontSize = 11, WidthRequest = 28, HeightRequest = 26, Padding = 0, CornerRadius = 6 };
            btnSil.Clicked += async (s, e) =>
            {
                await DatabaseService.Instance.CalisanOdemeSilAsync(o.Id);
                await TumunuYukleVeCizAsync();
                await CalisanGecmisCizAsync();
            };
            g.Add(btnSil, 4, 0);

            var gecmisSatir = new Border
            {
                BackgroundColor = Color.FromArgb("#222731"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(10, 7),
                Content = g
            };
            var gTap = new TapGestureRecognizer();
            gTap.Tapped += (s, e) =>
            {
                if (_gecmisCalisan != null)
                    CalisanOdemePopupAc(_gecmisCalisan, o);
            };
            gecmisSatir.GestureRecognizers.Add(gTap);
            CalisanGecmisContainer.Children.Add(gecmisSatir);
        }
    }

    // =========================================================================
    // SEKME 4: GİDERLER (DİNAMİK GRUPLU + GÜNLÜK GEÇİCİ GİDER)
    // =========================================================================
    private void GiderKategoriFiltreYenile()
    {
        var secenekler = new List<string> { "Tüm Giderler", "Geçici Giderler" };
        secenekler.AddRange(_giderKategorileri.Select(k => k.Ad));

        string? onceki = PickerGiderKatFiltre.SelectedItem?.ToString();
        PickerGiderKatFiltre.ItemsSource = secenekler;
        if (!string.IsNullOrEmpty(onceki) && secenekler.Contains(onceki))
            PickerGiderKatFiltre.SelectedItem = onceki;
        else
            PickerGiderKatFiltre.SelectedIndex = 0;

        PickerGiderKatSec.ItemsSource = _giderKategorileri.Select(k => k.Ad).ToList();
    }

    private void GiderleriCiz()
    {
        GiderlerContainer.Children.Clear();

        decimal topNakit = _gunlukGiderler.Where(g => g.OdemeTipi != "IBAN").Sum(g => g.Tutar);
        decimal topIban = _gunlukGiderler.Where(g => g.OdemeTipi == "IBAN").Sum(g => g.Tutar);
        LblGiderGunOzet.Text = $"Bugün Toplam Gider: {ParaFormat.Sayi((topNakit + topIban))} ₺  (Nakit: {ParaFormat.Sayi(topNakit)} ₺ • IBAN: {ParaFormat.Sayi(topIban)} ₺)";

        string filtre = PickerGiderKatFiltre.SelectedItem?.ToString() ?? "Tüm Giderler";
        var filtreKat = _giderKategorileri.FirstOrDefault(k => k.Ad == filtre);

        var gosterilecekler = filtre switch
        {
            "Geçici Giderler" => _gunlukGiderler.Where(g => g.GeciciMi).ToList(),
            "Tüm Giderler" => _gunlukGiderler,
            _ => filtreKat != null ? _gunlukGiderler.Where(g => !g.GeciciMi && g.KategoriId == filtreKat.Id).ToList() : _gunlukGiderler
        };

        if (gosterilecekler.Count == 0)
        {
            GiderlerContainer.Children.Add(new Label
            {
                Text = "Bu gün için gider kaydı yok. '+ Gider Ekle' veya tek seferlik '+ Geçici Gider' kullanabilirsiniz.",
                TextColor = Color.FromArgb("#8A94A6"),
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 20)
            });
            return;
        }

        foreach (var gider in gosterilecekler)
        {
            string katAdi = gider.GeciciMi
                ? "GEÇİCİ"
                : (_giderKategorileri.FirstOrDefault(k => k.Id == gider.KategoriId)?.Ad ?? "Genel");

            var grid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 10
            };

            var solStack = new VerticalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center };
            var ust = new HorizontalStackLayout { Spacing = 8 };
            ust.Children.Add(new Border
            {
                BackgroundColor = gider.GeciciMi ? Color.FromArgb("#3D2B12") : Color.FromArgb("#262D3B"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                Padding = new Thickness(8, 2),
                Content = new Label
                {
                    Text = katAdi,
                    TextColor = gider.GeciciMi ? Color.FromArgb("#FFCC80") : Color.FromArgb("#90CAF9"),
                    FontSize = 10.5,
                    FontAttributes = FontAttributes.Bold
                }
            });
            ust.Children.Add(new Label
            {
                Text = gider.OdemeTipi,
                TextColor = gider.OdemeTipi == "IBAN" ? Color.FromArgb("#64B5F6") : Color.FromArgb("#81C784"),
                FontSize = 11,
                VerticalOptions = LayoutOptions.Center
            });
            solStack.Children.Add(ust);

            solStack.Children.Add(new Label
            {
                Text = string.IsNullOrWhiteSpace(gider.Aciklama) ? katAdi : gider.Aciklama,
                TextColor = Color.FromArgb("#F5F7FA"),
                FontSize = 14,
                FontAttributes = FontAttributes.Bold
            });

            var giderTap = new TapGestureRecognizer();
            giderTap.Tapped += (s, e) => GiderPopupAc(gider.GeciciMi, gider);
            solStack.GestureRecognizers.Add(giderTap);

            grid.Add(solStack, 0, 0);
            grid.Add(new Label
            {
                Text = $"{ParaFormat.Sayi(gider.Tutar)} ₺",
                TextColor = Color.FromArgb("#F28B82"),
                FontSize = 15,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center
            }, 1, 0);

            var btnSil = new Button { Text = "✕", BackgroundColor = Color.FromArgb("#3D1C22"), TextColor = Color.FromArgb("#F28B82"), FontSize = 12, WidthRequest = 32, HeightRequest = 30, Padding = 0, CornerRadius = 8, VerticalOptions = LayoutOptions.Center };
            btnSil.Clicked += async (s, e) =>
            {
                await DatabaseService.Instance.GiderKaydiSilAsync(gider.Id);
                await TumunuYukleVeCizAsync();
            };
            grid.Add(btnSil, 2, 0);

            GiderlerContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                Stroke = Color.FromArgb("#2A2F3A"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(14, 10),
                Content = grid
            });
        }
    }

    private void OnGiderKatFiltreDegisti(object? sender, EventArgs e) => GiderleriCiz();

    private async void OnGiderKatEkleClicked(object? sender, EventArgs e)
    {
        string? ad = await DisplayPromptAsync("Yeni Gider Grubu", "Grup adı girin (örn: Alışveriş, Temizlik, Yakıt):", "Ekle", "İptal");
        if (string.IsNullOrWhiteSpace(ad)) return;

        string temizAd = ad.Trim();
        var mevcut = await DatabaseService.Instance.GiderKategorisiAdlaGetirAsync(temizAd);
        if (mevcut != null)
        {
            if (mevcut.AktifMi)
            {
                await DisplayAlertAsync("Aynı Grup Var", $"'{mevcut.Ad}' adında bir gider grubu zaten var.", "Tamam");
                return;
            }
            mevcut.AktifMi = true;
            await DatabaseService.Instance.GiderKategorisiKaydetAsync(mevcut);
        }
        else
        {
            await DatabaseService.Instance.GiderKategorisiKaydetAsync(new GiderKategorisi { Ad = temizAd, AktifMi = true });
        }

        await TumunuYukleVeCizAsync();
    }

    private async void OnGiderKatSilClicked(object? sender, EventArgs e)
    {
        string? secili = PickerGiderKatFiltre.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(secili) || secili == "Tüm Giderler" || secili == "Geçici Giderler")
        {
            await DisplayAlertAsync("Uyarı", "Silmek için önce üstteki listeden bir gider grubu seçin.", "Tamam");
            return;
        }

        var kat = _giderKategorileri.FirstOrDefault(k => k.Ad == secili);
        if (kat == null) return;

        bool onay = await DisplayAlertAsync("Grubu Sil", $"'{kat.Ad}' gider grubunu pasife almak istediğinize emin misiniz? Geçmiş gider kayıtları korunur.", "Sil", "İptal");
        if (!onay) return;

        await DatabaseService.Instance.GiderKategorisiPasifeAlAsync(kat.Id);
        PickerGiderKatFiltre.SelectedIndex = 0;
        await TumunuYukleVeCizAsync();
    }

    private async void OnNormalGiderEkleClicked(object? sender, EventArgs e)
    {
        if (_giderKategorileri.Count == 0)
        {
            await DisplayAlertAsync("Grup Gerekli", "Kategorili gider eklemek için önce '+ Grup' butonundan bir gider grubu ekleyin (ya da tek seferlik '+ Geçici Gider' kullanın).", "Tamam");
            return;
        }
        GiderPopupAc(geciciMi: false);
    }

    private void OnGeciciGiderEkleClicked(object? sender, EventArgs e)
        => GiderPopupAc(geciciMi: true);

    private void GiderPopupAc(bool geciciMi, GiderKaydi? duzenlenecek = null)
    {
        _duzenlenenGider = duzenlenecek;
        _giderGeciciMi = duzenlenecek?.GeciciMi ?? geciciMi;
        _giderOdemeTipi = duzenlenecek?.OdemeTipi ?? "Nakit";

        LblGiderPopupBaslik.Text = duzenlenecek != null
            ? (_giderGeciciMi ? "Geçici Gideri Düzenle" : "Gideri Düzenle")
            : (_giderGeciciMi ? "Günlük Geçici Gider" : "Gider Ekle");

        GiderKatPickerWrapper.IsVisible = !_giderGeciciMi;
        if (!_giderGeciciMi && _giderKategorileri.Count > 0)
        {
            int katIdx = duzenlenecek != null
                ? _giderKategorileri.FindIndex(k => k.Id == duzenlenecek.KategoriId)
                : 0;
            PickerGiderKatSec.SelectedIndex = katIdx >= 0 ? katIdx : 0;
        }

        EntryGiderAciklama.Placeholder = _giderGeciciMi
            ? "Açıklama (örn: Ahmet'e borç verildi)"
            : "Açıklama (örn: Deterjan, Elektrik faturası)";
        EntryGiderAciklama.Text = duzenlenecek?.Aciklama ?? "";
        EntryGiderTutar.Text = duzenlenecek != null ? duzenlenecek.Tutar.ToString("0.##", CultureInfo.InvariantCulture) : "";
        GiderOdemeButonlariniGuncelle();
        GiderPopupOverlay.IsVisible = true;
        EntryGiderTutar.Focus();
    }

    private void OnGiderNakitClicked(object? sender, EventArgs e) { _giderOdemeTipi = "Nakit"; GiderOdemeButonlariniGuncelle(); }
    private void OnGiderIbanClicked(object? sender, EventArgs e) { _giderOdemeTipi = "IBAN"; GiderOdemeButonlariniGuncelle(); }

    private void GiderOdemeButonlariniGuncelle()
    {
        BtnGiderNakit.BackgroundColor = _giderOdemeTipi == "Nakit" ? Color.FromArgb("#2E7D32") : Color.FromArgb("#222731");
        BtnGiderNakit.TextColor = _giderOdemeTipi == "Nakit" ? Colors.White : Color.FromArgb("#9AA3B2");
        BtnGiderIban.BackgroundColor = _giderOdemeTipi == "IBAN" ? Color.FromArgb("#1976D2") : Color.FromArgb("#222731");
        BtnGiderIban.TextColor = _giderOdemeTipi == "IBAN" ? Colors.White : Color.FromArgb("#9AA3B2");
    }

    private void OnGiderPopupIptalClicked(object? sender, EventArgs e) => GiderPopupOverlay.IsVisible = false;

    private async void OnGiderPopupKaydetClicked(object? sender, EventArgs e)
    {
        if (!ParaFormat.TryOku(EntryGiderTutar.Text, out decimal tutar) || tutar <= 0)
        {
            await DisplayAlertAsync("Geçersiz Tutar", "Lütfen 0'dan büyük bir tutar girin.", "Tamam");
            return;
        }

        string aciklama = EntryGiderAciklama.Text?.Trim() ?? "";
        if (_giderGeciciMi && string.IsNullOrWhiteSpace(aciklama))
        {
            await DisplayAlertAsync("Eksik Bilgi", "Geçici gider için kısa bir açıklama girin.", "Tamam");
            return;
        }

        int katId = 0;
        if (!_giderGeciciMi)
        {
            string? seciliKatAd = PickerGiderKatSec.SelectedItem?.ToString();
            katId = _giderKategorileri.FirstOrDefault(k => k.Ad == seciliKatAd)?.Id ?? _giderKategorileri.FirstOrDefault()?.Id ?? 0;
        }

        if (KasiyerMi && !(_isletmeAyar?.YetkiGider ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Gider giriş yetkiniz kapalı.", "Tamam");
            return;
        }
        string hedefTarihGid = _duzenlenenGider?.Tarih ?? SeciliTarihIso;
        if (KasiyerMi && GecmisGunMu(hedefTarihGid) && !(_isletmeAyar?.YetkiGecmisDegistir ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Geçmiş gün kayıtlarını değiştirme yetkiniz kapalı.", "Tamam");
            return;
        }

        string eskiGidMetin = _duzenlenenGider != null
            ? $"{ParaFormat.Tl(_duzenlenenGider.Tutar)} ({_duzenlenenGider.OdemeTipi})"
            : "Yeni gider";

        if (_duzenlenenGider != null)
        {
            _duzenlenenGider.KategoriId = katId;
            _duzenlenenGider.GeciciMi = _giderGeciciMi;
            _duzenlenenGider.Aciklama = aciklama;
            _duzenlenenGider.Tutar = tutar;
            _duzenlenenGider.OdemeTipi = _giderOdemeTipi;
            await DatabaseService.Instance.GiderKaydiKaydetAsync(_duzenlenenGider);
            _duzenlenenGider = null;
        }
        else
        {
            await DatabaseService.Instance.GiderKaydiKaydetAsync(new GiderKaydi
            {
                Tarih = SeciliTarihIso,
                KategoriId = katId,
                GeciciMi = _giderGeciciMi,
                Aciklama = aciklama,
                Tutar = tutar,
                OdemeTipi = _giderOdemeTipi
            });
        }

        await DatabaseService.Instance.IslemLoglaAsync(
            "AnaKasa",
            "Gider",
            string.IsNullOrWhiteSpace(aciklama) ? "Gider Kaydı" : aciklama,
            eskiGidMetin,
            $"{ParaFormat.Tl(tutar)} ({_giderOdemeTipi})",
            hedefTarihIso: hedefTarihGid,
            kritikMi: KasiyerMi && GecmisGunMu(hedefTarihGid));

        GiderPopupOverlay.IsVisible = false;
        await TumunuYukleVeCizAsync();
    }

    // =========================================================================
    // SEKME 5: VERESİYE DEFTERİ (GELİR/GİDERE EKLENMEZ)
    // =========================================================================
    private void VeresiyeleriCiz()
    {
        VeresiyeKisilerContainer.Children.Clear();

        int pasifSayisi = _tumVeresiyeKisiler.Count(x => !x.AktifMi);
        LblPasifVeresiyeFiltre.Text = $"Pasif Kişileri Göster ({pasifSayisi})";

        var borcEkByKisi = _tumVeresiyeTariheKadar
            .Where(h => h.Tur != "Ödeme")
            .GroupBy(h => h.VeresiyeKisiId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Tutar));
        var odemeByKisi = _tumVeresiyeTariheKadar
            .Where(h => h.Tur == "Ödeme")
            .GroupBy(h => h.VeresiyeKisiId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Tutar));

        decimal genelToplamAlacak = 0;
        foreach (var k in _tumVeresiyeKisiler.Where(x => x.AktifMi))
        {
            decimal b = k.OncekiBorc
                        + (borcEkByKisi.TryGetValue(k.Id, out var be) ? be : 0)
                        - (odemeByKisi.TryGetValue(k.Id, out var od) ? od : 0);
            if (b > 0) genelToplamAlacak += b;
        }
        decimal bugunBorc = _gunlukVeresiyeHareketler.Where(h => h.Tur != "Ödeme").Sum(h => h.Tutar);
        decimal bugunOdeme = _gunlukVeresiyeHareketler.Where(h => h.Tur == "Ödeme").Sum(h => h.Tutar);
        LblVeresiyeGunOzet.Text = $"Toplam Alacak: {ParaFormat.Sayi(genelToplamAlacak)} ₺  •  Bugün: +{ParaFormat.Sayi(bugunBorc)} ₺ / -{ParaFormat.Sayi(bugunOdeme)} ₺";

        bool pasifGoster = SwPasifVeresiyeGoster.IsToggled;
        string arama = EntryVeresiyeAra?.Text?.Trim() ?? "";
        var liste = _tumVeresiyeKisiler
            .Where(k => pasifGoster || k.AktifMi)
            .Where(k => string.IsNullOrWhiteSpace(arama) || k.Ad.Contains(arama, StringComparison.CurrentCultureIgnoreCase))
            .ToList();

        if (liste.Count == 0)
        {
            VeresiyeKisilerContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                Stroke = Color.FromArgb("#2A2F3A"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(16, 20),
                Content = new Label
                {
                    Text = string.IsNullOrWhiteSpace(arama)
                        ? "Henüz veresiye kişisi yok. Sağ üstteki '+ Kişi Ekle' butonuyla ad ve önceki borç girerek başlayın."
                        : $"'{arama}' ile eşleşen veresiye kişisi bulunamadı.",
                    TextColor = Color.FromArgb("#8A94A6"),
                    FontSize = 13,
                    HorizontalTextAlignment = TextAlignment.Center
                }
            });
            return;
        }

        foreach (var kisi in liste)
        {
            decimal kalanBorc = kisi.OncekiBorc
                                + (borcEkByKisi.TryGetValue(kisi.Id, out var be) ? be : 0)
                                - (odemeByKisi.TryGetValue(kisi.Id, out var od) ? od : 0);
            var gunHareketleri = _gunlukVeresiyeHareketler.Where(h => h.VeresiyeKisiId == kisi.Id).ToList();

            var kart = new Border
            {
                BackgroundColor = kisi.AktifMi ? Color.FromArgb("#191C22") : Color.FromArgb("#15171C"),
                Stroke = kisi.AktifMi ? Color.FromArgb("#2A2F3A") : Color.FromArgb("#3D2529"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(14, 12)
            };

            var stack = new VerticalStackLayout { Spacing = 8 };

            var ust = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 10
            };

            var adStack = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
            var adSatir = new HorizontalStackLayout { Spacing = 6 };
            adSatir.Children.Add(new Label
            {
                Text = kisi.Ad,
                TextColor = kisi.AktifMi ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#8A94A6"),
                FontSize = 15.5,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center
            });
            if (!kisi.AktifMi)
            {
                adSatir.Children.Add(new Border
                {
                    BackgroundColor = Color.FromArgb("#3D1C22"),
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Padding = new Thickness(6, 2),
                    VerticalOptions = LayoutOptions.Center,
                    Content = new Label { Text = "PASİF", TextColor = Color.FromArgb("#F28B82"), FontSize = 9.5, FontAttributes = FontAttributes.Bold }
                });
            }
            adStack.Children.Add(adSatir);

            string altBilgi = $"Kalan Borç: {ParaFormat.Sayi(kalanBorc)} ₺" + (kisi.OncekiBorc > 0 ? $"  (Devir: {ParaFormat.Sayi(kisi.OncekiBorc)} ₺)" : "");
            adStack.Children.Add(new Label
            {
                Text = altBilgi,
                TextColor = kalanBorc > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#81C784"),
                FontSize = 13,
                FontAttributes = FontAttributes.Bold
            });
            if (!string.IsNullOrWhiteSpace(kisi.Not))
            {
                adStack.Children.Add(new Label
                {
                    Text = kisi.Not,
                    TextColor = Color.FromArgb("#8A94A6"),
                    FontSize = 11.5
                });
            }

            var tapAd = new TapGestureRecognizer();
            tapAd.Tapped += (s, e) => VeresiyeKisiDuzenlePopupAc(kisi);
            adStack.GestureRecognizers.Add(tapAd);

            var butonlar = new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
            var btnBorc = new Button
            {
                Text = "+ Borç",
                BackgroundColor = Color.FromArgb("#C87008"),
                TextColor = Colors.White,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 36,
                MinimumHeightRequest = 36,
                Padding = new Thickness(10, 0),
                CornerRadius = 9
            };
            btnBorc.Clicked += (s, e) => VeresiyeHareketPopupAc(kisi, "Borç", null);

            var btnOdeme = new Button
            {
                Text = "- Ödeme",
                BackgroundColor = Color.FromArgb("#2E7D32"),
                TextColor = Colors.White,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 36,
                MinimumHeightRequest = 36,
                Padding = new Thickness(10, 0),
                CornerRadius = 9
            };
            btnOdeme.Clicked += (s, e) => VeresiyeHareketPopupAc(kisi, "Ödeme", null);

            butonlar.Children.Add(btnBorc);
            butonlar.Children.Add(btnOdeme);

            ust.Add(adStack, 0, 0);
            ust.Add(butonlar, 1, 0);
            stack.Add(ust);

            foreach (var h in gunHareketleri)
            {
                bool odemeMi = h.Tur == "Ödeme";
                var satir = new Border
                {
                    BackgroundColor = odemeMi ? Color.FromArgb("#152B1E") : Color.FromArgb("#2A2116"),
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 10 },
                    Padding = new Thickness(10, 6)
                };
                var g = new Grid
                {
                    ColumnDefinitions =
                    {
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = GridLength.Auto },
                        new ColumnDefinition { Width = GridLength.Auto }
                    },
                    ColumnSpacing = 8
                };

                string acik = string.IsNullOrWhiteSpace(h.Not)
                    ? (odemeMi ? "Ödeme Alındı" : "Veresiye Eklendi")
                    : $"{(odemeMi ? "Ödeme" : "Veresiye")} • {h.Not}";
                g.Add(new Label
                {
                    Text = acik,
                    TextColor = odemeMi ? Color.FromArgb("#A5D6A7") : Color.FromArgb("#FFCC80"),
                    FontSize = 12.5,
                    VerticalOptions = LayoutOptions.Center
                }, 0, 0);
                g.Add(new Label
                {
                    Text = $"{(odemeMi ? "-" : "+")}{ParaFormat.Sayi(h.Tutar)} ₺",
                    TextColor = odemeMi ? Color.FromArgb("#81C784") : Color.FromArgb("#FFCC80"),
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    VerticalOptions = LayoutOptions.Center
                }, 1, 0);

                var btnSil = new Button
                {
                    Text = "✕",
                    BackgroundColor = Color.FromArgb("#3D1C22"),
                    TextColor = Color.FromArgb("#F28B82"),
                    FontSize = 11,
                    WidthRequest = 28,
                    HeightRequest = 26,
                    MinimumWidthRequest = 28,
                    MinimumHeightRequest = 26,
                    Padding = 0,
                    CornerRadius = 7
                };
                btnSil.Clicked += async (s, e) =>
                {
                    await DatabaseService.Instance.VeresiyeHareketSilAsync(h.Id);
                    await TumunuYukleVeCizAsync();
                };
                g.Add(btnSil, 2, 0);

                var tapH = new TapGestureRecognizer();
                tapH.Tapped += (s, e) => VeresiyeHareketPopupAc(kisi, h.Tur, h);
                satir.GestureRecognizers.Add(tapH);
                satir.Content = g;
                stack.Add(satir);
            }

            kart.Content = stack;
            VeresiyeKisilerContainer.Children.Add(kart);
        }
    }

    private void OnVeresiyeAraDegisti(object? sender, TextChangedEventArgs e)
        => VeresiyeleriCiz();

    private void OnPasifVeresiyeToggled(object? sender, ToggledEventArgs e)
        => VeresiyeleriCiz();

    private void OnYeniVeresiyeKisiClicked(object? sender, EventArgs e)
    {
        _duzenlenenVeresiyeKisi = null;
        LblVeresiyeKisiBaslik.Text = "Yeni Veresiye Kişisi";
        EntryVeresiyeKisiAd.Text = "";
        EntryVeresiyeOncekiBorc.Text = "0";
        EntryVeresiyeKisiNot.Text = "";
        VeresiyeKisiAktifPanel.IsVisible = false;
        PasifVeresiyelerPanel.IsVisible = true;
        PasifVeresiyeleriCiz();
        VeresiyeKisiPopupOverlay.IsVisible = true;
        EntryVeresiyeKisiAd.Focus();
    }

    private void VeresiyeKisiDuzenlePopupAc(VeresiyeKisi kisi)
    {
        _duzenlenenVeresiyeKisi = kisi;
        LblVeresiyeKisiBaslik.Text = "Veresiye Kişisini Düzenle";
        EntryVeresiyeKisiAd.Text = kisi.Ad;
        EntryVeresiyeOncekiBorc.Text = kisi.OncekiBorc.ToString("0.##", CultureInfo.InvariantCulture);
        EntryVeresiyeKisiNot.Text = kisi.Not;
        SwVeresiyeKisiAktif.IsToggled = kisi.AktifMi;
        LblVeresiyeKisiAktif.Text = kisi.AktifMi ? "Durum: Aktif" : "Durum: Pasif";
        LblVeresiyeKisiAktif.TextColor = kisi.AktifMi ? Color.FromArgb("#81C784") : Color.FromArgb("#F28B82");
        VeresiyeKisiAktifPanel.IsVisible = true;
        PasifVeresiyelerPanel.IsVisible = false;
        VeresiyeKisiPopupOverlay.IsVisible = true;
    }

    private void OnVeresiyeKisiAktifToggled(object? sender, ToggledEventArgs e)
    {
        LblVeresiyeKisiAktif.Text = e.Value ? "Durum: Aktif" : "Durum: Pasif";
        LblVeresiyeKisiAktif.TextColor = e.Value ? Color.FromArgb("#81C784") : Color.FromArgb("#F28B82");
    }

    private void PasifVeresiyeleriCiz()
    {
        PasifVeresiyelerContainer.Children.Clear();
        var pasifler = _tumVeresiyeKisiler.Where(k => !k.AktifMi).OrderBy(k => k.Ad).ToList();
        LblPasifVeresiyelerBaslik.Text = $"Pasif Veresiye Kişileri ({pasifler.Count})";

        if (pasifler.Count == 0)
        {
            PasifVeresiyelerContainer.Children.Add(new Label { Text = "Pasif kayıt yok.", TextColor = Color.FromArgb("#6B7485"), FontSize = 12 });
            return;
        }

        foreach (var k in pasifler)
        {
            var g = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } } };
            g.Add(new Label { Text = k.Ad, TextColor = Color.FromArgb("#F5F7FA"), FontSize = 13, VerticalOptions = LayoutOptions.Center }, 0, 0);
            var btn = new Button { Text = "Aktif Et", BackgroundColor = Color.FromArgb("#2E7D32"), TextColor = Colors.White, FontSize = 12, HeightRequest = 32, MinimumHeightRequest = 32, Padding = new Thickness(10, 0), CornerRadius = 8 };
            btn.Clicked += async (s, e) =>
            {
                await DatabaseService.Instance.VeresiyeKisiAktiflikAyarlaAsync(k.Id, true);
                await TumunuYukleVeCizAsync();
                PasifVeresiyeleriCiz();
            };
            g.Add(btn, 1, 0);
            PasifVeresiyelerContainer.Children.Add(new Border { BackgroundColor = Color.FromArgb("#222731"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(10, 6), Content = g });
        }
    }

    private void OnVeresiyeKisiIptalClicked(object? sender, EventArgs e) => VeresiyeKisiPopupOverlay.IsVisible = false;

    private async void OnVeresiyeKisiKaydetClicked(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(EntryVeresiyeKisiAd.Text))
        {
            await DisplayAlertAsync("Eksik Bilgi", "Lütfen veresiye adını / kişi adını girin.", "Tamam");
            return;
        }

        string ad = EntryVeresiyeKisiAd.Text.Trim();
        ParaFormat.TryOku(EntryVeresiyeOncekiBorc.Text, out decimal oncekiBorc);
        string not = EntryVeresiyeKisiNot.Text?.Trim() ?? "";
        int haricId = _duzenlenenVeresiyeKisi?.Id ?? 0;

        var ayni = await DatabaseService.Instance.VeresiyeKisiAdlaGetirAsync(ad, haricId);
        if (ayni != null)
        {
            if (ayni.AktifMi)
            {
                await DisplayAlertAsync("Aynı İsimde Kayıt Var", $"'{ayni.Ad}' adında aktif bir veresiye kaydı zaten mevcut.", "Tamam");
                return;
            }

            if (_duzenlenenVeresiyeKisi == null)
            {
                bool aktifEt = await DisplayAlertAsync("Pasif Kayıt Bulundu", $"'{ayni.Ad}' adında pasif bir kayıt var. Tekrar aktif edilsin mi?", "Tekrar Aktif Et", "İptal");
                if (!aktifEt) return;
                ayni.Ad = ad;
                ayni.OncekiBorc = oncekiBorc;
                ayni.Not = not;
                ayni.AktifMi = true;
                await DatabaseService.Instance.VeresiyeKisiKaydetAsync(ayni);
                VeresiyeKisiPopupOverlay.IsVisible = false;
                await TumunuYukleVeCizAsync();
                return;
            }

            await DisplayAlertAsync("Aynı İsimde Pasif Kayıt Var", $"'{ayni.Ad}' adında pasif bir kayıt zaten var.", "Tamam");
            return;
        }

        if (_duzenlenenVeresiyeKisi == null)
        {
            await DatabaseService.Instance.VeresiyeKisiKaydetAsync(new VeresiyeKisi
            {
                Ad = ad,
                OncekiBorc = oncekiBorc,
                Not = not,
                AktifMi = true
            });
        }
        else
        {
            _duzenlenenVeresiyeKisi.Ad = ad;
            _duzenlenenVeresiyeKisi.OncekiBorc = oncekiBorc;
            _duzenlenenVeresiyeKisi.Not = not;
            _duzenlenenVeresiyeKisi.AktifMi = SwVeresiyeKisiAktif.IsToggled;
            await DatabaseService.Instance.VeresiyeKisiKaydetAsync(_duzenlenenVeresiyeKisi);
        }

        VeresiyeKisiPopupOverlay.IsVisible = false;
        await TumunuYukleVeCizAsync();
    }

    private void VeresiyeHareketPopupAc(VeresiyeKisi kisi, string tur, VeresiyeHareket? duzenlenecek)
    {
        _hareketVeresiyeKisi = kisi;
        _duzenlenenVeresiyeHareket = duzenlenecek;
        _veresiyeHareketTur = duzenlenecek?.Tur ?? tur;

        string tarihEtiket = duzenlenecek != null && DateTime.TryParseExact(duzenlenecek.Tarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
            ? dt.ToString("dd MMM yyyy", TrKultur)
            : (TarihSecici.Date ?? DateTime.Today).ToString("dd MMM yyyy", TrKultur);

        LblVeresiyeHareketBaslik.Text = duzenlenecek == null
            ? $"{kisi.Ad} — {tarihEtiket}"
            : $"{kisi.Ad} — İşlemi Düzenle ({tarihEtiket})";
        EntryVeresiyeTutar.Text = duzenlenecek != null ? duzenlenecek.Tutar.ToString("0.##", CultureInfo.InvariantCulture) : "";
        EntryVeresiyeNot.Text = duzenlenecek?.Not ?? "";
        VeresiyeTurButonlariniGuncelle();
        VeresiyeHareketPopupOverlay.IsVisible = true;
        EntryVeresiyeTutar.Focus();
    }

    private void OnVerTurBorcClicked(object? sender, EventArgs e) { _veresiyeHareketTur = "Borç"; VeresiyeTurButonlariniGuncelle(); }
    private void OnVerTurOdemeClicked(object? sender, EventArgs e) { _veresiyeHareketTur = "Ödeme"; VeresiyeTurButonlariniGuncelle(); }

    private void VeresiyeTurButonlariniGuncelle()
    {
        bool borcMu = _veresiyeHareketTur != "Ödeme";
        BtnVerTurBorc.BackgroundColor = borcMu ? Color.FromArgb("#C87008") : Color.FromArgb("#222731");
        BtnVerTurBorc.TextColor = borcMu ? Colors.White : Color.FromArgb("#9AA3B2");
        BtnVerTurOdeme.BackgroundColor = !borcMu ? Color.FromArgb("#2E7D32") : Color.FromArgb("#222731");
        BtnVerTurOdeme.TextColor = !borcMu ? Colors.White : Color.FromArgb("#9AA3B2");
    }

    private void OnVeresiyeHareketIptalClicked(object? sender, EventArgs e) => VeresiyeHareketPopupOverlay.IsVisible = false;

    private async void OnVeresiyeHareketKaydetClicked(object? sender, EventArgs e)
    {
        if (_hareketVeresiyeKisi == null) return;
        if (!ParaFormat.TryOku(EntryVeresiyeTutar.Text, out decimal tutar) || tutar <= 0)
        {
            await DisplayAlertAsync("Geçersiz Tutar", "Lütfen 0'dan büyük bir TL tutarı girin.", "Tamam");
            return;
        }

        if (KasiyerMi && !(_isletmeAyar?.YetkiVeresiye ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Veresiye işlem yetkiniz kapalı.", "Tamam");
            return;
        }
        string hedefTarihVer = _duzenlenenVeresiyeHareket?.Tarih ?? SeciliTarihIso;
        if (KasiyerMi && GecmisGunMu(hedefTarihVer) && !(_isletmeAyar?.YetkiGecmisDegistir ?? true))
        {
            await DisplayAlertAsync("Yetki Kapalı", "Geçmiş gün kayıtlarını değiştirme yetkiniz kapalı.", "Tamam");
            return;
        }

        string eskiVerMetin = _duzenlenenVeresiyeHareket != null
            ? $"{_duzenlenenVeresiyeHareket.Tur}: {ParaFormat.Tl(_duzenlenenVeresiyeHareket.Tutar)}"
            : "Yeni hareket";

        if (_duzenlenenVeresiyeHareket != null)
        {
            _duzenlenenVeresiyeHareket.Tur = _veresiyeHareketTur;
            _duzenlenenVeresiyeHareket.Tutar = tutar;
            _duzenlenenVeresiyeHareket.Not = EntryVeresiyeNot.Text?.Trim() ?? "";
            await DatabaseService.Instance.VeresiyeHareketKaydetAsync(_duzenlenenVeresiyeHareket);
            _duzenlenenVeresiyeHareket = null;
        }
        else
        {
            await DatabaseService.Instance.VeresiyeHareketKaydetAsync(new VeresiyeHareket
            {
                Tarih = SeciliTarihIso,
                VeresiyeKisiId = _hareketVeresiyeKisi.Id,
                Tur = _veresiyeHareketTur,
                Tutar = tutar,
                Not = EntryVeresiyeNot.Text?.Trim() ?? ""
            });
        }

        await DatabaseService.Instance.IslemLoglaAsync(
            "AnaKasa",
            "Veresiye",
            _hareketVeresiyeKisi.Ad,
            eskiVerMetin,
            $"{_veresiyeHareketTur}: {ParaFormat.Tl(tutar)}",
            hedefTarihIso: hedefTarihVer,
            kritikMi: KasiyerMi && GecmisGunMu(hedefTarihVer));

        VeresiyeHareketPopupOverlay.IsVisible = false;
        await TumunuYukleVeCizAsync();
    }
}
