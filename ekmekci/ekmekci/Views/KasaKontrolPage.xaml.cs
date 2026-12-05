using System.Globalization;
using System.Text;
using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;

namespace ekmekci.Views;

public partial class KasaKontrolPage : ContentPage
{
    private enum KasaRaporModu { GunBazli, KasaDevri, GrupGiderler, TedarikciGelen, CalisanOdemeleri, Veresiye }

    private KasaRaporModu _aktifMod = KasaRaporModu.GunBazli;
    private DateTime _seciliAy = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private int _cizimVersiyonu;
    private bool _pickerYukleniyor;
    private List<Calisan> _pickerCalisanlar = new();
    private List<Tedarikci> _pickerTedarikciler = new();
    private List<VeresiyeKisi> _pickerVeresiyeler = new();
    private List<(string Anahtar, string Etiket)> _pickerGiderGruplari = new();

    private static readonly CultureInfo TrKultur = new("tr-TR");

    public KasaKontrolPage()
    {
        InitializeComponent();
        GunTarihSecici.Date = DateTime.Today;
        AyBasliginiGuncelle();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (ayar == null || (!ayar.PatronMu && !(ayar.KasiyerMu && ayar.YetkiKasaKontrol)))
        {
            await Shell.Current.GoToAsync("//MainPage");
            return;
        }
        await ModuAyarlaAsync(_aktifMod);
    }

    private async void OnTabGunBazliClicked(object? sender, EventArgs e) => await ModuAyarlaAsync(KasaRaporModu.GunBazli);
    private async void OnTabDevirClicked(object? sender, EventArgs e) => await ModuAyarlaAsync(KasaRaporModu.KasaDevri);
    private async void OnTabGiderClicked(object? sender, EventArgs e) => await ModuAyarlaAsync(KasaRaporModu.GrupGiderler);
    private async void OnTabTedarikciClicked(object? sender, EventArgs e) => await ModuAyarlaAsync(KasaRaporModu.TedarikciGelen);
    private async void OnTabCalisanClicked(object? sender, EventArgs e) => await ModuAyarlaAsync(KasaRaporModu.CalisanOdemeleri);
    private async void OnTabVeresiyeClicked(object? sender, EventArgs e) => await ModuAyarlaAsync(KasaRaporModu.Veresiye);

    private void OnOncekiGunClicked(object? sender, EventArgs e)
        => GunTarihSecici.Date = (GunTarihSecici.Date ?? DateTime.Today).AddDays(-1);

    private void OnSonrakiGunClicked(object? sender, EventArgs e)
        => GunTarihSecici.Date = (GunTarihSecici.Date ?? DateTime.Today).AddDays(1);

    private async void OnGunTarihDegisti(object? sender, DateChangedEventArgs e)
    {
        if (_aktifMod == KasaRaporModu.GunBazli)
            await RaporuCizAsync();
    }

    private async void OnOncekiAyClicked(object? sender, EventArgs e)
    {
        if (_seciliAy.Year <= 2000 && _seciliAy.Month <= 1) return;
        _seciliAy = _seciliAy.AddMonths(-1);
        AyBasliginiGuncelle();
        await RaporuCizAsync();
    }

    private async void OnSonrakiAyClicked(object? sender, EventArgs e)
    {
        if (_seciliAy.Year >= 2100 && _seciliAy.Month >= 12) return;
        _seciliAy = _seciliAy.AddMonths(1);
        AyBasliginiGuncelle();
        await RaporuCizAsync();
    }

    private void AyBasliginiGuncelle()
        => LblSeciliAy.Text = _seciliAy.ToString("MMMM yyyy", TrKultur);

    private async Task ModuAyarlaAsync(KasaRaporModu mod)
    {
        _aktifMod = mod;
        SekmeRengi(BtnTabGunBazli, mod == KasaRaporModu.GunBazli);
        SekmeRengi(BtnTabDevir, mod == KasaRaporModu.KasaDevri);
        SekmeRengi(BtnTabGider, mod == KasaRaporModu.GrupGiderler);
        SekmeRengi(BtnTabTedarikci, mod == KasaRaporModu.TedarikciGelen);
        SekmeRengi(BtnTabCalisan, mod == KasaRaporModu.CalisanOdemeleri);
        SekmeRengi(BtnTabVeresiye, mod == KasaRaporModu.Veresiye);

        GunNavigasyonBar.IsVisible = mod == KasaRaporModu.GunBazli;
        AyNavigasyonBar.IsVisible = mod != KasaRaporModu.GunBazli;
        PickerFiltreWrapper.IsVisible = mod == KasaRaporModu.GrupGiderler
                                        || mod == KasaRaporModu.TedarikciGelen
                                        || mod == KasaRaporModu.CalisanOdemeleri
                                        || mod == KasaRaporModu.Veresiye;

        if (mod == KasaRaporModu.GrupGiderler)
            await GiderFiltreYukleAsync();
        else if (mod == KasaRaporModu.TedarikciGelen)
            await TedarikciPickerYukleAsync();
        else if (mod == KasaRaporModu.CalisanOdemeleri)
            await CalisanPickerYukleAsync();
        else if (mod == KasaRaporModu.Veresiye)
            await VeresiyePickerYukleAsync();

        await RaporuCizAsync();
    }

    private async Task VeresiyePickerYukleAsync()
    {
        _pickerYukleniyor = true;
        int oncekiId = (PickerFiltre.SelectedIndex > 0 && PickerFiltre.SelectedIndex - 1 < _pickerVeresiyeler.Count)
            ? _pickerVeresiyeler[PickerFiltre.SelectedIndex - 1].Id
            : 0;

        _pickerVeresiyeler = await DatabaseService.Instance.VeresiyeKisileriniGetirAsync(sadeceAktif: false);

        var secenekler = new List<string> { "Tüm Veresiye Kişileri (Özet)" };
        secenekler.AddRange(_pickerVeresiyeler.Select(k => k.AktifMi ? k.Ad : $"{k.Ad} (Pasif)"));

        PickerFiltre.Title = "Veresiye Kişisi Seçin";
        PickerFiltre.ItemsSource = secenekler;
        int yeniIdx = oncekiId > 0 ? _pickerVeresiyeler.FindIndex(k => k.Id == oncekiId) + 1 : 0;
        PickerFiltre.SelectedIndex = yeniIdx >= 0 ? yeniIdx : 0;
        _pickerYukleniyor = false;
    }

    private async Task TedarikciPickerYukleAsync()
    {
        _pickerYukleniyor = true;
        int oncekiId = (PickerFiltre.SelectedIndex > 0 && PickerFiltre.SelectedIndex - 1 < _pickerTedarikciler.Count)
            ? _pickerTedarikciler[PickerFiltre.SelectedIndex - 1].Id
            : 0;

        _pickerTedarikciler = await DatabaseService.Instance.TedarikcileriGetirAsync(sadeceAktif: false);

        var secenekler = new List<string> { "Tüm Tedarikçiler (Özet)" };
        secenekler.AddRange(_pickerTedarikciler.Select(t => t.AktifMi ? t.Ad : $"{t.Ad} (Pasif)"));

        PickerFiltre.Title = "Tedarikçi Seçin";
        PickerFiltre.ItemsSource = secenekler;
        int yeniIdx = oncekiId > 0 ? _pickerTedarikciler.FindIndex(t => t.Id == oncekiId) + 1 : 0;
        PickerFiltre.SelectedIndex = yeniIdx >= 0 ? yeniIdx : 0;
        _pickerYukleniyor = false;
    }

    private async Task GiderFiltreYukleAsync()
    {
        _pickerYukleniyor = true;
        string oncekiAnahtar = (PickerFiltre.SelectedIndex >= 0 && PickerFiltre.SelectedIndex < _pickerGiderGruplari.Count)
            ? _pickerGiderGruplari[PickerFiltre.SelectedIndex].Anahtar
            : "TUMU";

        var kategoriler = await DatabaseService.Instance.GiderKategorileriniGetirAsync(sadeceAktif: false);

        _pickerGiderGruplari = new List<(string Anahtar, string Etiket)>
        {
            ("TUMU", "Tüm Gider Grupları (Özet)"),
            ("GELEN", "Gelen Ürün Ödemeleri"),
            ("CAL_ODEME", "Çalışan Ödemeleri"),
            ("CAL_AVANS", "Çalışan Avansları")
        };

        foreach (var k in kategoriler)
            _pickerGiderGruplari.Add(($"KAT:{k.Id}", k.AktifMi ? k.Ad : $"{k.Ad} (Pasif)"));

        _pickerGiderGruplari.Add(("GECICI", "Geçici Giderler"));

        PickerFiltre.Title = "Gider Grubu Seçin";
        PickerFiltre.ItemsSource = _pickerGiderGruplari.Select(x => x.Etiket).ToList();
        int yeniIdx = _pickerGiderGruplari.FindIndex(x => x.Anahtar == oncekiAnahtar);
        PickerFiltre.SelectedIndex = yeniIdx >= 0 ? yeniIdx : 0;
        _pickerYukleniyor = false;
    }

    private async Task CalisanPickerYukleAsync()
    {
        _pickerYukleniyor = true;
        int oncekiId = (PickerFiltre.SelectedIndex > 0 && PickerFiltre.SelectedIndex - 1 < _pickerCalisanlar.Count)
            ? _pickerCalisanlar[PickerFiltre.SelectedIndex - 1].Id
            : 0;

        _pickerCalisanlar = await DatabaseService.Instance.CalisanlariGetirAsync(sadeceAktif: false);

        var secenekler = new List<string> { "Tüm Çalışanlar (Özet)" };
        secenekler.AddRange(_pickerCalisanlar.Select(c => c.AktifMi ? c.Ad : $"{c.Ad} (Pasif)"));

        PickerFiltre.Title = "Çalışan Seçin";
        PickerFiltre.ItemsSource = secenekler;
        int yeniIdx = oncekiId > 0 ? _pickerCalisanlar.FindIndex(c => c.Id == oncekiId) + 1 : 0;
        PickerFiltre.SelectedIndex = yeniIdx >= 0 ? yeniIdx : 0;
        _pickerYukleniyor = false;
    }

    private async void OnFiltreDegisti(object? sender, EventArgs e)
    {
        if (_pickerYukleniyor) return;
        await RaporuCizAsync();
    }

    private static void SekmeRengi(Button btn, bool aktif)
    {
        btn.BackgroundColor = aktif ? Color.FromArgb("#1976D2") : Color.FromArgb("#222731");
        btn.TextColor = aktif ? Colors.White : Color.FromArgb("#9AA3B2");
    }

    private async Task RaporuCizAsync()
    {
        int versiyon = ++_cizimVersiyonu;
        KasaRaporModu mod = _aktifMod;
        DateTime seciliGun = GunTarihSecici.Date ?? DateTime.Today;
        DateTime seciliAy = new(_seciliAy.Year, _seciliAy.Month, 1);
        int filtreIndex = PickerFiltre.SelectedIndex;
        BtnTedEkstrePaylas.IsVisible = (mod == KasaRaporModu.TedarikciGelen && filtreIndex > 0 && filtreIndex - 1 < _pickerTedarikciler.Count)
                                       || (mod == KasaRaporModu.Veresiye && filtreIndex > 0 && filtreIndex - 1 < _pickerVeresiyeler.Count);

        try
        {
            if (mod == KasaRaporModu.GunBazli)
                await GunBazliGelirGiderCizAsync(versiyon, seciliGun);
            else if (mod == KasaRaporModu.KasaDevri)
                await KasaDevriCizAsync(versiyon, seciliAy);
            else if (mod == KasaRaporModu.GrupGiderler)
                await GrupGiderlerCizAsync(versiyon, seciliAy, filtreIndex);
            else if (mod == KasaRaporModu.TedarikciGelen)
                await TedarikciGelenCizAsync(versiyon, seciliAy, filtreIndex);
            else if (mod == KasaRaporModu.Veresiye)
                await VeresiyeKontrolCizAsync(versiyon, seciliAy, filtreIndex);
            else
                await CalisanOdemeleriCizAsync(versiyon, seciliAy, filtreIndex);
        }
        catch (Exception ex)
        {
            if (versiyon == _cizimVersiyonu)
            {
                TabloyuTemizle();
                BosMesajGoster($"Kasa raporu oluşturulamadı: {ex.Message}");
            }
        }
    }

    private void TabloyuTemizle()
    {
        RaporGrid.Children.Clear();
        RaporGrid.RowDefinitions.Clear();
        RaporGrid.ColumnDefinitions.Clear();
        OzetKartContainer.Children.Clear();
    }

    private void BosMesajGoster(string mesaj)
    {
        RaporGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = 340 });
        RaporGrid.RowDefinitions.Add(new RowDefinition { Height = 64 });
        RaporGrid.Add(new Label
        {
            Text = mesaj,
            TextColor = Color.FromArgb("#9AA3B2"),
            FontSize = 13,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            Padding = new Thickness(12)
        }, 0, 0);
    }

    // =========================================================================
    // 0. GÜN BAZLI TÜM GELİR VE GİDER KONTROLÜ
    // =========================================================================
    private async Task GunBazliGelirGiderCizAsync(int versiyon, DateTime seciliGun)
    {
        string tarihIso = seciliGun.ToString("yyyy-MM-dd");

        var kasaGelir = await DatabaseService.Instance.GunlukKasaGelirGetirAsync(tarihIso);
        var tahsilatlar = await DatabaseService.Instance.GunlukTahsilatlariGetirAsync(tarihIso);
        var tedOdemeler = await DatabaseService.Instance.GunlukTedarikciOdemeleriGetirAsync(tarihIso);
        var tedarikciler = await DatabaseService.Instance.TedarikcileriGetirAsync(sadeceAktif: false);
        var calOdemeler = await DatabaseService.Instance.GunlukCalisanOdemeleriGetirAsync(tarihIso);
        var calisanlar = await DatabaseService.Instance.CalisanlariGetirAsync(sadeceAktif: false);
        var giderler = await DatabaseService.Instance.GunlukGiderleriGetirAsync(tarihIso);
        var kategoriler = await DatabaseService.Instance.GiderKategorileriniGetirAsync(sadeceAktif: false);

        if (versiyon != _cizimVersiyonu) return;
        TabloyuTemizle();

        var satirlar = new List<(bool GelirMi, string Grup, string Detay, string OdemeTipi, decimal Tutar)>();

        // --- GELİRLER ---
        if (kasaGelir != null)
        {
            string notEk = string.IsNullOrWhiteSpace(kasaGelir.Not) ? "Fırın İçi Satış" : kasaGelir.Not;
            if (kasaGelir.TezgahNakit > 0)
                satirlar.Add((true, "Tezgah Geliri", notEk, "Nakit", kasaGelir.TezgahNakit));
            if (kasaGelir.TezgahPos > 0)
                satirlar.Add((true, "Tezgah Geliri", notEk, "POS", kasaGelir.TezgahPos));
            if (kasaGelir.TezgahIban > 0)
                satirlar.Add((true, "Tezgah Geliri", notEk, "IBAN", kasaGelir.TezgahIban));
        }

        // Servis gelirleri dükkan dükkan değil tek kalemde özetlenir
        var gecerliTahsilatlar = tahsilatlar.Where(x => x.Tutar > 0).ToList();
        decimal servisNakit = gecerliTahsilatlar.Where(x => x.OdemeTipi != "IBAN").Sum(x => x.Tutar);
        decimal servisIban = gecerliTahsilatlar.Where(x => x.OdemeTipi == "IBAN").Sum(x => x.Tutar);
        decimal servisToplam = servisNakit + servisIban;
        if (servisToplam > 0)
        {
            int dukkanSayisi = gecerliTahsilatlar.Select(x => x.MusteriId).Distinct().Count();
            string servisTip = servisNakit > 0 && servisIban > 0
                ? "N+İ"
                : (servisIban > 0 ? "IBAN" : "Nakit");
            string servisDetay = servisNakit > 0 && servisIban > 0
                ? $"{dukkanSayisi} dükkan (N: {ParaFormat.Sayi(servisNakit)} • İ: {ParaFormat.Sayi(servisIban)})"
                : $"{dukkanSayisi} dükkan tahsilatı";
            satirlar.Add((true, "Servis Geliri", servisDetay, servisTip, servisToplam));
        }

        // --- GİDERLER / ÇIKIŞLAR ---
        foreach (var o in tedOdemeler.Where(x => x.Tutar > 0))
        {
            string tAd = tedarikciler.FirstOrDefault(t => t.Id == o.TedarikciId)?.Ad ?? $"Tedarikçi #{o.TedarikciId}";
            string det = string.IsNullOrWhiteSpace(o.Not) ? tAd : $"{tAd} ({o.Not})";
            satirlar.Add((false, "Tedarikçi Ödemesi", det, o.OdemeTipi, o.Tutar));
        }

        foreach (var c in calOdemeler.Where(x => x.Tutar > 0))
        {
            string cAd = calisanlar.FirstOrDefault(x => x.Id == c.CalisanId)?.Ad ?? $"Çalışan #{c.CalisanId}";
            string grup = c.Tur == "Avans" ? "Çalışan Avansı" : "Çalışan Ödemesi";
            string det = string.IsNullOrWhiteSpace(c.Not) ? cAd : $"{cAd} ({c.Not})";
            satirlar.Add((false, grup, det, c.OdemeTipi, c.Tutar));
        }

        foreach (var g in giderler.Where(x => x.Tutar > 0))
        {
            string grup = g.GeciciMi
                ? "Geçici Gider"
                : (kategoriler.FirstOrDefault(k => k.Id == g.KategoriId)?.Ad ?? "Genel Gider");
            string det = string.IsNullOrWhiteSpace(g.Aciklama) ? grup : g.Aciklama;
            satirlar.Add((false, grup, det, g.OdemeTipi, g.Tutar));
        }

        decimal topGelir = satirlar.Where(s => s.GelirMi).Sum(s => s.Tutar);
        decimal topGider = satirlar.Where(s => !s.GelirMi).Sum(s => s.Tutar);
        decimal nakitGelir = (kasaGelir?.TezgahNakit ?? 0) + servisNakit;
        decimal nakitGider = satirlar.Where(s => !s.GelirMi && s.OdemeTipi != "IBAN").Sum(s => s.Tutar);
        decimal netNakit = nakitGelir - nakitGider;
        decimal genelNet = topGelir - topGider;

        OzetKartEkle("Toplam Gelir", $"{ParaFormat.Sayi(topGelir)} ₺", "#81C784");
        OzetKartEkle("Toplam Gider", $"{ParaFormat.Sayi(topGider)} ₺", "#F28B82");
        OzetKartEkle("Nakit Gelir / Çıkış", $"{ParaFormat.Sayi(nakitGelir)} / {ParaFormat.Sayi(nakitGider)} ₺", "#90CAF9");
        OzetKartEkle("Gün Sonu Net Nakit", $"{ParaFormat.Sayi(netNakit)} ₺", netNakit >= 0 ? "#A5D6A7" : "#F28B82");
        OzetKartEkle("Günlük Genel Net", $"{ParaFormat.Sayi(genelNet)} ₺", genelNet >= 0 ? "#FFCC80" : "#F28B82");

        if (satirlar.Count == 0)
        {
            BosMesajGoster($"{seciliGun.ToString("dd MMMM yyyy", TrKultur)} tarihinde gelir veya gider kaydı bulunmuyor.");
            return;
        }

        int[] genislikler = { 76, 138, 175, 76, 102 };
        string[] basliklar = { "Tür", "Kalem / Grup", "Detay / Kişi", "Tip", "Tutar" };
        TabloIskeletiKur(genislikler, basliklar, satirlar.Count + 3);

        for (int i = 0; i < satirlar.Count; i++)
        {
            var s = satirlar[i];
            int r = i + 1;
            string bg = s.GelirMi ? "#132419" : "#28161B";
            Color turRenk = s.GelirMi ? Color.FromArgb("#81C784") : Color.FromArgb("#F28B82");
            Color tipRenk = s.OdemeTipi == "N+İ"
                ? Color.FromArgb("#FFCC80")
                : (s.OdemeTipi == "IBAN"
                    ? Color.FromArgb("#90CAF9")
                    : (s.OdemeTipi == "POS" ? Color.FromArgb("#4FC3F7") : Color.FromArgb("#A5D6A7")));

            HucreEkle(s.GelirMi ? "GELİR" : "GİDER", r, 0, bg, turRenk, FontAttributes.Bold);
            HucreEkle(s.Grup, r, 1, bg, Color.FromArgb("#F5F7FA"), FontAttributes.Bold);
            HucreEkle(s.Detay, r, 2, bg, Color.FromArgb("#D0D7E2"));
            HucreEkle(s.OdemeTipi, r, 3, bg, tipRenk, FontAttributes.Bold);
            HucreEkle($"{(s.GelirMi ? "+" : "-")}{ParaFormat.Sayi(s.Tutar)} ₺", r, 4, bg, turRenk, FontAttributes.Bold);
        }

        int rGelir = satirlar.Count + 1;
        HucreEkle("TOPLAM", rGelir, 0, "#1B4326", Colors.White, FontAttributes.Bold);
        HucreEkle("Günlük Toplam Gelir", rGelir, 1, "#1B4326", Colors.White, FontAttributes.Bold);
        HucreEkle($"{satirlar.Count(x => x.GelirMi)} gelir kalemi", rGelir, 2, "#1B4326", Color.FromArgb("#A5D6A7"));
        HucreEkle("—", rGelir, 3, "#1B4326", Color.FromArgb("#A5D6A7"));
        HucreEkle($"+{ParaFormat.Sayi(topGelir)} ₺", rGelir, 4, "#1B4326", Colors.White, FontAttributes.Bold);

        int rGider = satirlar.Count + 2;
        HucreEkle("TOPLAM", rGider, 0, "#4B2228", Colors.White, FontAttributes.Bold);
        HucreEkle("Günlük Toplam Gider", rGider, 1, "#4B2228", Colors.White, FontAttributes.Bold);
        HucreEkle($"{satirlar.Count(x => !x.GelirMi)} gider kalemi", rGider, 2, "#4B2228", Color.FromArgb("#F28B82"));
        HucreEkle("—", rGider, 3, "#4B2228", Color.FromArgb("#F28B82"));
        HucreEkle($"-{ParaFormat.Sayi(topGider)} ₺", rGider, 4, "#4B2228", Colors.White, FontAttributes.Bold);

        int rNet = satirlar.Count + 3;
        string netBg = genelNet >= 0 ? "#1D2F47" : "#4B2228";
        HucreEkle("NET", rNet, 0, netBg, Colors.White, FontAttributes.Bold);
        HucreEkle("Günlük Net Bakiye", rNet, 1, netBg, Colors.White, FontAttributes.Bold);
        HucreEkle($"Net Nakit: {ParaFormat.Sayi(netNakit)} ₺", rNet, 2, netBg, Color.FromArgb("#FFCC80"), FontAttributes.Bold);
        HucreEkle("—", rNet, 3, netBg, Color.FromArgb("#9AA3B2"));
        HucreEkle($"{ParaFormat.Sayi(genelNet)} ₺", rNet, 4, netBg, Color.FromArgb("#FFCC80"), FontAttributes.Bold);
    }

    // =========================================================================
    // 1. KASA DEVRİ (SADECE AY İÇİ 1–31 GÜN, SONRAKİ AYA DEVRETMEZ)
    // =========================================================================
    private async Task KasaDevriCizAsync(int versiyon, DateTime seciliAy)
    {
        int ayGunSayisi = DateTime.DaysInMonth(seciliAy.Year, seciliAy.Month);
        string baslangicIso = new DateTime(seciliAy.Year, seciliAy.Month, 1).ToString("yyyy-MM-dd");
        string bitisIso = new DateTime(seciliAy.Year, seciliAy.Month, ayGunSayisi).ToString("yyyy-MM-dd");

        var ayTahsilat = await DatabaseService.Instance.TahsilatlariTarihAraligindaGetirAsync(baslangicIso, bitisIso);
        var ayKasa = await DatabaseService.Instance.KasaGelirleriAralikGetirAsync(baslangicIso, bitisIso);
        var ayTedOdeme = await DatabaseService.Instance.TedarikciOdemeleriAralikGetirAsync(baslangicIso, bitisIso);
        var ayCalOdeme = await DatabaseService.Instance.CalisanOdemeleriAralikGetirAsync(baslangicIso, bitisIso);
        var ayGider = await DatabaseService.Instance.GiderlerAralikGetirAsync(baslangicIso, bitisIso);

        if (versiyon != _cizimVersiyonu) return;
        TabloyuTemizle();

        int sonGun = ayGunSayisi;
        if (seciliAy.Year == DateTime.Today.Year && seciliAy.Month == DateTime.Today.Month)
            sonGun = Math.Min(ayGunSayisi, DateTime.Today.Day);

        decimal topServisNakit = ayTahsilat.Where(t => t.OdemeTipi != "IBAN").Sum(t => t.Tutar);
        decimal topTezgahNakit = ayKasa.Sum(k => k.TezgahNakit);
        decimal topPos = ayKasa.Sum(k => k.TezgahPos);
        decimal topIbanGelir = ayTahsilat.Where(t => t.OdemeTipi == "IBAN").Sum(t => t.Tutar) + ayKasa.Sum(k => k.TezgahIban);
        decimal topNakitCikis = ayTedOdeme.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar)
                                + ayCalOdeme.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar)
                                + ayGider.Where(g => g.OdemeTipi != "IBAN").Sum(g => g.Tutar);
        decimal topIbanCikis = ayTedOdeme.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar)
                               + ayCalOdeme.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar)
                               + ayGider.Where(g => g.OdemeTipi == "IBAN").Sum(g => g.Tutar);
        decimal aySonuKasaDevri = topServisNakit + topTezgahNakit - topNakitCikis;
        decimal aylikGenelNet = (topServisNakit + topTezgahNakit + topPos + topIbanGelir) - (topNakitCikis + topIbanCikis);

        OzetKartEkle("Aylık Nakit Gelir", $"{ParaFormat.Sayi((topServisNakit + topTezgahNakit))} ₺", "#81C784");
        OzetKartEkle("Aylık POS", $"{ParaFormat.Sayi(topPos)} ₺", "#4FC3F7");
        OzetKartEkle("Aylık IBAN", $"{ParaFormat.Sayi(topIbanGelir)} ₺", "#90CAF9");
        OzetKartEkle("Nakit Çıkış", $"{ParaFormat.Sayi(topNakitCikis)} ₺", "#F28B82");
        OzetKartEkle("Ay İçi Kasa Devri", $"{ParaFormat.Sayi(aySonuKasaDevri)} ₺", aySonuKasaDevri >= 0 ? "#A5D6A7" : "#F28B82");
        OzetKartEkle("Aylık Genel Net", $"{ParaFormat.Sayi(aylikGenelNet)} ₺", aylikGenelNet >= 0 ? "#FFCC80" : "#F28B82");

        int[] genislikler = { 78, 92, 92, 85, 85, 92, 95, 102 };
        string[] basliklar = { "Tarih", "Servis N.", "Tezgah N.", "POS", "IBAN", "N. Çıkış", "Gün Net N.", "Kasa Devri" };
        TabloIskeletiKur(genislikler, basliklar, sonGun + 1);

        decimal yuruyenKasa = 0;
        for (int gun = 1; gun <= sonGun; gun++)
        {
            var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
            string gIso = dt.ToString("yyyy-MM-dd");
            string gEtiket = dt.ToString("dd MMM", TrKultur);

            decimal sNakit = ayTahsilat.Where(t => t.Tarih == gIso && t.OdemeTipi != "IBAN").Sum(t => t.Tutar);
            decimal tNakit = ayKasa.Where(k => k.Tarih == gIso).Sum(k => k.TezgahNakit);
            decimal pos = ayKasa.Where(k => k.Tarih == gIso).Sum(k => k.TezgahPos);
            decimal iban = ayTahsilat.Where(t => t.Tarih == gIso && t.OdemeTipi == "IBAN").Sum(t => t.Tutar)
                           + ayKasa.Where(k => k.Tarih == gIso).Sum(k => k.TezgahIban);
            decimal nCikis = ayTedOdeme.Where(o => o.Tarih == gIso && o.OdemeTipi != "IBAN").Sum(o => o.Tutar)
                             + ayCalOdeme.Where(o => o.Tarih == gIso && o.OdemeTipi != "IBAN").Sum(o => o.Tutar)
                             + ayGider.Where(g => g.Tarih == gIso && g.OdemeTipi != "IBAN").Sum(g => g.Tutar);

            decimal gunNetNakit = sNakit + tNakit - nCikis;
            yuruyenKasa += gunNetNakit;

            Color soluk = Color.FromArgb("#5C6475");
            HucreEkle(gEtiket, gun, 0, "#191C22", Color.FromArgb("#F5F7FA"), FontAttributes.Bold);
            HucreEkle(sNakit > 0 ? $"{ParaFormat.Sayi(sNakit)}" : "—", gun, 1, "#15181E", sNakit > 0 ? Color.FromArgb("#90CAF9") : soluk);
            HucreEkle(tNakit > 0 ? $"{ParaFormat.Sayi(tNakit)}" : "—", gun, 2, "#15181E", tNakit > 0 ? Color.FromArgb("#81C784") : soluk);
            HucreEkle(pos > 0 ? $"{ParaFormat.Sayi(pos)}" : "—", gun, 3, "#15181E", pos > 0 ? Color.FromArgb("#4FC3F7") : soluk);
            HucreEkle(iban > 0 ? $"{ParaFormat.Sayi(iban)}" : "—", gun, 4, "#15181E", iban > 0 ? Color.FromArgb("#90CAF9") : soluk);
            HucreEkle(nCikis > 0 ? $"{ParaFormat.Sayi(nCikis)}" : "—", gun, 5, "#15181E", nCikis > 0 ? Color.FromArgb("#F28B82") : soluk);
            HucreEkle(gunNetNakit != 0 ? $"{ParaFormat.Sayi(gunNetNakit)} ₺" : "—", gun, 6, "#191C22", gunNetNakit >= 0 ? Color.FromArgb("#81C784") : Color.FromArgb("#F28B82"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(yuruyenKasa)} ₺", gun, 7, "#152B1E", yuruyenKasa >= 0 ? Color.FromArgb("#A5D6A7") : Color.FromArgb("#F28B82"), FontAttributes.Bold);
        }

        int topRow = sonGun + 1;
        HucreEkle("AYLIK TOP.", topRow, 0, "#1E2430", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topServisNakit)}", topRow, 1, "#1D2F47", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topTezgahNakit)}", topRow, 2, "#1D2F47", Color.FromArgb("#81C784"), FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topPos)}", topRow, 3, "#1D2F47", Color.FromArgb("#4FC3F7"), FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topIbanGelir)}", topRow, 4, "#1D2F47", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topNakitCikis)}", topRow, 5, "#4B2228", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi((topServisNakit + topTezgahNakit - topNakitCikis))} ₺", topRow, 6, "#1E2430", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(aySonuKasaDevri)} ₺", topRow, 7, "#1B4326", Colors.White, FontAttributes.Bold);
    }

    // =========================================================================
    // 2. GRUP BAZLI GİDERLER (ÖZET + SEÇİLEN GİDER KALEMİ İÇİN 1–31 GÜN DÖKÜMÜ)
    // =========================================================================
    private async Task GrupGiderlerCizAsync(int versiyon, DateTime seciliAy, int filtreIndex)
    {
        int ayGunSayisi = DateTime.DaysInMonth(seciliAy.Year, seciliAy.Month);
        string baslangicIso = new DateTime(seciliAy.Year, seciliAy.Month, 1).ToString("yyyy-MM-dd");
        string bitisIso = new DateTime(seciliAy.Year, seciliAy.Month, ayGunSayisi).ToString("yyyy-MM-dd");

        var tedOdemeler = await DatabaseService.Instance.TedarikciOdemeleriAralikGetirAsync(baslangicIso, bitisIso);
        var calOdemeler = await DatabaseService.Instance.CalisanOdemeleriAralikGetirAsync(baslangicIso, bitisIso);
        var kategoriler = await DatabaseService.Instance.GiderKategorileriniGetirAsync(sadeceAktif: false);
        var giderler = await DatabaseService.Instance.GiderlerAralikGetirAsync(baslangicIso, bitisIso);

        string seciliAnahtar = (filtreIndex >= 0 && filtreIndex < _pickerGiderGruplari.Count)
            ? _pickerGiderGruplari[filtreIndex].Anahtar
            : "TUMU";

        // Belirli bir gider kalemi seçildiyse: 1–31 gün bazlı detaylı döküm
        if (seciliAnahtar != "TUMU")
        {
            var tedarikciler = seciliAnahtar == "GELEN"
                ? await DatabaseService.Instance.TedarikcileriGetirAsync(sadeceAktif: false)
                : new List<Tedarikci>();
            var calisanlar = (seciliAnahtar == "CAL_ODEME" || seciliAnahtar == "CAL_AVANS")
                ? await DatabaseService.Instance.CalisanlariGetirAsync(sadeceAktif: false)
                : new List<Calisan>();

            if (versiyon != _cizimVersiyonu) return;
            TabloyuTemizle();

            var kalemler = new List<(string Tarih, string Aciklama, decimal Tutar, string OdemeTipi)>();

            if (seciliAnahtar == "GELEN")
            {
                foreach (var o in tedOdemeler)
                {
                    string tedAd = tedarikciler.FirstOrDefault(t => t.Id == o.TedarikciId)?.Ad ?? "Tedarikçi";
                    string acik = string.IsNullOrWhiteSpace(o.Not) ? tedAd : $"{tedAd} ({o.Not})";
                    kalemler.Add((o.Tarih, acik, o.Tutar, o.OdemeTipi));
                }
            }
            else if (seciliAnahtar == "CAL_ODEME" || seciliAnahtar == "CAL_AVANS")
            {
                bool avansMi = seciliAnahtar == "CAL_AVANS";
                foreach (var o in calOdemeler.Where(x => avansMi ? x.Tur == "Avans" : x.Tur != "Avans"))
                {
                    string calAd = calisanlar.FirstOrDefault(c => c.Id == o.CalisanId)?.Ad ?? "Çalışan";
                    string acik = string.IsNullOrWhiteSpace(o.Not) ? calAd : $"{calAd} ({o.Not})";
                    kalemler.Add((o.Tarih, acik, o.Tutar, o.OdemeTipi));
                }
            }
            else if (seciliAnahtar == "GECICI")
            {
                foreach (var g in giderler.Where(x => x.GeciciMi))
                    kalemler.Add((g.Tarih, string.IsNullOrWhiteSpace(g.Aciklama) ? "Geçici Gider" : g.Aciklama, g.Tutar, g.OdemeTipi));
            }
            else if (seciliAnahtar.StartsWith("KAT:") && int.TryParse(seciliAnahtar.Substring(4), out int katId))
            {
                string katAd = kategoriler.FirstOrDefault(k => k.Id == katId)?.Ad ?? "Gider";
                foreach (var g in giderler.Where(x => !x.GeciciMi && x.KategoriId == katId))
                    kalemler.Add((g.Tarih, string.IsNullOrWhiteSpace(g.Aciklama) ? katAd : g.Aciklama, g.Tutar, g.OdemeTipi));
            }

            int harcamaGunSayisi = kalemler.Select(k => k.Tarih).Distinct().Count();
            decimal detNakit = kalemler.Where(k => k.OdemeTipi != "IBAN").Sum(k => k.Tutar);
            decimal detIban = kalemler.Where(k => k.OdemeTipi == "IBAN").Sum(k => k.Tutar);
            decimal detToplam = detNakit + detIban;

            OzetKartEkle("Harcama Günü", $"{harcamaGunSayisi} gün", "#90CAF9");
            OzetKartEkle("Kayıt Sayısı", $"{kalemler.Count} kayıt", "#B0BEC5");
            OzetKartEkle("Nakit", $"{ParaFormat.Sayi(detNakit)} ₺", "#F28B82");
            OzetKartEkle("IBAN", $"{ParaFormat.Sayi(detIban)} ₺", "#90CAF9");
            OzetKartEkle("Aylık Toplam", $"{ParaFormat.Sayi(detToplam)} ₺", "#FFCC80");

            int sonGun = ayGunSayisi;
            if (seciliAy.Year == DateTime.Today.Year && seciliAy.Month == DateTime.Today.Month)
            {
                int maxKayitGun = 0;
                foreach (var k in kalemler)
                    if (DateTime.TryParseExact(k.Tarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                        maxKayitGun = Math.Max(maxKayitGun, dt.Day);
                sonGun = Math.Min(ayGunSayisi, Math.Max(DateTime.Today.Day, maxKayitGun));
            }

            int[] detGenislikler = { 92, 58, 175, 88, 88, 98 };
            string[] detBasliklar = { "Tarih", "Adet", "Açıklama / Detay", "Nakit", "IBAN", "Gün Top." };
            TabloIskeletiKur(detGenislikler, detBasliklar, sonGun + 1);

            for (int gun = 1; gun <= sonGun; gun++)
            {
                var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
                string gIso = dt.ToString("yyyy-MM-dd");
                string gEtiket = dt.ToString("dd MMM ddd", TrKultur);

                var gunKalemleri = kalemler.Where(k => k.Tarih == gIso).ToList();
                decimal gNakit = gunKalemleri.Where(k => k.OdemeTipi != "IBAN").Sum(k => k.Tutar);
                decimal gIban = gunKalemleri.Where(k => k.OdemeTipi == "IBAN").Sum(k => k.Tutar);
                decimal gToplam = gNakit + gIban;
                bool harcamaVar = gunKalemleri.Count > 0;

                string detayMetin = harcamaVar
                    ? string.Join(", ", gunKalemleri.Select(x => x.Aciklama))
                    : "—";

                string satirBg = harcamaVar ? "#2D191F" : "#15181E";
                Color soluk = Color.FromArgb("#5C6475");

                HucreEkle(gEtiket, gun, 0, satirBg, harcamaVar ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#9AA3B2"), FontAttributes.Bold);
                HucreEkle(harcamaVar ? gunKalemleri.Count.ToString() : "—", gun, 1, satirBg, harcamaVar ? Color.FromArgb("#FFCC80") : soluk);
                HucreEkle(detayMetin, gun, 2, satirBg, harcamaVar ? Color.FromArgb("#F5F7FA") : soluk);
                HucreEkle(gNakit > 0 ? $"{ParaFormat.Sayi(gNakit)} ₺" : "—", gun, 3, satirBg, gNakit > 0 ? Color.FromArgb("#F28B82") : soluk, FontAttributes.Bold);
                HucreEkle(gIban > 0 ? $"{ParaFormat.Sayi(gIban)} ₺" : "—", gun, 4, satirBg, gIban > 0 ? Color.FromArgb("#90CAF9") : soluk, FontAttributes.Bold);
                HucreEkle(gToplam > 0 ? $"{ParaFormat.Sayi(gToplam)} ₺" : "—", gun, 5, satirBg, gToplam > 0 ? Color.FromArgb("#FFCC80") : soluk, FontAttributes.Bold);
            }

            int detTopRow = sonGun + 1;
            HucreEkle("AYLIK TOP.", detTopRow, 0, "#1E2430", Colors.White, FontAttributes.Bold);
            HucreEkle(kalemler.Count.ToString(), detTopRow, 1, "#1D2F47", Colors.White, FontAttributes.Bold);
            HucreEkle($"{harcamaGunSayisi} günde harcama", detTopRow, 2, "#1E2430", Color.FromArgb("#9AA3B2"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(detNakit)} ₺", detTopRow, 3, "#4B2228", Colors.White, FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(detIban)} ₺", detTopRow, 4, "#1D2F47", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(detToplam)} ₺", detTopRow, 5, "#4B2228", Color.FromArgb("#FFCC80"), FontAttributes.Bold);
            return;
        }

        if (versiyon != _cizimVersiyonu) return;
        TabloyuTemizle();

        var satirlar = new List<(string Anahtar, string Grup, int Kayit, decimal Nakit, decimal Iban)>();

        if (tedOdemeler.Count > 0)
            satirlar.Add(("GELEN", "Gelen Ürün Ödemeleri", tedOdemeler.Count,
                tedOdemeler.Where(x => x.OdemeTipi != "IBAN").Sum(x => x.Tutar),
                tedOdemeler.Where(x => x.OdemeTipi == "IBAN").Sum(x => x.Tutar)));

        var normalCal = calOdemeler.Where(x => x.Tur != "Avans").ToList();
        if (normalCal.Count > 0)
            satirlar.Add(("CAL_ODEME", "Çalışan Ödemeleri", normalCal.Count,
                normalCal.Where(x => x.OdemeTipi != "IBAN").Sum(x => x.Tutar),
                normalCal.Where(x => x.OdemeTipi == "IBAN").Sum(x => x.Tutar)));

        var avansCal = calOdemeler.Where(x => x.Tur == "Avans").ToList();
        if (avansCal.Count > 0)
            satirlar.Add(("CAL_AVANS", "Çalışan Avansları", avansCal.Count,
                avansCal.Where(x => x.OdemeTipi != "IBAN").Sum(x => x.Tutar),
                avansCal.Where(x => x.OdemeTipi == "IBAN").Sum(x => x.Tutar)));

        foreach (var katGrup in giderler.Where(g => !g.GeciciMi).GroupBy(g => g.KategoriId))
        {
            string katAd = kategoriler.FirstOrDefault(k => k.Id == katGrup.Key)?.Ad ?? "Diğer Gider";
            satirlar.Add(($"KAT:{katGrup.Key}", katAd, katGrup.Count(),
                katGrup.Where(x => x.OdemeTipi != "IBAN").Sum(x => x.Tutar),
                katGrup.Where(x => x.OdemeTipi == "IBAN").Sum(x => x.Tutar)));
        }

        var geciciler = giderler.Where(g => g.GeciciMi).ToList();
        if (geciciler.Count > 0)
            satirlar.Add(("GECICI", "Geçici Giderler", geciciler.Count,
                geciciler.Where(x => x.OdemeTipi != "IBAN").Sum(x => x.Tutar),
                geciciler.Where(x => x.OdemeTipi == "IBAN").Sum(x => x.Tutar)));

        decimal topNakit = satirlar.Sum(x => x.Nakit);
        decimal topIban = satirlar.Sum(x => x.Iban);
        decimal topGenel = topNakit + topIban;

        OzetKartEkle("Nakit Çıkış", $"{ParaFormat.Sayi(topNakit)} ₺", "#F28B82");
        OzetKartEkle("IBAN Çıkış", $"{ParaFormat.Sayi(topIban)} ₺", "#90CAF9");
        OzetKartEkle("Aylık Toplam Çıkış", $"{ParaFormat.Sayi(topGenel)} ₺", "#FFCC80");

        if (satirlar.Count == 0)
        {
            BosMesajGoster($"{seciliAy.ToString("MMMM yyyy", TrKultur)} ayında gider/ödeme kaydı yok.");
            return;
        }

        int[] genislikler = { 170, 65, 95, 95, 105 };
        string[] basliklar = { "Gider Grubu (Tıkla)", "Adet", "Nakit", "IBAN", "Toplam" };
        TabloIskeletiKur(genislikler, basliklar, satirlar.Count + 1);

        for (int i = 0; i < satirlar.Count; i++)
        {
            var s = satirlar[i];
            int r = i + 1;

            var grupBorder = new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                StrokeThickness = 0,
                Padding = new Thickness(6, 4),
                Content = new Label
                {
                    Text = s.Grup,
                    TextColor = Color.FromArgb("#90CAF9"),
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center,
                    LineBreakMode = LineBreakMode.TailTruncation
                }
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (sender2, args2) =>
            {
                int idx = _pickerGiderGruplari.FindIndex(x => x.Anahtar == s.Anahtar);
                if (idx >= 0) PickerFiltre.SelectedIndex = idx;
            };
            grupBorder.GestureRecognizers.Add(tap);
            RaporGrid.Add(grupBorder, 0, r);

            HucreEkle(s.Kayit.ToString(), r, 1, "#15181E", Color.FromArgb("#9AA3B2"));
            HucreEkle($"{ParaFormat.Sayi(s.Nakit)} ₺", r, 2, "#15181E", Color.FromArgb("#F28B82"));
            HucreEkle($"{ParaFormat.Sayi(s.Iban)} ₺", r, 3, "#15181E", Color.FromArgb("#90CAF9"));
            HucreEkle($"{ParaFormat.Sayi((s.Nakit + s.Iban))} ₺", r, 4, "#3D1C22", Color.FromArgb("#FFCC80"), FontAttributes.Bold);
        }

        int topRow = satirlar.Count + 1;
        HucreEkle("AYLIK TOPLAM", topRow, 0, "#1E2430", Colors.White, FontAttributes.Bold);
        HucreEkle(satirlar.Sum(x => x.Kayit).ToString(), topRow, 1, "#1D2F47", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topNakit)} ₺", topRow, 2, "#4B2228", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topIban)} ₺", topRow, 3, "#1D2F47", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topGenel)} ₺", topRow, 4, "#4B2228", Color.FromArgb("#FFCC80"), FontAttributes.Bold);
    }

    // =========================================================================
    // 3. TEDARİKÇİ & GELEN ÜRÜN (ÖZET + SEÇİLEN TEDARİKÇİ İÇİN 1–31 GÜN DÖKÜMÜ)
    // =========================================================================
    private async Task TedarikciGelenCizAsync(int versiyon, DateTime seciliAy, int filtreIndex)
    {
        int ayGunSayisi = DateTime.DaysInMonth(seciliAy.Year, seciliAy.Month);
        string baslangicIso = new DateTime(seciliAy.Year, seciliAy.Month, 1).ToString("yyyy-MM-dd");
        string bitisIso = new DateTime(seciliAy.Year, seciliAy.Month, ayGunSayisi).ToString("yyyy-MM-dd");

        // Belirli bir tedarikçi seçildiyse: Servis Müşteri Aylık kontrolü mantığında 1–31 gün dökümü
        if (filtreIndex > 0 && filtreIndex - 1 < _pickerTedarikciler.Count)
        {
            var ted = _pickerTedarikciler[filtreIndex - 1];

            decimal ayBasiDevir = await DatabaseService.Instance.TedarikciOncekiDevirBorcuGetirAsync(ted, baslangicIso);
            var ayTumGelenler = await DatabaseService.Instance.GelenUrunlerAralikGetirAsync(baslangicIso, bitisIso);
            var ayTumOdemeler = await DatabaseService.Instance.TedarikciOdemeleriAralikGetirAsync(baslangicIso, bitisIso);
            var tedAyarlari = await DatabaseService.Instance.TedarikciUrunAyarlariniGetirAsync(ted.Id);
            var tumKasaUrunler = await DatabaseService.Instance.KasaUrunleriniGetirAsync(sadeceAktif: false);

            if (versiyon != _cizimVersiyonu) return;
            TabloyuTemizle();

            var aylikGelenler = ayTumGelenler.Where(g => g.TedarikciId == ted.Id).ToList();
            var aylikOdemeler = ayTumOdemeler.Where(o => o.TedarikciId == ted.Id).ToList();

            var gelenUrunIdleri = aylikGelenler.Select(g => g.KasaUrunId).ToHashSet();
            var aktifUrunIdleri = tedAyarlari.Where(a => a.AktifMi).Select(a => a.KasaUrunId).ToHashSet();

            var gosterilecekUrunler = tumKasaUrunler
                .Where(u => aktifUrunIdleri.Contains(u.Id) || gelenUrunIdleri.Contains(u.Id))
                .OrderBy(u => u.Id)
                .ToList();

            if (gosterilecekUrunler.Count == 0)
                gosterilecekUrunler = tumKasaUrunler.Where(u => u.AktifMi).OrderBy(u => u.Id).ToList();

            int sonGun = ayGunSayisi;
            if (seciliAy.Year == DateTime.Today.Year && seciliAy.Month == DateTime.Today.Month)
            {
                int maxKayitGun = 0;
                foreach (var g in aylikGelenler)
                    if (DateTime.TryParseExact(g.Tarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                        maxKayitGun = Math.Max(maxKayitGun, dt.Day);
                foreach (var o in aylikOdemeler)
                    if (DateTime.TryParseExact(o.Tarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                        maxKayitGun = Math.Max(maxKayitGun, dt.Day);

                sonGun = Math.Min(ayGunSayisi, Math.Max(DateTime.Today.Day, maxKayitGun));
            }

            decimal aylikTutarToplam = aylikGelenler.Sum(g => (g.GelenAdet - g.IadeAdet) * g.BirimFiyat);
            decimal aylikOdenenToplam = aylikOdemeler.Sum(o => o.Tutar);
            decimal aylikKusuratToplam = aylikOdemeler.Sum(o => o.KusuratSilinen);
            decimal donemSonuBorc = ayBasiDevir + aylikTutarToplam - (aylikOdenenToplam + aylikKusuratToplam);

            OzetKartEkle("Ay Başı Devir", $"{ParaFormat.Sayi(ayBasiDevir)} ₺", "#B0BEC5");
            OzetKartEkle("Aylık Alım", $"{ParaFormat.Sayi(aylikTutarToplam)} ₺", "#90CAF9");
            OzetKartEkle("Aylık Ödenen", $"{ParaFormat.Sayi(aylikOdenenToplam)} ₺", "#81C784");
            if (aylikKusuratToplam > 0)
                OzetKartEkle("Küsürat Silinen", $"{ParaFormat.Sayi(aylikKusuratToplam)} ₺", "#FFCC80");
            OzetKartEkle("Dönem Sonu Borç", $"{ParaFormat.Sayi(donemSonuBorc)} ₺", donemSonuBorc > 0 ? "#F28B82" : "#81C784");
            OzetKartEkle("Renk Kodu", "Yeşil: Ödeme | Açık: Borç Sıfır", "#A5D6A7");

            var urunIadeVar = gosterilecekUrunler.ToDictionary(
                u => u.Id,
                u => tedAyarlari.Any(a => a.KasaUrunId == u.Id && a.IadeAlinirMi) || aylikGelenler.Any(g => g.KasaUrunId == u.Id && g.IadeAdet > 0));

            var genislikler = new List<int> { 82 };
            var basliklar = new List<string> { "Tarih" };
            foreach (var u in gosterilecekUrunler)
            {
                genislikler.Add(urunIadeVar[u.Id] ? 125 : 95);
                basliklar.Add(u.AktifMi ? u.Ad : $"{u.Ad} (P)");
            }
            genislikler.AddRange(new[] { 95, 100, 105 });
            basliklar.AddRange(new[] { "Gün Toplam", "Ödenen", "Kalan Borç" });

            TabloIskeletiKur(genislikler.ToArray(), basliklar.ToArray(), sonGun + 1);

            decimal yuruyenBorc = ayBasiDevir;
            var urunAylikGelen = gosterilecekUrunler.ToDictionary(u => u.Id, _ => 0);
            var urunAylikIade = gosterilecekUrunler.ToDictionary(u => u.Id, _ => 0);

            for (int gun = 1; gun <= sonGun; gun++)
            {
                var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
                string gunIso = dt.ToString("yyyy-MM-dd");
                string gunEtiket = dt.ToString("dd MMM", TrKultur);

                var gunGelenleri = aylikGelenler.Where(g => g.Tarih == gunIso).ToList();
                var gunOdemeleri = aylikOdemeler.Where(o => o.Tarih == gunIso).ToList();

                decimal gunTutar = gunGelenleri.Sum(g => (g.GelenAdet - g.IadeAdet) * g.BirimFiyat);
                decimal gunNakit = gunOdemeleri.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar);
                decimal gunIban = gunOdemeleri.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar);
                decimal gunOdenen = gunNakit + gunIban;
                decimal gunKusurat = gunOdemeleri.Sum(o => o.KusuratSilinen);
                string gunTipEk = (gunNakit > 0, gunIban > 0) switch { (true, true) => " (N+İ)", (false, true) => " (İ)", _ => "" };
                if (gunKusurat > 0) gunTipEk += $" (-{ParaFormat.Sayi(gunKusurat)})";
                yuruyenBorc += gunTutar - (gunOdenen + gunKusurat);

                bool borcSifirlandi = gunOdenen > 0 && yuruyenBorc <= 0;
                bool odemeYapildi = gunOdenen > 0 && yuruyenBorc > 0;

                string satirBg = borcSifirlandi ? "#A5D6A7" : (odemeYapildi ? "#1B4320" : "#15181E");
                Color yaziRengi = borcSifirlandi ? Colors.Black : Color.FromArgb("#F5F7FA");
                Color solukRengi = borcSifirlandi ? Color.FromArgb("#37474F") : Color.FromArgb("#5C6475");
                Color tutarRengi = borcSifirlandi ? Color.FromArgb("#0D47A1") : Color.FromArgb("#90CAF9");
                Color odenenRengi = borcSifirlandi ? Color.FromArgb("#1B5E20") : Color.FromArgb("#81C784");
                Color borcRengi = borcSifirlandi ? Colors.Black : (yuruyenBorc > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#81C784"));

                int r = gun;
                int c = 0;

                HucreEkle(gunEtiket, r, c++, satirBg, yaziRengi, FontAttributes.Bold);

                foreach (var u in gosterilecekUrunler)
                {
                    var kayit = gunGelenleri.FirstOrDefault(g => g.KasaUrunId == u.Id);
                    int gelen = kayit?.GelenAdet ?? 0;
                    int iade = kayit?.IadeAdet ?? 0;
                    urunAylikGelen[u.Id] += gelen;
                    urunAylikIade[u.Id] += iade;

                    string gelenMetin = gelen > 0 ? gelen.ToString() : "—";

                    if (urunIadeVar[u.Id])
                        IcIceIadeHucreEkle(r, c++, iade, gelenMetin, satirBg, gelen > 0 ? yaziRengi : solukRengi);
                    else
                        HucreEkle(gelenMetin, r, c++, satirBg, gelen > 0 ? yaziRengi : solukRengi);
                }

                HucreEkle(gunTutar > 0 ? $"{ParaFormat.Sayi(gunTutar)} ₺" : "—", r, c++, satirBg, gunTutar > 0 ? tutarRengi : solukRengi, FontAttributes.Bold);
                HucreEkle(gunOdenen > 0 ? $"{ParaFormat.Sayi(gunOdenen)} ₺{gunTipEk}" : "—", r, c++, satirBg, gunOdenen > 0 ? odenenRengi : solukRengi, FontAttributes.Bold);
                HucreEkle($"{ParaFormat.Sayi(yuruyenBorc)} ₺", r, c, satirBg, borcRengi, FontAttributes.Bold);
            }

            int detTopRow = sonGun + 1;
            int tc = 0;
            HucreEkle("AYLIK TOP.", detTopRow, tc++, "#1E2430", Colors.White, FontAttributes.Bold);
            foreach (var u in gosterilecekUrunler)
            {
                if (urunIadeVar[u.Id])
                    IcIceIadeHucreEkle(detTopRow, tc++, urunAylikIade[u.Id], urunAylikGelen[u.Id].ToString(), "#1D2F47", Colors.White);
                else
                    HucreEkle(urunAylikGelen[u.Id].ToString(), detTopRow, tc++, "#1D2F47", Colors.White, FontAttributes.Bold);
            }
            HucreEkle($"{ParaFormat.Sayi(aylikTutarToplam)} ₺", detTopRow, tc++, "#1E2430", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(aylikOdenenToplam)} ₺", detTopRow, tc++, "#1B4326", Colors.White, FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(donemSonuBorc)} ₺", detTopRow, tc, "#321E4A", Colors.White, FontAttributes.Bold);
            return;
        }

        // Tüm Tedarikçiler Özeti (Tedarikçi adına tıklayınca 1–31 gün detayına geçer)
        var tedarikciler = await DatabaseService.Instance.TedarikcileriGetirAsync(sadeceAktif: false);
        var ayGelenler = await DatabaseService.Instance.GelenUrunlerAralikGetirAsync(baslangicIso, bitisIso);
        var ayOdemeler = await DatabaseService.Instance.TedarikciOdemeleriAralikGetirAsync(baslangicIso, bitisIso);
        var tumGelen = await DatabaseService.Instance.TumGelenUrunlerTariheKadarGetirAsync(bitisIso);
        var tumOdeme = await DatabaseService.Instance.TumTedarikciOdemeleriTariheKadarGetirAsync(bitisIso);

        if (versiyon != _cizimVersiyonu) return;
        TabloyuTemizle();

        var gosterilecekler = tedarikciler
            .Where(t => t.AktifMi || ayGelenler.Any(g => g.TedarikciId == t.Id) || ayOdemeler.Any(o => o.TedarikciId == t.Id))
            .ToList();

        if (gosterilecekler.Count == 0)
        {
            BosMesajGoster("Kayıtlı tedarikçi bulunmuyor.");
            return;
        }

        int topGelenAdet = ayGelenler.Sum(g => g.GelenAdet);
        int topIadeAdet = ayGelenler.Sum(g => g.IadeAdet);
        decimal topAyTutar = ayGelenler.Sum(g => (g.GelenAdet - g.IadeAdet) * g.BirimFiyat);
        decimal topAyOdeme = ayOdemeler.Sum(o => o.Tutar);
        decimal topKalanBorc = 0;

        int[] genisliklerOzet = { 145, 75, 65, 95, 95, 105 };
        string[] basliklarOzet = { "Tedarikçi (Tıkla)", "Gelen", "İade", "Aylık Tutar", "Ödenen", "Kalan Borç" };
        TabloIskeletiKur(genisliklerOzet, basliklarOzet, gosterilecekler.Count + 1);

        for (int i = 0; i < gosterilecekler.Count; i++)
        {
            var ted = gosterilecekler[i];
            int r = i + 1;
            var tg = ayGelenler.Where(g => g.TedarikciId == ted.Id).ToList();
            var to = ayOdemeler.Where(o => o.TedarikciId == ted.Id).ToList();

            int gelen = tg.Sum(x => x.GelenAdet);
            int iade = tg.Sum(x => x.IadeAdet);
            decimal ayTutar = tg.Sum(x => (x.GelenAdet - x.IadeAdet) * x.BirimFiyat);
            decimal ayOdeme = to.Sum(x => x.Tutar);

            decimal kalanBorc = ted.DevredenBorc
                                + tumGelen.Where(g => g.TedarikciId == ted.Id).Sum(x => (x.GelenAdet - x.IadeAdet) * x.BirimFiyat)
                                - tumOdeme.Where(o => o.TedarikciId == ted.Id).Sum(x => x.CariDusum);
            topKalanBorc += kalanBorc;

            var tedAdBorder = new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                StrokeThickness = 0,
                Padding = new Thickness(6, 4),
                Content = new Label
                {
                    Text = ted.AktifMi ? ted.Ad : $"{ted.Ad} (P)",
                    TextColor = Color.FromArgb("#90CAF9"),
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center,
                    LineBreakMode = LineBreakMode.TailTruncation
                }
            };
            var tedTap = new TapGestureRecognizer();
            tedTap.Tapped += (s, e) =>
            {
                int idx = _pickerTedarikciler.FindIndex(x => x.Id == ted.Id);
                if (idx >= 0) PickerFiltre.SelectedIndex = idx + 1;
            };
            tedAdBorder.GestureRecognizers.Add(tedTap);
            RaporGrid.Add(tedAdBorder, 0, r);

            HucreEkle(gelen.ToString(), r, 1, "#15181E", Color.FromArgb("#F5F7FA"));
            HucreEkle(iade.ToString(), r, 2, "#3D1C22", Color.FromArgb("#F28B82"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(ayTutar)} ₺", r, 3, "#15181E", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(ayOdeme)} ₺", r, 4, "#152B1E", Color.FromArgb("#81C784"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(kalanBorc)} ₺", r, 5, "#191C22", kalanBorc > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#81C784"), FontAttributes.Bold);
        }

        OzetKartEkle("Gelen Adet", $"{topGelenAdet}", "#90CAF9");
        OzetKartEkle("İade Verilen", $"{topIadeAdet}", "#F28B82");
        OzetKartEkle("Aylık Alım", $"{ParaFormat.Sayi(topAyTutar)} ₺", "#FFCC80");
        OzetKartEkle("Ödenen", $"{ParaFormat.Sayi(topAyOdeme)} ₺", "#81C784");
        OzetKartEkle("Top. Tedarikçi Borcu", $"{ParaFormat.Sayi(topKalanBorc)} ₺", topKalanBorc > 0 ? "#F28B82" : "#81C784");

        int topRow = gosterilecekler.Count + 1;
        HucreEkle("TOPLAM", topRow, 0, "#1E2430", Colors.White, FontAttributes.Bold);
        HucreEkle(topGelenAdet.ToString(), topRow, 1, "#1D2F47", Colors.White, FontAttributes.Bold);
        HucreEkle(topIadeAdet.ToString(), topRow, 2, "#4B2228", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topAyTutar)} ₺", topRow, 3, "#1D2F47", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topAyOdeme)} ₺", topRow, 4, "#1B4326", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topKalanBorc)} ₺", topRow, 5, "#321E4A", Colors.White, FontAttributes.Bold);
    }

    private async void OnTedEkstrePaylasClicked(object? sender, EventArgs e)
    {
        int idx = PickerFiltre.SelectedIndex;
        if (_aktifMod == KasaRaporModu.Veresiye)
        {
            await VeresiyeEkstrePaylasAsync(idx);
            return;
        }
        if (_aktifMod != KasaRaporModu.TedarikciGelen || idx <= 0 || idx - 1 >= _pickerTedarikciler.Count)
        {
            await DisplayAlertAsync("Uyarı", "Ekstre almak için önce bir tedarikçi seçin.", "Tamam");
            return;
        }

        string secim = await DisplayActionSheetAsync("Tedarikçi Ekstresi Paylaş", "İptal", null, "WhatsApp / Mesaj Özeti", "Excel (CSV) Tablosu");
        if (string.IsNullOrEmpty(secim) || secim == "İptal") return;

        var ted = _pickerTedarikciler[idx - 1];
        var seciliAy = new DateTime(_seciliAy.Year, _seciliAy.Month, 1);
        int ayGunSayisi = DateTime.DaysInMonth(seciliAy.Year, seciliAy.Month);
        string baslangicIso = new DateTime(seciliAy.Year, seciliAy.Month, 1).ToString("yyyy-MM-dd");
        string bitisIso = new DateTime(seciliAy.Year, seciliAy.Month, ayGunSayisi).ToString("yyyy-MM-dd");
        string ayAdi = seciliAy.ToString("MMMM yyyy", TrKultur);

        decimal ayBasiDevir = await DatabaseService.Instance.TedarikciOncekiDevirBorcuGetirAsync(ted, baslangicIso);
        var ayTumGelen = await DatabaseService.Instance.GelenUrunlerAralikGetirAsync(baslangicIso, bitisIso);
        var ayTumOdeme = await DatabaseService.Instance.TedarikciOdemeleriAralikGetirAsync(baslangicIso, bitisIso);
        var tedAyarlari = await DatabaseService.Instance.TedarikciUrunAyarlariniGetirAsync(ted.Id);
        var tumKasaUrunler = await DatabaseService.Instance.KasaUrunleriniGetirAsync(sadeceAktif: false);

        var aylikGelenler = ayTumGelen.Where(g => g.TedarikciId == ted.Id).ToList();
        var aylikOdemeler = ayTumOdeme.Where(o => o.TedarikciId == ted.Id).ToList();
        var gelenUrunIdleri = aylikGelenler.Select(g => g.KasaUrunId).ToHashSet();
        var aktifUrunIdleri = tedAyarlari.Where(a => a.AktifMi).Select(a => a.KasaUrunId).ToHashSet();
        var gosterilecekUrunler = tumKasaUrunler
            .Where(u => aktifUrunIdleri.Contains(u.Id) || gelenUrunIdleri.Contains(u.Id))
            .OrderBy(u => u.Id)
            .ToList();

        decimal aylikTutar = aylikGelenler.Sum(g => (g.GelenAdet - g.IadeAdet) * g.BirimFiyat);
        decimal aylikOdenen = aylikOdemeler.Sum(o => o.Tutar);
        decimal donemSonuBorc = ayBasiDevir + aylikTutar - aylikOdenen;

        if (secim == "WhatsApp / Mesaj Özeti")
        {
            var sb = new StringBuilder();
            sb.AppendLine($"*{ted.Ad} — {ayAdi} Tedarikçi Ekstresi*");
            sb.AppendLine($"Ay Başı Devir: {ParaFormat.Sayi(ayBasiDevir)} ₺");
            sb.AppendLine("--------------------");

            decimal yuruyen = ayBasiDevir;
            for (int gun = 1; gun <= ayGunSayisi; gun++)
            {
                var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
                string gIso = dt.ToString("yyyy-MM-dd");
                var gg = aylikGelenler.Where(g => g.Tarih == gIso).ToList();
                var go = aylikOdemeler.Where(o => o.Tarih == gIso).ToList();
                decimal tTutar = gg.Sum(g => (g.GelenAdet - g.IadeAdet) * g.BirimFiyat);
                decimal tOdenen = go.Sum(o => o.Tutar);
                if (tTutar == 0 && tOdenen == 0) continue;

                yuruyen += tTutar - tOdenen;
                string urunParca = string.Join(", ", gg.Select(g =>
                {
                    string uAd = tumKasaUrunler.FirstOrDefault(u => u.Id == g.KasaUrunId)?.Ad ?? "Ürün";
                    return g.IadeAdet > 0 ? $"{uAd}:{g.GelenAdet}(İade:{g.IadeAdet})" : $"{uAd}:{g.GelenAdet}";
                }));
                string odemeParca = tOdenen > 0 ? $" | Ödenen: {ParaFormat.Sayi(tOdenen)} ₺" : "";
                sb.AppendLine($"{dt:dd.MM}: {urunParca} → {ParaFormat.Sayi(tTutar)} ₺{odemeParca} (Kalan: {ParaFormat.Sayi(yuruyen)} ₺)");
            }

            sb.AppendLine("--------------------");
            sb.AppendLine($"Aylık Alım: {ParaFormat.Sayi(aylikTutar)} ₺");
            sb.AppendLine($"Aylık Ödenen: {ParaFormat.Sayi(aylikOdenen)} ₺");
            sb.AppendLine($"*Güncel Ödenecek Borç: {ParaFormat.Sayi(donemSonuBorc)} ₺*");

            await EkstrePaylasim.MetinPaylasVeyaKopyalaAsync(this, $"{ted.Ad} — {ayAdi}", sb.ToString());
        }
        else
        {
            var sb = new StringBuilder();
            var basliklar = new List<string> { "Tarih" };
            foreach (var u in gosterilecekUrunler)
            {
                basliklar.Add($"{u.Ad} Gelen");
                basliklar.Add($"{u.Ad} İade");
            }
            basliklar.AddRange(new[] { "Gün Toplam (TL)", "Nakit (TL)", "IBAN (TL)", "Kalan Borç (TL)" });
            sb.AppendLine(string.Join(";", basliklar.Select(EkstrePaylasim.CsvHucre)));

            decimal yuruyen = ayBasiDevir;
            for (int gun = 1; gun <= ayGunSayisi; gun++)
            {
                var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
                string gIso = dt.ToString("yyyy-MM-dd");
                var gg = aylikGelenler.Where(g => g.Tarih == gIso).ToList();
                var go = aylikOdemeler.Where(o => o.Tarih == gIso).ToList();
                decimal tTutar = gg.Sum(g => (g.GelenAdet - g.IadeAdet) * g.BirimFiyat);
                decimal tNakit = go.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar);
                decimal tIban = go.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar);
                yuruyen += tTutar - (tNakit + tIban);

                var hucreler = new List<string> { dt.ToString("dd.MM.yyyy") };
                foreach (var u in gosterilecekUrunler)
                {
                    var g = gg.FirstOrDefault(x => x.KasaUrunId == u.Id);
                    hucreler.Add((g?.GelenAdet ?? 0).ToString());
                    hucreler.Add((g?.IadeAdet ?? 0).ToString());
                }
                hucreler.Add(tTutar.ToString("0.##", TrKultur));
                hucreler.Add(tNakit.ToString("0.##", TrKultur));
                hucreler.Add(tIban.ToString("0.##", TrKultur));
                hucreler.Add(yuruyen.ToString("0.##", TrKultur));
                sb.AppendLine(string.Join(";", hucreler.Select(EkstrePaylasim.CsvHucre)));
            }

            string dosyaKok = $"tedarikci_ekstre_{ted.Ad}_{seciliAy:yyyy_MM}";
            await EkstrePaylasim.CsvKaydetVeyaPaylasAsync(this, dosyaKok, sb.ToString());
        }
    }

    // =========================================================================
    // 4. ÇALIŞAN ÖDEMELERİ (TÜM ÇALIŞANLAR ÖZETİ + KİŞİ BAZLI 1–31 GÜN DÖKÜMÜ)
    // =========================================================================
    private async Task CalisanOdemeleriCizAsync(int versiyon, DateTime seciliAy, int calisanPickerIndex)
    {
        int ayGunSayisi = DateTime.DaysInMonth(seciliAy.Year, seciliAy.Month);
        string baslangicIso = new DateTime(seciliAy.Year, seciliAy.Month, 1).ToString("yyyy-MM-dd");
        string bitisIso = new DateTime(seciliAy.Year, seciliAy.Month, ayGunSayisi).ToString("yyyy-MM-dd");

        // Belirli bir çalışan seçildiyse: 1–31 gün bazlı detaylı ödeme kontrolü
        if (calisanPickerIndex > 0 && calisanPickerIndex - 1 < _pickerCalisanlar.Count)
        {
            var calisan = _pickerCalisanlar[calisanPickerIndex - 1];
            var kisiOdemeleri = await DatabaseService.Instance.CalisanKisiOdemeleriGetirAsync(calisan.Id, baslangicIso, bitisIso);

            if (versiyon != _cizimVersiyonu) return;
            TabloyuTemizle();

            int odenenGunSayisi = kisiOdemeleri.Select(o => o.Tarih).Distinct().Count();
            decimal topOdeme = kisiOdemeleri.Where(o => o.Tur != "Avans").Sum(o => o.Tutar);
            decimal topAvans = kisiOdemeleri.Where(o => o.Tur == "Avans").Sum(o => o.Tutar);
            decimal topNakit = kisiOdemeleri.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar);
            decimal topIban = kisiOdemeleri.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar);
            decimal topGenel = topOdeme + topAvans;

            OzetKartEkle("Ödenen Gün", $"{odenenGunSayisi} gün", "#90CAF9");
            OzetKartEkle("Aylık Ödeme", $"{ParaFormat.Sayi(topOdeme)} ₺", "#81C784");
            OzetKartEkle("Aylık Avans", $"{ParaFormat.Sayi(topAvans)} ₺", "#FFCC80");
            OzetKartEkle("Nakit / IBAN", $"{ParaFormat.Sayi(topNakit)} / {ParaFormat.Sayi(topIban)} ₺", "#B0BEC5");
            OzetKartEkle("Aylık Toplam", $"{ParaFormat.Sayi(topGenel)} ₺", "#A5D6A7");

            int sonGun = ayGunSayisi;
            if (seciliAy.Year == DateTime.Today.Year && seciliAy.Month == DateTime.Today.Month)
            {
                int maxKayitGun = 0;
                foreach (var o in kisiOdemeleri)
                    if (DateTime.TryParseExact(o.Tarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                        maxKayitGun = Math.Max(maxKayitGun, dt.Day);
                sonGun = Math.Min(ayGunSayisi, Math.Max(DateTime.Today.Day, maxKayitGun));
            }

            int[] genislikler = { 92, 95, 88, 84, 78, 130, 95 };
            string[] basliklar = { "Tarih", "Durum", "Ödeme", "Avans", "Tip", "Not", "Gün Top." };
            TabloIskeletiKur(genislikler, basliklar, sonGun + 1);

            for (int gun = 1; gun <= sonGun; gun++)
            {
                var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
                string gIso = dt.ToString("yyyy-MM-dd");
                string gEtiket = dt.ToString("dd MMM ddd", TrKultur);

                var gunKayitlari = kisiOdemeleri.Where(o => o.Tarih == gIso).ToList();
                decimal gOdeme = gunKayitlari.Where(o => o.Tur != "Avans").Sum(o => o.Tutar);
                decimal gAvans = gunKayitlari.Where(o => o.Tur == "Avans").Sum(o => o.Tutar);
                decimal gToplam = gOdeme + gAvans;

                bool odemeVar = gOdeme > 0;
                bool avansVar = gAvans > 0;

                string durum = (odemeVar, avansVar) switch
                {
                    (true, true) => "ÖDENDİ + AVANS",
                    (true, false) => "ÖDENDİ",
                    (false, true) => "AVANS",
                    _ => "—"
                };

                string tipler = gunKayitlari.Count > 0
                    ? string.Join("/", gunKayitlari.Select(x => x.OdemeTipi).Distinct())
                    : "—";

                string notlar = string.Join(", ", gunKayitlari.Where(x => !string.IsNullOrWhiteSpace(x.Not)).Select(x => x.Not));
                if (string.IsNullOrWhiteSpace(notlar)) notlar = "—";

                string satirBg = odemeVar ? "#1B4320" : (avansVar ? "#332613" : "#15181E");
                Color yazi = (odemeVar || avansVar) ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#5C6475");
                Color durumRenk = odemeVar ? Color.FromArgb("#A5D6A7") : (avansVar ? Color.FromArgb("#FFCC80") : Color.FromArgb("#5C6475"));

                HucreEkle(gEtiket, gun, 0, satirBg, (odemeVar || avansVar) ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#9AA3B2"), FontAttributes.Bold);
                HucreEkle(durum, gun, 1, satirBg, durumRenk, FontAttributes.Bold);
                HucreEkle(gOdeme > 0 ? $"{ParaFormat.Sayi(gOdeme)} ₺" : "—", gun, 2, satirBg, gOdeme > 0 ? Color.FromArgb("#81C784") : yazi, FontAttributes.Bold);
                HucreEkle(gAvans > 0 ? $"{ParaFormat.Sayi(gAvans)} ₺" : "—", gun, 3, satirBg, gAvans > 0 ? Color.FromArgb("#FFCC80") : yazi, FontAttributes.Bold);
                HucreEkle(tipler, gun, 4, satirBg, yazi);
                HucreEkle(notlar, gun, 5, satirBg, yazi);
                HucreEkle(gToplam > 0 ? $"{ParaFormat.Sayi(gToplam)} ₺" : "—", gun, 6, satirBg, gToplam > 0 ? Color.FromArgb("#F5F7FA") : yazi, FontAttributes.Bold);
            }

            int topRow = sonGun + 1;
            HucreEkle("AYLIK TOP.", topRow, 0, "#1E2430", Colors.White, FontAttributes.Bold);
            HucreEkle($"{odenenGunSayisi} gün", topRow, 1, "#1D2F47", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(topOdeme)} ₺", topRow, 2, "#1B4326", Colors.White, FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(topAvans)} ₺", topRow, 3, "#4B3618", Color.FromArgb("#FFCC80"), FontAttributes.Bold);
            HucreEkle("—", topRow, 4, "#1E2430", Color.FromArgb("#9AA3B2"));
            HucreEkle("—", topRow, 5, "#1E2430", Color.FromArgb("#9AA3B2"));
            HucreEkle($"{ParaFormat.Sayi(topGenel)} ₺", topRow, 6, "#1B4326", Colors.White, FontAttributes.Bold);
            return;
        }

        // Tüm Çalışanlar Özeti (Çalışan adına tıklayınca kişi bazlı gün dökümüne geçer)
        var calisanlar = await DatabaseService.Instance.CalisanlariGetirAsync(sadeceAktif: false);
        var ayOdemeler = await DatabaseService.Instance.CalisanOdemeleriAralikGetirAsync(baslangicIso, bitisIso);

        if (versiyon != _cizimVersiyonu) return;
        TabloyuTemizle();

        var gosterilecekler = calisanlar
            .Where(c => c.AktifMi || ayOdemeler.Any(o => o.CalisanId == c.Id))
            .ToList();

        if (gosterilecekler.Count == 0)
        {
            BosMesajGoster("Kayıtlı çalışan bulunmuyor.");
            return;
        }

        decimal ozetOdeme = ayOdemeler.Where(o => o.Tur != "Avans").Sum(o => o.Tutar);
        decimal ozetAvans = ayOdemeler.Where(o => o.Tur == "Avans").Sum(o => o.Tutar);
        decimal ozetNakit = ayOdemeler.Where(o => o.OdemeTipi != "IBAN").Sum(o => o.Tutar);
        decimal ozetIban = ayOdemeler.Where(o => o.OdemeTipi == "IBAN").Sum(o => o.Tutar);

        OzetKartEkle("Aylık Ödeme", $"{ParaFormat.Sayi(ozetOdeme)} ₺", "#81C784");
        OzetKartEkle("Aylık Avans", $"{ParaFormat.Sayi(ozetAvans)} ₺", "#FFCC80");
        OzetKartEkle("Nakit", $"{ParaFormat.Sayi(ozetNakit)} ₺", "#F28B82");
        OzetKartEkle("IBAN", $"{ParaFormat.Sayi(ozetIban)} ₺", "#90CAF9");

        int[] ozetGenislikler = { 140, 78, 92, 88, 100 };
        string[] ozetBasliklar = { "Çalışan (Tıkla)", "Öd. Gün", "Ödeme", "Avans", "Toplam" };
        TabloIskeletiKur(ozetGenislikler, ozetBasliklar, gosterilecekler.Count + 1);

        for (int i = 0; i < gosterilecekler.Count; i++)
        {
            var cal = gosterilecekler[i];
            int r = i + 1;
            var co = ayOdemeler.Where(o => o.CalisanId == cal.Id).ToList();
            int gunSayisi = co.Select(o => o.Tarih).Distinct().Count();
            decimal odeme = co.Where(o => o.Tur != "Avans").Sum(o => o.Tutar);
            decimal avans = co.Where(o => o.Tur == "Avans").Sum(o => o.Tutar);

            var adBorder = new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                StrokeThickness = 0,
                Padding = new Thickness(6, 4),
                Content = new Label
                {
                    Text = cal.AktifMi ? cal.Ad : $"{cal.Ad} (P)",
                    TextColor = Color.FromArgb("#90CAF9"),
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center,
                    LineBreakMode = LineBreakMode.TailTruncation
                }
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (s, e) =>
            {
                int idx = _pickerCalisanlar.FindIndex(x => x.Id == cal.Id);
                if (idx >= 0) PickerFiltre.SelectedIndex = idx + 1;
            };
            adBorder.GestureRecognizers.Add(tap);
            RaporGrid.Add(adBorder, 0, r);

            HucreEkle($"{gunSayisi} gün", r, 1, "#15181E", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(odeme)} ₺", r, 2, "#15181E", Color.FromArgb("#81C784"));
            HucreEkle($"{ParaFormat.Sayi(avans)} ₺", r, 3, "#15181E", Color.FromArgb("#FFCC80"));
            HucreEkle($"{ParaFormat.Sayi((odeme + avans))} ₺", r, 4, "#152B1E", Color.FromArgb("#F5F7FA"), FontAttributes.Bold);
        }

        int ozetTopRow = gosterilecekler.Count + 1;
        HucreEkle("TOPLAM", ozetTopRow, 0, "#1E2430", Colors.White, FontAttributes.Bold);
        HucreEkle("—", ozetTopRow, 1, "#1D2F47", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(ozetOdeme)} ₺", ozetTopRow, 2, "#1B4326", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(ozetAvans)} ₺", ozetTopRow, 3, "#4B3618", Color.FromArgb("#FFCC80"), FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi((ozetOdeme + ozetAvans))} ₺", ozetTopRow, 4, "#1D2F47", Colors.White, FontAttributes.Bold);
    }

    // =========================================================================
    // 5. VERESİYE KONTROLÜ (KİŞİ ÖZETİ & KİŞİ BAZLI 1–31 GÜN RENKLİ DÖKÜM)
    // =========================================================================
    private async Task VeresiyeKontrolCizAsync(int versiyon, DateTime seciliAy, int filtreIndex)
    {
        int ayGunSayisi = DateTime.DaysInMonth(seciliAy.Year, seciliAy.Month);
        string baslangicIso = new DateTime(seciliAy.Year, seciliAy.Month, 1).ToString("yyyy-MM-dd");
        string bitisIso = new DateTime(seciliAy.Year, seciliAy.Month, ayGunSayisi).ToString("yyyy-MM-dd");

        var tumKisiler = await DatabaseService.Instance.VeresiyeKisileriniGetirAsync(sadeceAktif: false);
        var ayHareketler = await DatabaseService.Instance.VeresiyeHareketleriAralikGetirAsync(baslangicIso, bitisIso);

        if (versiyon != _cizimVersiyonu) return;
        TabloyuTemizle();

        if (tumKisiler.Count == 0)
        {
            BosMesajGoster("Henüz kayıtlı veresiye kişisi bulunmuyor.");
            return;
        }

        int sonGun = ayGunSayisi;
        if (seciliAy.Year == DateTime.Today.Year && seciliAy.Month == DateTime.Today.Month)
            sonGun = Math.Min(ayGunSayisi, DateTime.Today.Day);

        // Tek kişi seçildiyse: 1-31 gün renkli döküm (ödeme ve borç sıfır renk paleti birebir aynı!)
        if (filtreIndex > 0 && filtreIndex - 1 < _pickerVeresiyeler.Count)
        {
            var kisi = _pickerVeresiyeler[filtreIndex - 1];
            decimal ayBasiDevir = await DatabaseService.Instance.VeresiyeOncekiDevirBorcuGetirAsync(kisi, baslangicIso);
            if (versiyon != _cizimVersiyonu) return;

            var kisiHareketleri = ayHareketler.Where(h => h.VeresiyeKisiId == kisi.Id).ToList();
            decimal aylikBorc = kisiHareketleri.Where(h => h.Tur != "Ödeme").Sum(h => h.Tutar);
            decimal aylikOdeme = kisiHareketleri.Where(h => h.Tur == "Ödeme").Sum(h => h.Tutar);
            decimal donemSonuBorc = ayBasiDevir + aylikBorc - aylikOdeme;

            OzetKartEkle("Ay Başı Devir", $"{ParaFormat.Sayi(ayBasiDevir)} ₺", "#B0BEC5");
            OzetKartEkle("Aylık Veresiye", $"{ParaFormat.Sayi(aylikBorc)} ₺", "#FFCC80");
            OzetKartEkle("Aylık Ödenen", $"{ParaFormat.Sayi(aylikOdeme)} ₺", "#81C784");
            OzetKartEkle("Kalan Borç", $"{ParaFormat.Sayi(donemSonuBorc)} ₺", donemSonuBorc > 0 ? "#F28B82" : "#81C784");
            OzetKartEkle("Renk Kodu", "Yeşil: Ödeme | Açık: Borç Sıfır", "#A5D6A7");

            int[] genislikler = { 82, 102, 102, 108, 175 };
            string[] basliklar = { "Tarih", "Eklenen (₺)", "Ödenen (₺)", "Kalan Borç", "Açıklama" };
            TabloIskeletiKur(genislikler, basliklar, sonGun + 1);

            decimal yuruyenBorc = ayBasiDevir;
            for (int gun = 1; gun <= sonGun; gun++)
            {
                var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
                string gunIso = dt.ToString("yyyy-MM-dd");
                string gunEtiket = dt.ToString("dd MMM", TrKultur);

                var gunHar = kisiHareketleri.Where(h => h.Tarih == gunIso).ToList();
                decimal gunBorc = gunHar.Where(h => h.Tur != "Ödeme").Sum(h => h.Tutar);
                decimal gunOdeme = gunHar.Where(h => h.Tur == "Ödeme").Sum(h => h.Tutar);
                yuruyenBorc += gunBorc - gunOdeme;

                var notlar = gunHar.Where(h => !string.IsNullOrWhiteSpace(h.Not)).Select(h => h.Not.Trim()).ToList();
                string aciklama = notlar.Count > 0 ? string.Join(", ", notlar) : "—";

                bool borcSifirlandi = gunOdeme > 0 && yuruyenBorc <= 0;
                bool odemeYapildi = gunOdeme > 0 && yuruyenBorc > 0;

                string satirBg = borcSifirlandi ? "#A5D6A7" : (odemeYapildi ? "#1B4320" : "#15181E");
                Color yaziRengi = borcSifirlandi ? Colors.Black : Color.FromArgb("#F5F7FA");
                Color solukRengi = borcSifirlandi ? Color.FromArgb("#37474F") : Color.FromArgb("#5C6475");
                Color borcEkRengi = borcSifirlandi ? Color.FromArgb("#E65100") : Color.FromArgb("#FFCC80");
                Color odemeRengi = borcSifirlandi ? Color.FromArgb("#1B5E20") : Color.FromArgb("#81C784");
                Color kalanRengi = borcSifirlandi ? Colors.Black : (yuruyenBorc > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#81C784"));

                HucreEkle(gunEtiket, gun, 0, satirBg, yaziRengi, FontAttributes.Bold);
                HucreEkle(gunBorc > 0 ? $"+{ParaFormat.Sayi(gunBorc)} ₺" : "—", gun, 1, satirBg, gunBorc > 0 ? borcEkRengi : solukRengi, gunBorc > 0 ? FontAttributes.Bold : FontAttributes.None);
                HucreEkle(gunOdeme > 0 ? $"-{ParaFormat.Sayi(gunOdeme)} ₺" : "—", gun, 2, satirBg, gunOdeme > 0 ? odemeRengi : solukRengi, gunOdeme > 0 ? FontAttributes.Bold : FontAttributes.None);
                HucreEkle($"{ParaFormat.Sayi(yuruyenBorc)} ₺", gun, 3, satirBg, kalanRengi, FontAttributes.Bold);
                HucreEkle(aciklama, gun, 4, satirBg, notlar.Count > 0 ? yaziRengi : solukRengi);
            }

            int topRow = sonGun + 1;
            HucreEkle("TOPLAM", topRow, 0, "#1E2430", Colors.White, FontAttributes.Bold);
            HucreEkle($"+{ParaFormat.Sayi(aylikBorc)} ₺", topRow, 1, "#4B3618", Color.FromArgb("#FFCC80"), FontAttributes.Bold);
            HucreEkle($"-{ParaFormat.Sayi(aylikOdeme)} ₺", topRow, 2, "#1B4326", Colors.White, FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(donemSonuBorc)} ₺", topRow, 3, donemSonuBorc > 0 ? "#4B2228" : "#1B4326", Colors.White, FontAttributes.Bold);
            HucreEkle($"Devir: {ParaFormat.Sayi(ayBasiDevir)} ₺", topRow, 4, "#1D2F47", Color.FromArgb("#B0BEC5"), FontAttributes.Bold);
            return;
        }

        // Tüm Veresiye Kişileri Özeti
        var gosterilecekler = tumKisiler.Where(k => k.AktifMi || ayHareketler.Any(h => h.VeresiyeKisiId == k.Id)).ToList();
        if (gosterilecekler.Count == 0)
        {
            BosMesajGoster("Listelenecek veresiye kişisi bulunmuyor.");
            return;
        }

        var satirlar = new List<(VeresiyeKisi Kisi, decimal Devir, decimal Eklenen, decimal Odenen, decimal Kalan)>();
        foreach (var k in gosterilecekler)
        {
            decimal devir = await DatabaseService.Instance.VeresiyeOncekiDevirBorcuGetirAsync(k, baslangicIso);
            var kh = ayHareketler.Where(h => h.VeresiyeKisiId == k.Id).ToList();
            decimal eklenen = kh.Where(h => h.Tur != "Ödeme").Sum(h => h.Tutar);
            decimal odenen = kh.Where(h => h.Tur == "Ödeme").Sum(h => h.Tutar);
            satirlar.Add((k, devir, eklenen, odenen, devir + eklenen - odenen));
        }
        if (versiyon != _cizimVersiyonu) return;

        decimal topDevir = satirlar.Sum(s => s.Devir);
        decimal topEklenen = satirlar.Sum(s => s.Eklenen);
        decimal topOdenen = satirlar.Sum(s => s.Odenen);
        decimal topKalan = satirlar.Sum(s => s.Kalan);

        OzetKartEkle("Kişi Sayısı", $"{satirlar.Count}", "#CE93D8");
        OzetKartEkle("Toplam Devir", $"{ParaFormat.Sayi(topDevir)} ₺", "#B0BEC5");
        OzetKartEkle("Aylık Veresiye", $"{ParaFormat.Sayi(topEklenen)} ₺", "#FFCC80");
        OzetKartEkle("Aylık Ödenen", $"{ParaFormat.Sayi(topOdenen)} ₺", "#81C784");
        OzetKartEkle("Toplam Kalan", $"{ParaFormat.Sayi(topKalan)} ₺", topKalan > 0 ? "#F28B82" : "#81C784");

        int[] ozetGen = { 145, 92, 98, 98, 108 };
        string[] ozetBas = { "Veresiye Adı", "Devir", "Eklenen (₺)", "Ödenen (₺)", "Kalan Borç" };
        TabloIskeletiKur(ozetGen, ozetBas, satirlar.Count + 1);

        for (int i = 0; i < satirlar.Count; i++)
        {
            var s = satirlar[i];
            int r = i + 1;
            bool sifir = s.Odenen > 0 && s.Kalan <= 0;
            bool odemeli = s.Odenen > 0 && s.Kalan > 0;
            string bg = sifir ? "#A5D6A7" : (odemeli ? "#1B4320" : "#15181E");
            Color yazi = sifir ? Colors.Black : Color.FromArgb("#F5F7FA");

            HucreEkle(s.Kisi.AktifMi ? s.Kisi.Ad : $"{s.Kisi.Ad} (P)", r, 0, bg, yazi, FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(s.Devir)} ₺", r, 1, bg, sifir ? Colors.Black : Color.FromArgb("#B0BEC5"));
            HucreEkle(s.Eklenen > 0 ? $"+{ParaFormat.Sayi(s.Eklenen)} ₺" : "—", r, 2, bg, sifir ? Color.FromArgb("#E65100") : Color.FromArgb("#FFCC80"), FontAttributes.Bold);
            HucreEkle(s.Odenen > 0 ? $"-{ParaFormat.Sayi(s.Odenen)} ₺" : "—", r, 3, bg, sifir ? Color.FromArgb("#1B5E20") : Color.FromArgb("#81C784"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(s.Kalan)} ₺", r, 4, bg, sifir ? Colors.Black : (s.Kalan > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#81C784")), FontAttributes.Bold);
        }

        int ozetTop = satirlar.Count + 1;
        HucreEkle("TOPLAM", ozetTop, 0, "#1E2430", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topDevir)} ₺", ozetTop, 1, "#1D2F47", Colors.White, FontAttributes.Bold);
        HucreEkle($"+{ParaFormat.Sayi(topEklenen)} ₺", ozetTop, 2, "#4B3618", Color.FromArgb("#FFCC80"), FontAttributes.Bold);
        HucreEkle($"-{ParaFormat.Sayi(topOdenen)} ₺", ozetTop, 3, "#1B4326", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topKalan)} ₺", ozetTop, 4, topKalan > 0 ? "#4B2228" : "#1B4326", Colors.White, FontAttributes.Bold);
    }

    private async Task VeresiyeEkstrePaylasAsync(int idx)
    {
        if (idx <= 0 || idx - 1 >= _pickerVeresiyeler.Count)
        {
            await DisplayAlertAsync("Uyarı", "Ekstre almak için önce bir veresiye kişisi seçin.", "Tamam");
            return;
        }

        string secim = await DisplayActionSheetAsync("Veresiye Ekstresi Paylaş", "İptal", null, "WhatsApp / Mesaj Özeti", "Excel (CSV) Tablosu");
        if (string.IsNullOrEmpty(secim) || secim == "İptal") return;

        var kisi = _pickerVeresiyeler[idx - 1];
        var seciliAy = new DateTime(_seciliAy.Year, _seciliAy.Month, 1);
        int ayGunSayisi = DateTime.DaysInMonth(seciliAy.Year, seciliAy.Month);
        string baslangicIso = new DateTime(seciliAy.Year, seciliAy.Month, 1).ToString("yyyy-MM-dd");
        string bitisIso = new DateTime(seciliAy.Year, seciliAy.Month, ayGunSayisi).ToString("yyyy-MM-dd");
        string ayAdi = seciliAy.ToString("MMMM yyyy", TrKultur);

        decimal ayBasiDevir = await DatabaseService.Instance.VeresiyeOncekiDevirBorcuGetirAsync(kisi, baslangicIso);
        var ayHareketler = (await DatabaseService.Instance.VeresiyeHareketleriAralikGetirAsync(baslangicIso, bitisIso))
            .Where(h => h.VeresiyeKisiId == kisi.Id).ToList();

        decimal aylikBorc = ayHareketler.Where(h => h.Tur != "Ödeme").Sum(h => h.Tutar);
        decimal aylikOdeme = ayHareketler.Where(h => h.Tur == "Ödeme").Sum(h => h.Tutar);
        decimal kalanBorc = ayBasiDevir + aylikBorc - aylikOdeme;

        if (secim == "WhatsApp / Mesaj Özeti")
        {
            var sb = new StringBuilder();
            sb.AppendLine($"*{kisi.Ad} — {ayAdi} Veresiye Ekstresi*");
            sb.AppendLine($"Ay Başı Devir: {ParaFormat.Sayi(ayBasiDevir)} ₺");
            sb.AppendLine("--------------------");

            decimal yuruyen = ayBasiDevir;
            for (int gun = 1; gun <= ayGunSayisi; gun++)
            {
                var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
                string gIso = dt.ToString("yyyy-MM-dd");
                var gunHar = ayHareketler.Where(h => h.Tarih == gIso).ToList();
                if (gunHar.Count == 0) continue;

                decimal gBorc = gunHar.Where(h => h.Tur != "Ödeme").Sum(h => h.Tutar);
                decimal gOdeme = gunHar.Where(h => h.Tur == "Ödeme").Sum(h => h.Tutar);
                yuruyen += gBorc - gOdeme;

                var parcalar = new List<string>();
                if (gBorc > 0) parcalar.Add($"+{ParaFormat.Sayi(gBorc)}₺");
                if (gOdeme > 0) parcalar.Add($"Ödeme: -{ParaFormat.Sayi(gOdeme)}₺");
                sb.AppendLine($"{dt:dd.MM}: {string.Join(" | ", parcalar)} → Kalan: {ParaFormat.Sayi(yuruyen)}₺");
            }

            sb.AppendLine("--------------------");
            sb.AppendLine($"Aylık Eklenen: {ParaFormat.Sayi(aylikBorc)} ₺");
            sb.AppendLine($"Aylık Ödenen: {ParaFormat.Sayi(aylikOdeme)} ₺");
            sb.AppendLine($"*Güncel Kalan Borç: {ParaFormat.Sayi(kalanBorc)} ₺*");

            await EkstrePaylasim.MetinPaylasVeyaKopyalaAsync(this, $"{kisi.Ad} Veresiye Ekstresi", sb.ToString());
        }
        else
        {
            var sb = new StringBuilder();
            sb.AppendLine("Tarih;Eklenen (TL);Odenen (TL);Kalan Borc (TL);Aciklama");
            sb.AppendLine($"Devir;;;{ayBasiDevir.ToString("0.##", CultureInfo.InvariantCulture)};Ay Basi Devir");

            decimal yuruyen = ayBasiDevir;
            for (int gun = 1; gun <= ayGunSayisi; gun++)
            {
                var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
                string gIso = dt.ToString("yyyy-MM-dd");
                var gunHar = ayHareketler.Where(h => h.Tarih == gIso).ToList();
                decimal gBorc = gunHar.Where(h => h.Tur != "Ödeme").Sum(h => h.Tutar);
                decimal gOdeme = gunHar.Where(h => h.Tur == "Ödeme").Sum(h => h.Tutar);
                yuruyen += gBorc - gOdeme;
                string notlar = string.Join(" / ", gunHar.Where(h => !string.IsNullOrWhiteSpace(h.Not)).Select(h => h.Not.Trim().Replace(';', ',')));

                sb.AppendLine($"{dt:dd.MM.yyyy};{gBorc.ToString("0.##", CultureInfo.InvariantCulture)};{gOdeme.ToString("0.##", CultureInfo.InvariantCulture)};{yuruyen.ToString("0.##", CultureInfo.InvariantCulture)};{notlar}");
            }
            sb.AppendLine($"TOPLAM;{aylikBorc.ToString("0.##", CultureInfo.InvariantCulture)};{aylikOdeme.ToString("0.##", CultureInfo.InvariantCulture)};{kalanBorc.ToString("0.##", CultureInfo.InvariantCulture)};");

            string guvenliAd = string.Concat(kisi.Ad.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_'));
            await EkstrePaylasim.CsvKaydetVeyaPaylasAsync(this, $"veresiye_{guvenliAd}_{seciliAy:yyyy_MM}", sb.ToString());
        }
    }

    // --- YARDIMCI METOTLAR ---
    private void OzetKartEkle(string baslik, string deger, string renkHex)
    {
        var kart = new Border
        {
            BackgroundColor = Color.FromArgb("#191C22"),
            Stroke = Color.FromArgb("#2A2F3A"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
            Padding = new Thickness(14, 8),
            Content = new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    new Label { Text = baslik, TextColor = Color.FromArgb("#9AA3B2"), FontSize = 11, HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = deger, TextColor = Color.FromArgb(renkHex), FontSize = 14, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center }
                }
            }
        };
        OzetKartContainer.Children.Add(kart);
    }

    private void TabloIskeletiKur(int[] genislikler, string[] basliklar, int satirSayisi)
    {
        foreach (int w in genislikler)
            RaporGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = w });

        RaporGrid.RowDefinitions.Add(new RowDefinition { Height = 42 });
        for (int i = 0; i < satirSayisi; i++)
            RaporGrid.RowDefinitions.Add(new RowDefinition { Height = 44 });

        for (int c = 0; c < basliklar.Length; c++)
            HucreEkle(basliklar[c], 0, c, "#1E2430", Color.FromArgb("#E2E8F0"), FontAttributes.Bold);
    }

    private void IcIceIadeHucreEkle(int row, int col, int iade, string gelen, string sagBgHex, Color sagYaziRengi)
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

        icGrid.Add(new Border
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
        }, 0, 0);

        icGrid.Add(new Border
        {
            BackgroundColor = Color.FromArgb(sagBgHex),
            StrokeThickness = 0,
            Padding = new Thickness(2, 0),
            Content = new Label
            {
                Text = gelen,
                TextColor = sagYaziRengi,
                FontSize = gelen.Length > 8 ? 11 : (gelen.Contains('+') ? 12 : 13),
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.TailTruncation
            }
        }, 1, 0);

        RaporGrid.Add(icGrid, col, row);
    }

    private void HucreEkle(string metin, int row, int col, string bgHex, Color textColor, FontAttributes fontAttr = FontAttributes.None)
    {
        var border = new Border
        {
            BackgroundColor = Color.FromArgb(bgHex),
            StrokeThickness = 0,
            Padding = new Thickness(6, 4),
            Content = new Label
            {
                Text = metin,
                TextColor = textColor,
                FontSize = metin.Length > 10 && metin.Contains('+') ? 11 : 13,
                FontAttributes = fontAttr,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.TailTruncation
            }
        };
        RaporGrid.Add(border, col, row);
    }
}
