using System.Globalization;
using System.Text;
using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;

namespace ekmekci.Views;

public partial class KontrolRaporPage : ContentPage
{
    private enum RaporModu { GunBazli, MusteriAylik, UrunAylik }
    private RaporModu _aktifMod = RaporModu.GunBazli;

    private DateTime _seciliAy = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private bool _yukleniyor;
    private int _cizimVersiyonu;

    private List<Musteri> _tumMusteriler = new();
    private List<Urun> _tumUrunler = new();
    private List<MusteriUrunAyar> _tumAyarlar = new();

    private List<Musteri> _pickerMusteriler = new();
    private List<Urun> _pickerUrunler = new();

    private static readonly CultureInfo TrKultur = new("tr-TR");

    public KontrolRaporPage()
    {
        InitializeComponent();
        TarihSecici.Date = DateTime.Today;
        AyBasliginiGuncelle();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (ayar?.Rol == "Servisci" && !ayar.YetkiKontrolRapor)
        {
            await DisplayAlertAsync("Yetki Kapalı", "Servis Kontrol & Raporlar erişiminiz Patron tarafından kapatılmış.", "Tamam");
            await Shell.Current.GoToAsync("..");
            return;
        }
        try
        {
            await TemelVerileriYukleAsync();
            await ModuAyarlaAsync(_aktifMod);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Hata", $"Rapor yüklenirken hata oluştu:\n{ex.Message}", "Tamam");
        }
    }

    private async Task TemelVerileriYukleAsync()
    {
        _tumMusteriler = await DatabaseService.Instance.MusterileriGetirAsync(sadeceAktif: false);
        _tumUrunler = await DatabaseService.Instance.UrunleriGetirAsync(sadeceAktif: false);
        _tumAyarlar = await DatabaseService.Instance.TumMusteriUrunAyarlariniGetirAsync();
    }

    private async void OnTabGunClicked(object? sender, EventArgs e) => await ModuAyarlaAsync(RaporModu.GunBazli);
    private async void OnTabMusteriClicked(object? sender, EventArgs e) => await ModuAyarlaAsync(RaporModu.MusteriAylik);
    private async void OnTabUrunClicked(object? sender, EventArgs e) => await ModuAyarlaAsync(RaporModu.UrunAylik);

    private void OnOncekiGunClicked(object? sender, EventArgs e)
        => TarihSecici.Date = (TarihSecici.Date ?? DateTime.Today).AddDays(-1);

    private void OnSonrakiGunClicked(object? sender, EventArgs e)
        => TarihSecici.Date = (TarihSecici.Date ?? DateTime.Today).AddDays(1);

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

    private async Task ModuAyarlaAsync(RaporModu mod)
    {
        _yukleniyor = true;
        _aktifMod = mod;

        BtnTabGun.BackgroundColor = mod == RaporModu.GunBazli ? Color.FromArgb("#1976D2") : Color.FromArgb("#222731");
        BtnTabGun.TextColor = mod == RaporModu.GunBazli ? Colors.White : Color.FromArgb("#9AA3B2");

        BtnTabMusteri.BackgroundColor = mod == RaporModu.MusteriAylik ? Color.FromArgb("#1976D2") : Color.FromArgb("#222731");
        BtnTabMusteri.TextColor = mod == RaporModu.MusteriAylik ? Colors.White : Color.FromArgb("#9AA3B2");

        BtnTabUrun.BackgroundColor = mod == RaporModu.UrunAylik ? Color.FromArgb("#1976D2") : Color.FromArgb("#222731");
        BtnTabUrun.TextColor = mod == RaporModu.UrunAylik ? Colors.White : Color.FromArgb("#9AA3B2");

        if (mod == RaporModu.GunBazli)
        {
            GunNavigasyonBar.IsVisible = true;
            AyNavigasyonBar.IsVisible = false;
            PickerHedefWrapper.IsVisible = false;
            BtnMusteriEkstrePaylas.IsVisible = false;
        }
        else if (mod == RaporModu.MusteriAylik)
        {
            GunNavigasyonBar.IsVisible = false;
            AyNavigasyonBar.IsVisible = true;
            PickerHedefWrapper.IsVisible = true;
            BtnMusteriEkstrePaylas.IsVisible = true;
            PickerHedef.Title = "Müşteri Seçin";

            int oncekiSeciliId = (PickerHedef.SelectedIndex >= 0 && PickerHedef.SelectedIndex < _pickerMusteriler.Count)
                ? _pickerMusteriler[PickerHedef.SelectedIndex].Id
                : -1;

            _pickerMusteriler = _tumMusteriler
                .OrderByDescending(m => m.AktifMi)
                .ThenBy(m => m.SiraNo)
                .ThenBy(m => m.Id)
                .ToList();

            PickerHedef.ItemsSource = _pickerMusteriler
                .Select(m => m.AktifMi ? m.Ad : $"{m.Ad} (Pasif)")
                .ToList();

            int yeniIndex = _pickerMusteriler.FindIndex(m => m.Id == oncekiSeciliId);
            if (_pickerMusteriler.Count > 0)
                PickerHedef.SelectedIndex = yeniIndex >= 0 ? yeniIndex : 0;
        }
        else
        {
            GunNavigasyonBar.IsVisible = false;
            AyNavigasyonBar.IsVisible = true;
            PickerHedefWrapper.IsVisible = true;
            BtnMusteriEkstrePaylas.IsVisible = false;
            PickerHedef.Title = "Ürün Seçin";

            int oncekiSeciliId = (PickerHedef.SelectedIndex >= 0 && PickerHedef.SelectedIndex < _pickerUrunler.Count)
                ? _pickerUrunler[PickerHedef.SelectedIndex].Id
                : -1;

            _pickerUrunler = _tumUrunler
                .OrderByDescending(u => u.AktifMi)
                .ThenBy(u => u.Id)
                .ToList();

            PickerHedef.ItemsSource = _pickerUrunler
                .Select(u => u.AktifMi ? u.Ad : $"{u.Ad} (Pasif)")
                .ToList();

            int yeniIndex = _pickerUrunler.FindIndex(u => u.Id == oncekiSeciliId);
            if (_pickerUrunler.Count > 0)
                PickerHedef.SelectedIndex = yeniIndex >= 0 ? yeniIndex : 0;
        }

        _yukleniyor = false;
        await RaporuCizAsync();
    }

    private async void OnFiltreDegisti(object? sender, EventArgs e)
    {
        if (_yukleniyor) return;
        await RaporuCizAsync();
    }

    private async Task RaporuCizAsync()
    {
        int versiyon = ++_cizimVersiyonu;
        RaporModu mod = _aktifMod;
        DateTime seciliGun = TarihSecici.Date ?? DateTime.Today;
        DateTime seciliAy = new(_seciliAy.Year, _seciliAy.Month, 1);
        int pickerIndex = PickerHedef.SelectedIndex;

        try
        {
            if (mod == RaporModu.GunBazli)
                await GunBazliKontrolCizAsync(versiyon, seciliGun);
            else if (mod == RaporModu.MusteriAylik)
                await MusteriAylikKontrolCizAsync(versiyon, seciliAy, pickerIndex);
            else
                await UrunAylikKontrolCizAsync(versiyon, seciliAy, pickerIndex);
        }
        catch (Exception ex)
        {
            if (versiyon == _cizimVersiyonu)
            {
                TabloyuTemizle();
                BosMesajGoster($"Rapor oluşturulamadı: {ex.Message}");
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
    // 1. GÜN BAZLI KONTROL: Gerçek SQLite Verisi + Ekstra Toplam Kartları
    // =========================================================================
    private async Task GunBazliKontrolCizAsync(int versiyon, DateTime seciliGun)
    {
        string tarihIso = seciliGun.ToString("yyyy-MM-dd");

        // Önce tüm DB sorgularını tamamla; yeni bir çizim başladıysa UI'ya dokunmadan çık
        var gunSatislar = await DatabaseService.Instance.GunlukSatislariGetirAsync(tarihIso);
        var gunTahsilatlar = await DatabaseService.Instance.GunlukTahsilatlariGetirAsync(tarihIso);
        var tumSatislarTariheKadar = await DatabaseService.Instance.TumSatislariTariheKadarGetirAsync(tarihIso);
        var tumTahsilatlarTariheKadar = await DatabaseService.Instance.TumTahsilatlariTariheKadarGetirAsync(tarihIso);

        if (versiyon != _cizimVersiyonu) return;

        TabloyuTemizle();

        var satisMusteriIdleri = gunSatislar.Select(s => s.MusteriId).ToHashSet();
        var tahsilatMusteriIdleri = gunTahsilatlar.Select(t => t.MusteriId).ToHashSet();
        var gosterilecekMusteriler = _tumMusteriler
            .Where(m => m.AktifMi || satisMusteriIdleri.Contains(m.Id) || tahsilatMusteriIdleri.Contains(m.Id))
            .OrderBy(m => m.SiraNo)
            .ThenBy(m => m.Id)
            .ToList();

        if (gosterilecekMusteriler.Count == 0)
        {
            BosMesajGoster("Kayıtlı müşteri bulunamadı.");
            return;
        }

        var satisUrunIdleri = gunSatislar.Select(s => s.UrunId).ToHashSet();
        var gosterilecekUrunler = _tumUrunler
            .Where(u => u.AktifMi || satisUrunIdleri.Contains(u.Id))
            .OrderBy(u => u.Id)
            .ToList();

        var satisToplamByMusteri = tumSatislarTariheKadar
            .GroupBy(s => s.MusteriId)
            .ToDictionary(g => g.Key, g => g.Sum(x => (x.VerilenAdet - x.IadeAdet) * x.BirimFiyat));

        var tahsilatToplamByMusteri = tumTahsilatlarTariheKadar
            .GroupBy(t => t.MusteriId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Tutar));

        var urunVerilenToplam = new Dictionary<int, int>();
        var urunIadeToplam = new Dictionary<int, int>();
        var urunIadeSutunuVar = new Dictionary<int, bool>();

        foreach (var u in gosterilecekUrunler)
        {
            var uSatislar = gunSatislar.Where(s => s.UrunId == u.Id).ToList();
            urunVerilenToplam[u.Id] = uSatislar.Sum(s => s.VerilenAdet);
            urunIadeToplam[u.Id] = uSatislar.Sum(s => s.IadeAdet);
            urunIadeSutunuVar[u.Id] = _tumAyarlar.Any(a => a.UrunId == u.Id && a.IadeAlinirMi) || urunIadeToplam[u.Id] > 0;
        }

        decimal topCiro = gunSatislar.Sum(s => (s.VerilenAdet - s.IadeAdet) * s.BirimFiyat);
        decimal topNakit = gunTahsilatlar.Where(t => t.OdemeTipi != "IBAN").Sum(t => t.Tutar);
        decimal topIban = gunTahsilatlar.Where(t => t.OdemeTipi == "IBAN").Sum(t => t.Tutar);
        decimal topAlinan = topNakit + topIban;

        string[] urunRenkleri = { "#90CAF9", "#CE93D8", "#FFCC80", "#80CBC4", "#F48FB1", "#B0BEC5" };
        for (int i = 0; i < gosterilecekUrunler.Count; i++)
        {
            var u = gosterilecekUrunler[i];
            int vTop = urunVerilenToplam[u.Id];
            int iTop = urunIadeToplam[u.Id];
            string metin = urunIadeSutunuVar[u.Id] ? $"{vTop} (İade: {iTop})" : $"{vTop} Adet";
            OzetKartEkle($"Top. {u.Ad}", metin, urunRenkleri[i % urunRenkleri.Length]);
        }

        OzetKartEkle("Günlük Ciro", $"{ParaFormat.Sayi(topCiro)} ₺", "#4FC3F7");
        OzetKartEkle("Nakit", $"{ParaFormat.Sayi(topNakit)} ₺", "#81C784");
        if (topIban > 0)
            OzetKartEkle("IBAN", $"{ParaFormat.Sayi(topIban)} ₺", "#64B5F6");
        OzetKartEkle("Toplam Alınan", $"{ParaFormat.Sayi(topAlinan)} ₺", "#A5D6A7");

        var genislikler = new List<int> { 125 };
        var basliklar = new List<string> { "Dükkan Adı" };
        foreach (var u in gosterilecekUrunler)
        {
            genislikler.Add(urunIadeSutunuVar[u.Id] ? 130 : 105);
            basliklar.Add(u.Ad);
        }
        genislikler.AddRange(new[] { 95, 100, 105 });
        basliklar.AddRange(new[] { "Toplam", "Alınan", "Top. Borç" });

        TabloIskeletiKur(genislikler.ToArray(), basliklar.ToArray(), gosterilecekMusteriler.Count + 1);

        decimal genelToplamBorc = 0;

        for (int i = 0; i < gosterilecekMusteriler.Count; i++)
        {
            var musteri = gosterilecekMusteriler[i];
            int r = i + 1;
            int c = 0;

            string dukkanAd = musteri.AktifMi ? musteri.Ad : $"{musteri.Ad} (P)";
            HucreEkle(dukkanAd, r, c++, "#191C22", Color.FromArgb("#F5F7FA"), FontAttributes.Bold);

            decimal gunlukTutar = 0;

            foreach (var u in gosterilecekUrunler)
            {
                var ayar = _tumAyarlar.FirstOrDefault(a => a.MusteriId == musteri.Id && a.UrunId == u.Id);
                var satis = gunSatislar.FirstOrDefault(s => s.MusteriId == musteri.Id && s.UrunId == u.Id);

                bool aktif = ayar?.AktifMi ?? false;
                bool iadeVar = (ayar?.IadeAlinirMi ?? false) || (satis?.IadeAdet ?? 0) > 0;

                if (!aktif && satis == null)
                {
                    HucreEkle("—", r, c++, "#1C1F26", Color.FromArgb("#4E5666"));
                    continue;
                }

                int verilen = satis?.VerilenAdet ?? 0;
                int iade = satis?.IadeAdet ?? 0;
                decimal fiyat = satis != null ? satis.BirimFiyat : (ayar?.OzelFiyat ?? 0);
                gunlukTutar += (verilen - iade) * fiyat;

                string verilenMetin = verilen > 0 ? verilen.ToString() : "—";

                if (iadeVar)
                    IcIceIadeHucreEkle(r, c++, iade, verilenMetin, "#15181E", verilen > 0 ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#5C6475"));
                else
                    HucreEkle(verilenMetin, r, c++, "#15181E", verilen > 0 ? Color.FromArgb("#F5F7FA") : Color.FromArgb("#5C6475"), FontAttributes.Bold);
            }

            var tahsilatlar = gunTahsilatlar.Where(t => t.MusteriId == musteri.Id).ToList();
            decimal nakitAlinan = tahsilatlar.Where(t => t.OdemeTipi != "IBAN").Sum(t => t.Tutar);
            decimal ibanAlinan = tahsilatlar.Where(t => t.OdemeTipi == "IBAN").Sum(t => t.Tutar);
            decimal alinan = nakitAlinan + ibanAlinan;
            string tipEk = (nakitAlinan > 0, ibanAlinan > 0) switch { (true, true) => " (N+İ)", (false, true) => " (İ)", _ => "" };
            string alinanMetin = alinan > 0 ? $"{ParaFormat.Sayi(alinan)} ₺{tipEk}" : "—";

            decimal borc = musteri.DevredenBorc
                           + (satisToplamByMusteri.TryGetValue(musteri.Id, out var sTop) ? sTop : 0)
                           - (tahsilatToplamByMusteri.TryGetValue(musteri.Id, out var tTop) ? tTop : 0);
            genelToplamBorc += borc;

            HucreEkle($"{ParaFormat.Sayi(gunlukTutar)} ₺", r, c++, "#191C22", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
            HucreEkle(alinanMetin, r, c++, "#152B1E", Color.FromArgb("#81C784"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(borc)} ₺", r, c, "#191C22", borc > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#81C784"), FontAttributes.Bold);
        }

        int topRow = gosterilecekMusteriler.Count + 1;
        int tc = 0;
        HucreEkle("GENEL TOPLAM", topRow, tc++, "#1E2430", Colors.White, FontAttributes.Bold);
        foreach (var u in gosterilecekUrunler)
        {
            if (urunIadeSutunuVar[u.Id])
                IcIceIadeHucreEkle(topRow, tc++, urunIadeToplam[u.Id], urunVerilenToplam[u.Id].ToString(), "#1D2F47", Colors.White);
            else
                HucreEkle(urunVerilenToplam[u.Id].ToString(), topRow, tc++, "#1D2F47", Colors.White, FontAttributes.Bold);
        }
        HucreEkle($"{ParaFormat.Sayi(topCiro)} ₺", topRow, tc++, "#1E2430", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topAlinan)} ₺", topRow, tc++, "#1B4326", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(genelToplamBorc)} ₺", topRow, tc, "#321E4A", Colors.White, FontAttributes.Bold);
    }

    // =========================================================================
    // 2. MÜŞTERİ BAZLI AYLIK: 1–31 Günlük Döküm + Ödeme / Borç Sıfırlama Renkleri
    // =========================================================================
    private async Task MusteriAylikKontrolCizAsync(int versiyon, DateTime seciliAy, int pickerIndex)
    {
        if (pickerIndex < 0 || pickerIndex >= _pickerMusteriler.Count)
        {
            if (versiyon != _cizimVersiyonu) return;
            TabloyuTemizle();
            BosMesajGoster("Görüntülemek için önce müşteri ekleyin ve seçin.");
            return;
        }

        var musteri = _pickerMusteriler[pickerIndex];
        int ayGunSayisi = DateTime.DaysInMonth(seciliAy.Year, seciliAy.Month);
        string baslangicIso = new DateTime(seciliAy.Year, seciliAy.Month, 1).ToString("yyyy-MM-dd");
        string bitisIso = new DateTime(seciliAy.Year, seciliAy.Month, ayGunSayisi).ToString("yyyy-MM-dd");

        // Önce DB sorgularını bitir; stale çizimse UI'ya dokunmadan çık
        decimal ayBasiDevir = await DatabaseService.Instance.MusteriOncekiDevirBorcuGetirAsync(musteri, baslangicIso);
        var aylikSatislar = await DatabaseService.Instance.MusteriAylikSatislariGetirAsync(musteri.Id, baslangicIso, bitisIso);
        var aylikTahsilatlar = await DatabaseService.Instance.MusteriAylikTahsilatlariGetirAsync(musteri.Id, baslangicIso, bitisIso);

        if (versiyon != _cizimVersiyonu) return;

        TabloyuTemizle();

        var musteriAyarlari = _tumAyarlar.Where(a => a.MusteriId == musteri.Id).ToList();
        var satisUrunIdleri = aylikSatislar.Select(s => s.UrunId).ToHashSet();
        var aktifUrunIdleri = musteriAyarlari.Where(a => a.AktifMi).Select(a => a.UrunId).ToHashSet();

        var gosterilecekUrunler = _tumUrunler
            .Where(u => aktifUrunIdleri.Contains(u.Id) || satisUrunIdleri.Contains(u.Id))
            .OrderBy(u => u.Id)
            .ToList();

        if (gosterilecekUrunler.Count == 0)
            gosterilecekUrunler = _tumUrunler.Where(u => u.AktifMi).OrderBy(u => u.Id).ToList();

        int sonGun = ayGunSayisi;
        if (seciliAy.Year == DateTime.Today.Year && seciliAy.Month == DateTime.Today.Month)
        {
            int maxKayitGun = 0;
            foreach (var s in aylikSatislar)
                if (DateTime.TryParseExact(s.Tarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                    maxKayitGun = Math.Max(maxKayitGun, dt.Day);
            foreach (var t in aylikTahsilatlar)
                if (DateTime.TryParseExact(t.Tarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                    maxKayitGun = Math.Max(maxKayitGun, dt.Day);

            sonGun = Math.Min(ayGunSayisi, Math.Max(DateTime.Today.Day, maxKayitGun));
        }

        decimal aylikTutarToplam = aylikSatislar.Sum(s => (s.VerilenAdet - s.IadeAdet) * s.BirimFiyat);
        decimal aylikAlinanToplam = aylikTahsilatlar.Sum(t => t.Tutar);
        decimal aylikKusuratToplam = aylikTahsilatlar.Sum(t => t.KusuratSilinen);
        decimal donemSonuBorc = ayBasiDevir + aylikTutarToplam - (aylikAlinanToplam + aylikKusuratToplam);

        OzetKartEkle("Ay Başı Devir", $"{ParaFormat.Sayi(ayBasiDevir)} ₺", "#B0BEC5");
        OzetKartEkle("Aylık Tutar", $"{ParaFormat.Sayi(aylikTutarToplam)} ₺", "#90CAF9");
        OzetKartEkle("Aylık Ödenen", $"{ParaFormat.Sayi(aylikAlinanToplam)} ₺", "#81C784");
        if (aylikKusuratToplam > 0)
            OzetKartEkle("Küsürat Silinen", $"{ParaFormat.Sayi(aylikKusuratToplam)} ₺", "#FFCC80");
        OzetKartEkle("Dönem Sonu Borç", $"{ParaFormat.Sayi(donemSonuBorc)} ₺", donemSonuBorc > 0 ? "#F28B82" : "#81C784");
        OzetKartEkle("Renk Kodu", "Yeşil: Ödeme | Açık: Borç Sıfır", "#A5D6A7");

        var urunIadeVar = gosterilecekUrunler.ToDictionary(
            u => u.Id,
            u => musteriAyarlari.Any(a => a.UrunId == u.Id && a.IadeAlinirMi) || aylikSatislar.Any(s => s.UrunId == u.Id && s.IadeAdet > 0));

        var genislikler = new List<int> { 82 };
        var basliklar = new List<string> { "Tarih" };
        foreach (var u in gosterilecekUrunler)
        {
            genislikler.Add(urunIadeVar[u.Id] ? 125 : 95);
            basliklar.Add(u.Ad);
        }
        genislikler.AddRange(new[] { 95, 100, 105 });
        basliklar.AddRange(new[] { "Gün Toplam", "Alınan", "Kalan Borç" });

        TabloIskeletiKur(genislikler.ToArray(), basliklar.ToArray(), sonGun + 1);

        decimal yuruyenBorc = ayBasiDevir;
        var urunAylikVerilen = gosterilecekUrunler.ToDictionary(u => u.Id, _ => 0);
        var urunAylikIade = gosterilecekUrunler.ToDictionary(u => u.Id, _ => 0);

        for (int gun = 1; gun <= sonGun; gun++)
        {
            var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
            string gunIso = dt.ToString("yyyy-MM-dd");
            string gunEtiket = dt.ToString("dd MMM", TrKultur);

            var gunSatislari = aylikSatislar.Where(s => s.Tarih == gunIso).ToList();
            var gunTahsilatlari = aylikTahsilatlar.Where(t => t.Tarih == gunIso).ToList();

            decimal gunTutar = gunSatislari.Sum(s => (s.VerilenAdet - s.IadeAdet) * s.BirimFiyat);
            decimal gunNakit = gunTahsilatlari.Where(t => t.OdemeTipi != "IBAN").Sum(t => t.Tutar);
            decimal gunIban = gunTahsilatlari.Where(t => t.OdemeTipi == "IBAN").Sum(t => t.Tutar);
            decimal gunAlinan = gunNakit + gunIban;
            decimal gunKusurat = gunTahsilatlari.Sum(t => t.KusuratSilinen);
            string gunTipEk = (gunNakit > 0, gunIban > 0) switch { (true, true) => " (N+İ)", (false, true) => " (İ)", _ => "" };
            if (gunKusurat > 0) gunTipEk += $" (-{ParaFormat.Sayi(gunKusurat)})";
            yuruyenBorc += gunTutar - (gunAlinan + gunKusurat);

            bool borcSifirlandi = gunAlinan > 0 && yuruyenBorc <= 0;
            bool odemeYapildi = gunAlinan > 0 && yuruyenBorc > 0;

            string satirBg = borcSifirlandi ? "#A5D6A7" : (odemeYapildi ? "#1B4320" : "#15181E");
            Color yaziRengi = borcSifirlandi ? Colors.Black : Color.FromArgb("#F5F7FA");
            Color solukRengi = borcSifirlandi ? Color.FromArgb("#37474F") : Color.FromArgb("#5C6475");
            Color tutarRengi = borcSifirlandi ? Color.FromArgb("#0D47A1") : Color.FromArgb("#90CAF9");
            Color alinanRengi = borcSifirlandi ? Color.FromArgb("#1B5E20") : Color.FromArgb("#81C784");
            Color borcRengi = borcSifirlandi ? Colors.Black : (yuruyenBorc > 0 ? Color.FromArgb("#F28B82") : Color.FromArgb("#81C784"));

            int r = gun;
            int c = 0;

            HucreEkle(gunEtiket, r, c++, satirBg, yaziRengi, FontAttributes.Bold);

            foreach (var u in gosterilecekUrunler)
            {
                var satis = gunSatislari.FirstOrDefault(s => s.UrunId == u.Id);
                int verilen = satis?.VerilenAdet ?? 0;
                int iade = satis?.IadeAdet ?? 0;
                urunAylikVerilen[u.Id] += verilen;
                urunAylikIade[u.Id] += iade;

                string verilenMetin = verilen > 0 ? verilen.ToString() : "—";

                if (urunIadeVar[u.Id])
                    IcIceIadeHucreEkle(r, c++, iade, verilenMetin, satirBg, verilen > 0 ? yaziRengi : solukRengi);
                else
                    HucreEkle(verilenMetin, r, c++, satirBg, verilen > 0 ? yaziRengi : solukRengi);
            }

            HucreEkle(gunTutar > 0 ? $"{ParaFormat.Sayi(gunTutar)} ₺" : "—", r, c++, satirBg, gunTutar > 0 ? tutarRengi : solukRengi, FontAttributes.Bold);
            HucreEkle(gunAlinan > 0 ? $"{ParaFormat.Sayi(gunAlinan)} ₺{gunTipEk}" : "—", r, c++, satirBg, gunAlinan > 0 ? alinanRengi : solukRengi, FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(yuruyenBorc)} ₺", r, c, satirBg, borcRengi, FontAttributes.Bold);
        }

        int topRow = sonGun + 1;
        int tc = 0;
        HucreEkle("AYLIK TOP.", topRow, tc++, "#1E2430", Colors.White, FontAttributes.Bold);
        foreach (var u in gosterilecekUrunler)
        {
            if (urunIadeVar[u.Id])
                IcIceIadeHucreEkle(topRow, tc++, urunAylikIade[u.Id], urunAylikVerilen[u.Id].ToString(), "#1D2F47", Colors.White);
            else
                HucreEkle(urunAylikVerilen[u.Id].ToString(), topRow, tc++, "#1D2F47", Colors.White, FontAttributes.Bold);
        }
        HucreEkle($"{ParaFormat.Sayi(aylikTutarToplam)} ₺", topRow, tc++, "#1E2430", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(aylikAlinanToplam)} ₺", topRow, tc++, "#1B4326", Colors.White, FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(donemSonuBorc)} ₺", topRow, tc, "#321E4A", Colors.White, FontAttributes.Bold);
    }

    private async void OnMusteriEkstrePaylasClicked(object? sender, EventArgs e)
    {
        if (_aktifMod != RaporModu.MusteriAylik || PickerHedef.SelectedIndex < 0 || PickerHedef.SelectedIndex >= _pickerMusteriler.Count)
        {
            await DisplayAlertAsync("Uyarı", "Ekstre almak için önce bir müşteri seçin.", "Tamam");
            return;
        }

        string secim = await DisplayActionSheetAsync("Müşteri Ekstresi Paylaş", "İptal", null, "WhatsApp / Mesaj Özeti", "Excel (CSV) Tablosu");
        if (string.IsNullOrEmpty(secim) || secim == "İptal") return;

        var musteri = _pickerMusteriler[PickerHedef.SelectedIndex];
        var seciliAy = new DateTime(_seciliAy.Year, _seciliAy.Month, 1);
        int ayGunSayisi = DateTime.DaysInMonth(seciliAy.Year, seciliAy.Month);
        string baslangicIso = new DateTime(seciliAy.Year, seciliAy.Month, 1).ToString("yyyy-MM-dd");
        string bitisIso = new DateTime(seciliAy.Year, seciliAy.Month, ayGunSayisi).ToString("yyyy-MM-dd");
        string ayAdi = seciliAy.ToString("MMMM yyyy", TrKultur);

        decimal ayBasiDevir = await DatabaseService.Instance.MusteriOncekiDevirBorcuGetirAsync(musteri, baslangicIso);
        var aylikSatislar = await DatabaseService.Instance.MusteriAylikSatislariGetirAsync(musteri.Id, baslangicIso, bitisIso);
        var aylikTahsilatlar = await DatabaseService.Instance.MusteriAylikTahsilatlariGetirAsync(musteri.Id, baslangicIso, bitisIso);

        var musteriAyarlari = _tumAyarlar.Where(a => a.MusteriId == musteri.Id).ToList();
        var satisUrunIdleri = aylikSatislar.Select(s => s.UrunId).ToHashSet();
        var aktifUrunIdleri = musteriAyarlari.Where(a => a.AktifMi).Select(a => a.UrunId).ToHashSet();
        var gosterilecekUrunler = _tumUrunler
            .Where(u => aktifUrunIdleri.Contains(u.Id) || satisUrunIdleri.Contains(u.Id))
            .OrderBy(u => u.Id)
            .ToList();

        decimal aylikTutar = aylikSatislar.Sum(s => (s.VerilenAdet - s.IadeAdet) * s.BirimFiyat);
        decimal aylikOdenen = aylikTahsilatlar.Sum(t => t.Tutar);
        decimal donemSonuBorc = ayBasiDevir + aylikTutar - aylikOdenen;

        if (secim == "WhatsApp / Mesaj Özeti")
        {
            var sb = new StringBuilder();
            sb.AppendLine($"*{musteri.Ad} — {ayAdi} Ekstresi*");
            sb.AppendLine($"Ay Başı Devir: {ParaFormat.Sayi(ayBasiDevir)} ₺");
            sb.AppendLine("--------------------");

            decimal yuruyen = ayBasiDevir;
            for (int gun = 1; gun <= ayGunSayisi; gun++)
            {
                var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
                string gIso = dt.ToString("yyyy-MM-dd");
                var gs = aylikSatislar.Where(s => s.Tarih == gIso).ToList();
                var gt = aylikTahsilatlar.Where(t => t.Tarih == gIso).ToList();
                decimal tTutar = gs.Sum(s => (s.VerilenAdet - s.IadeAdet) * s.BirimFiyat);
                decimal tAlinan = gt.Sum(t => t.Tutar);
                if (tTutar == 0 && tAlinan == 0) continue;

                yuruyen += tTutar - tAlinan;
                string urunParca = string.Join(", ", gs.Select(s =>
                {
                    string uAd = _tumUrunler.FirstOrDefault(u => u.Id == s.UrunId)?.Ad ?? "Ürün";
                    return s.IadeAdet > 0 ? $"{uAd}:{s.VerilenAdet}(İade:{s.IadeAdet})" : $"{uAd}:{s.VerilenAdet}";
                }));
                string odemeParca = tAlinan > 0 ? $" | Ödenen: {ParaFormat.Sayi(tAlinan)} ₺" : "";
                sb.AppendLine($"{dt:dd.MM}: {urunParca} → {ParaFormat.Sayi(tTutar)} ₺{odemeParca} (Borç: {ParaFormat.Sayi(yuruyen)} ₺)");
            }

            sb.AppendLine("--------------------");
            sb.AppendLine($"Aylık Tutar: {ParaFormat.Sayi(aylikTutar)} ₺");
            sb.AppendLine($"Aylık Ödenen: {ParaFormat.Sayi(aylikOdenen)} ₺");
            sb.AppendLine($"*Güncel Kalan Borç: {ParaFormat.Sayi(donemSonuBorc)} ₺*");

            await EkstrePaylasim.MetinPaylasVeyaKopyalaAsync(this, $"{musteri.Ad} — {ayAdi}", sb.ToString());
        }
        else
        {
            var sb = new StringBuilder();
            var basliklar = new List<string> { "Tarih" };
            foreach (var u in gosterilecekUrunler)
            {
                basliklar.Add($"{u.Ad} Verilen");
                basliklar.Add($"{u.Ad} İade");
            }
            basliklar.AddRange(new[] { "Gün Toplam (TL)", "Nakit (TL)", "IBAN (TL)", "Kalan Borç (TL)" });
            sb.AppendLine(string.Join(";", basliklar.Select(EkstrePaylasim.CsvHucre)));

            decimal yuruyen = ayBasiDevir;
            for (int gun = 1; gun <= ayGunSayisi; gun++)
            {
                var dt = new DateTime(seciliAy.Year, seciliAy.Month, gun);
                string gIso = dt.ToString("yyyy-MM-dd");
                var gs = aylikSatislar.Where(s => s.Tarih == gIso).ToList();
                var gt = aylikTahsilatlar.Where(t => t.Tarih == gIso).ToList();
                decimal tTutar = gs.Sum(s => (s.VerilenAdet - s.IadeAdet) * s.BirimFiyat);
                decimal tNakit = gt.Where(t => t.OdemeTipi != "IBAN").Sum(t => t.Tutar);
                decimal tIban = gt.Where(t => t.OdemeTipi == "IBAN").Sum(t => t.Tutar);
                yuruyen += tTutar - (tNakit + tIban);

                var hucreler = new List<string> { dt.ToString("dd.MM.yyyy") };
                foreach (var u in gosterilecekUrunler)
                {
                    var s = gs.FirstOrDefault(x => x.UrunId == u.Id);
                    hucreler.Add((s?.VerilenAdet ?? 0).ToString());
                    hucreler.Add((s?.IadeAdet ?? 0).ToString());
                }
                hucreler.Add(tTutar.ToString("0.##", TrKultur));
                hucreler.Add(tNakit.ToString("0.##", TrKultur));
                hucreler.Add(tIban.ToString("0.##", TrKultur));
                hucreler.Add(yuruyen.ToString("0.##", TrKultur));
                sb.AppendLine(string.Join(";", hucreler.Select(EkstrePaylasim.CsvHucre)));
            }

            string dosyaKok = $"ekstre_{musteri.Ad}_{seciliAy:yyyy_MM}";
            await EkstrePaylasim.CsvKaydetVeyaPaylasAsync(this, dosyaKok, sb.ToString());
        }
    }

    // =========================================================================
    // 3. ÜRÜN BAZLI AYLIK: Seçilen Ayda Ürünün Dükkan Bazlı Toplam Satışı, İadesi, Cirosu
    // =========================================================================
    private async Task UrunAylikKontrolCizAsync(int versiyon, DateTime seciliAy, int pickerIndex)
    {
        if (pickerIndex < 0 || pickerIndex >= _pickerUrunler.Count)
        {
            if (versiyon != _cizimVersiyonu) return;
            TabloyuTemizle();
            BosMesajGoster("Görüntülemek için önce ürün ekleyin ve seçin.");
            return;
        }

        var urun = _pickerUrunler[pickerIndex];
        int ayGunSayisi = DateTime.DaysInMonth(seciliAy.Year, seciliAy.Month);
        string baslangicIso = new DateTime(seciliAy.Year, seciliAy.Month, 1).ToString("yyyy-MM-dd");
        string bitisIso = new DateTime(seciliAy.Year, seciliAy.Month, ayGunSayisi).ToString("yyyy-MM-dd");

        var tumAySatislar = await DatabaseService.Instance.GunlukSatislariTarihAraligindaGetirAsync(baslangicIso, bitisIso);

        if (versiyon != _cizimVersiyonu) return;

        TabloyuTemizle();

        var urunSatislar = tumAySatislar.Where(s => s.UrunId == urun.Id).ToList();

        var dukkanSatirlari = urunSatislar
            .GroupBy(s => s.MusteriId)
            .Select(g =>
            {
                var m = _tumMusteriler.FirstOrDefault(x => x.Id == g.Key);
                string ad = m != null ? (m.AktifMi ? m.Ad : $"{m.Ad} (P)") : $"Müşteri #{g.Key}";
                int sira = m?.SiraNo ?? int.MaxValue;
                int verilen = g.Sum(x => x.VerilenAdet);
                int iade = g.Sum(x => x.IadeAdet);
                decimal ciro = g.Sum(x => (x.VerilenAdet - x.IadeAdet) * x.BirimFiyat);
                return (Dukkan: ad, Sira: sira, Verilen: verilen, Iade: iade, Ciro: ciro);
            })
            .Where(x => x.Verilen > 0 || x.Iade > 0)
            .OrderBy(x => x.Sira)
            .ThenBy(x => x.Dukkan)
            .ToList();

        int topVerilen = dukkanSatirlari.Sum(x => x.Verilen);
        int topIade = dukkanSatirlari.Sum(x => x.Iade);
        int topNet = topVerilen - topIade;
        decimal topCiro = dukkanSatirlari.Sum(x => x.Ciro);

        OzetKartEkle("Aylık Satılan", $"{topVerilen} Adet", "#90CAF9");
        OzetKartEkle("Aylık İade", $"{topIade} Adet", "#F28B82");
        OzetKartEkle("Net Satış", $"{topNet} Adet", "#CE93D8");
        OzetKartEkle("Aylık Ciro", $"{ParaFormat.Sayi(topCiro)} ₺", "#81C784");

        if (dukkanSatirlari.Count == 0)
        {
            BosMesajGoster($"{seciliAy.ToString("MMMM yyyy", TrKultur)} ayında '{urun.Ad}' için satış kaydı bulunamadı.");
            return;
        }

        int[] genislikler = { 135, 85, 70, 85, 110 };
        string[] basliklar = { "Dükkan", "Verilen", "İade", "Net Adet", "Toplam Ciro" };

        TabloIskeletiKur(genislikler, basliklar, dukkanSatirlari.Count + 1);

        for (int i = 0; i < dukkanSatirlari.Count; i++)
        {
            var d = dukkanSatirlari[i];
            int r = i + 1;
            int net = d.Verilen - d.Iade;

            HucreEkle(d.Dukkan, r, 0, "#191C22", Color.FromArgb("#F5F7FA"), FontAttributes.Bold);
            HucreEkle(d.Verilen.ToString(), r, 1, "#15181E", Color.FromArgb("#F5F7FA"));
            HucreEkle(d.Iade.ToString(), r, 2, "#3D1C22", Color.FromArgb("#F28B82"), FontAttributes.Bold);
            HucreEkle(net.ToString(), r, 3, "#15181E", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
            HucreEkle($"{ParaFormat.Sayi(d.Ciro)} ₺", r, 4, "#152B1E", Color.FromArgb("#81C784"), FontAttributes.Bold);
        }

        int topRow = dukkanSatirlari.Count + 1;
        HucreEkle("AYLIK TOPLAM", topRow, 0, "#1E2430", Colors.White, FontAttributes.Bold);
        HucreEkle(topVerilen.ToString(), topRow, 1, "#1D2F47", Colors.White, FontAttributes.Bold);
        HucreEkle(topIade.ToString(), topRow, 2, "#4B2228", Colors.White, FontAttributes.Bold);
        HucreEkle(topNet.ToString(), topRow, 3, "#1D2F47", Color.FromArgb("#90CAF9"), FontAttributes.Bold);
        HucreEkle($"{ParaFormat.Sayi(topCiro)} ₺", topRow, 4, "#1B4326", Colors.White, FontAttributes.Bold);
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

    private void IcIceIadeHucreEkle(int row, int col, int iade, string verilen, string sagBgHex, Color sagYaziRengi)
    {
        var icGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = 36 },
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
                Text = verilen,
                TextColor = sagYaziRengi,
                FontSize = verilen.Length > 8 ? 11 : (verilen.Contains('+') ? 12 : 13),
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
