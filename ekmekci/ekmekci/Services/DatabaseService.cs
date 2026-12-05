using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using SQLite;
using ekmekci.Models;

namespace ekmekci.Services;

public class DatabaseService
{
    private static readonly StringComparer TrIgnoreCase = StringComparer.Create(new CultureInfo("tr-TR"), true);
    private static DatabaseService? _instance;
    public static DatabaseService Instance => _instance ??= new DatabaseService();

    private SQLiteAsyncConnection? _db;
    private readonly SemaphoreSlim _initLock = new(1, 1);
#if TEST_KLON
    public const string DbDosyaAdi = "ekmekci_test.db";
#else
    public const string DbDosyaAdi = "ekmekci.db";
#endif
    public string DbPath { get; }
    private readonly bool _syncTetikle;

    public DatabaseService()
    {
        DbPath = Path.Combine(FileSystem.AppDataDirectory, DbDosyaAdi);
        _syncTetikle = true;
    }

    internal DatabaseService(string ozelDbYolu, bool syncTetikle = false)
    {
        DbPath = ozelDbYolu;
        _syncTetikle = syncTetikle;
    }

    private async Task InitAsync()
    {
        if (_db != null) return;

        await _initLock.WaitAsync();
        try
        {
            if (_db != null) return;

            var conn = new SQLiteAsyncConnection(DbPath,
                SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

            await conn.ExecuteScalarAsync<string>("PRAGMA journal_mode=WAL;");
            await conn.ExecuteAsync("PRAGMA synchronous=NORMAL;");
            await conn.ExecuteScalarAsync<int>("PRAGMA busy_timeout=5000;");

            await conn.CreateTableAsync<UrunCesidi>();
            await conn.CreateTableAsync<Urun>();
            await conn.CreateTableAsync<MusteriGrubu>();
            await conn.CreateTableAsync<Musteri>();
            await conn.CreateTableAsync<MusteriUrunAyar>();
            await conn.CreateTableAsync<GunlukSatis>();
            await conn.CreateTableAsync<Tahsilat>();

            // Ana Kasa tabloları
            await conn.CreateTableAsync<GunlukKasaGelir>();
            await conn.CreateTableAsync<Tedarikci>();
            await conn.CreateTableAsync<KasaUrunCesidi>();
            await conn.CreateTableAsync<KasaUrun>();
            await conn.CreateTableAsync<TedarikciUrunAyar>();
            await conn.CreateTableAsync<TedarikciUrun>();
            await conn.CreateTableAsync<GelenUrunKayit>();
            await conn.CreateTableAsync<TedarikciOdeme>();
            await conn.CreateTableAsync<Calisan>();
            await conn.CreateTableAsync<CalisanOdeme>();
            await conn.CreateTableAsync<GiderKategorisi>();
            await conn.CreateTableAsync<GiderKaydi>();
            await conn.CreateTableAsync<VeresiyeKisi>();
            await conn.CreateTableAsync<VeresiyeHareket>();

            // Tarihli fiyat geçmişi tabloları
            await conn.CreateTableAsync<MusteriFiyatGecmisi>();
            await conn.CreateTableAsync<TedarikciFiyatGecmisi>();

            // İşletme, rol, yetki, personel, bildirim ve sync tabloları
            var mevcutSutunlar = await conn.GetTableInfoAsync(nameof(IsletmeAyar));
            bool sayfaYetkileriYeniEklendi = mevcutSutunlar.Count > 0 && !mevcutSutunlar.Any(c => c.Name == nameof(IsletmeAyar.YetkiMusteriYonetim));
            bool yeniYetkilerEklendi = mevcutSutunlar.Count > 0 && !mevcutSutunlar.Any(c => c.Name == nameof(IsletmeAyar.YetkiSatisIade));
            await conn.CreateTableAsync<IsletmeAyar>();
            if (sayfaYetkileriYeniEklendi)
            {
                await conn.ExecuteAsync(
                    "UPDATE IsletmeAyar SET YetkiMusteriYonetim = 1, YetkiUrunYonetim = 1, YetkiKontrolRapor = 1, YetkiZamYap = 1, YetkiFiyatDegistir = 1");
            }
            if (yeniYetkilerEklendi)
            {
                await conn.ExecuteAsync(
                    "UPDATE IsletmeAyar SET YetkiSatisIade = 1, YetkiTahsilat = 1, YetkiKusuratSil = 1, YetkiDevredenBorc = 1, " +
                    "YetkiTezgahGelir = 1, YetkiGelenUrun = 1, YetkiTedarikciOdeme = 1, YetkiTedarikciYonetim = 1, " +
                    "YetkiTedarikciFiyat = 1, YetkiKasaUrunYonetim = 1, YetkiCalisan = 1, YetkiGider = 1, YetkiVeresiye = 1, YetkiKasaKontrol = 1");
            }

            await conn.CreateTableAsync<PersonelHesap>();

            var bildirimSutunlar = await conn.GetTableInfoAsync(nameof(DegisiklikBildirimi));
            bool kritikSutunYeni = bildirimSutunlar.Count > 0 && !bildirimSutunlar.Any(c => c.Name == nameof(DegisiklikBildirimi.KritikMi));
            await conn.CreateTableAsync<DegisiklikBildirimi>();
            if (kritikSutunYeni)
            {
                await conn.ExecuteAsync("UPDATE DegisiklikBildirimi SET KritikMi = 1, Modul = 'Servis'");
            }
            await conn.CreateTableAsync<SyncSilinenKayit>();

            // Önceki sürümlerden kalmış olabilecek sıfır tutarlı/adetli hayalet satırları temizle
            await conn.ExecuteAsync("DELETE FROM Tahsilat WHERE Tutar <= 0 AND KusuratSilinen <= 0");
            await conn.ExecuteAsync("DELETE FROM TedarikciOdeme WHERE Tutar <= 0 AND KusuratSilinen <= 0");
            await conn.ExecuteAsync("DELETE FROM GunlukSatis WHERE VerilenAdet <= 0 AND IadeAdet <= 0");
            await conn.ExecuteAsync("DELETE FROM GelenUrunKayit WHERE GelenAdet <= 0 AND IadeAdet <= 0");
            await conn.ExecuteAsync("DELETE FROM VeresiyeHareket WHERE Tutar <= 0");

            // 90 günden eski işlem günlüğü kayıtlarını otomatik temizle
            DateTime sinir = DateTime.Now.AddDays(-90);
            await conn.ExecuteAsync("DELETE FROM DegisiklikBildirimi WHERE IslemTarihi < ?", sinir);

            _db = conn;
        }
        finally
        {
            _initLock.Release();
        }
    }

    internal async Task<SQLiteAsyncConnection> GetConnectionAsync()
    {
        await InitAsync();
        return _db!;
    }

    private DateTime NowUtcVeEsitle()
    {
        if (_syncTetikle)
            SupabaseSyncService.Instance.DegisiklikOldu();
        return DateTime.UtcNow;
    }

    // =========================================================================
    // İŞLETME, ROL, YETKİ, OTURUM VE BİLDİRİM YÖNETİMİ
    // =========================================================================
    public async Task<IsletmeAyar?> IsletmeAyarGetirAsync()
    {
        await InitAsync();
        return await _db!.FindAsync<IsletmeAyar>(1);
    }

    public async Task<bool> PatronMuAsync()
    {
        var ayar = await IsletmeAyarGetirAsync();
        return ayar != null && ayar.Rol == "Patron";
    }

    public async Task<bool> KasiyerMiAsync()
    {
        var ayar = await IsletmeAyarGetirAsync();
        return ayar != null && ayar.Rol == "Kasiyer";
    }

    public async Task<bool> YetkiliMiAsync(Func<IsletmeAyar, bool> kontrol)
    {
        var ayar = await IsletmeAyarGetirAsync();
        if (ayar == null || ayar.PatronMu) return true;
        return kontrol(ayar);
    }

    public async Task IsletmeAyarKaydetAsync(IsletmeAyar ayar)
    {
        await InitAsync();
        ayar.Id = 1;
        ayar.GuncellenmeTarihi = DateTime.UtcNow;
        var mevcut = await _db!.FindAsync<IsletmeAyar>(1);
        if (mevcut == null)
            await _db.InsertAsync(ayar);
        else
            await _db.UpdateAsync(ayar);
    }

    public async Task OturumKapatVeTemizleAsync()
    {
        await InitAsync();
        await TumOperasyonelVerileriTemizleAsync();
        await _db!.DeleteAllAsync<IsletmeAyar>();
    }

    public async Task TumOperasyonelVerileriTemizleAsync()
    {
        await InitAsync();
        await _db!.DeleteAllAsync<UrunCesidi>();
        await _db.DeleteAllAsync<Urun>();
        await _db.DeleteAllAsync<MusteriGrubu>();
        await _db.DeleteAllAsync<Musteri>();
        await _db.DeleteAllAsync<MusteriUrunAyar>();
        await _db.DeleteAllAsync<GunlukSatis>();
        await _db.DeleteAllAsync<Tahsilat>();
        await _db.DeleteAllAsync<MusteriFiyatGecmisi>();

        await _db.DeleteAllAsync<GunlukKasaGelir>();
        await _db.DeleteAllAsync<Tedarikci>();
        await _db.DeleteAllAsync<KasaUrunCesidi>();
        await _db.DeleteAllAsync<KasaUrun>();
        await _db.DeleteAllAsync<TedarikciUrunAyar>();
        await _db.DeleteAllAsync<TedarikciUrun>();
        await _db.DeleteAllAsync<GelenUrunKayit>();
        await _db.DeleteAllAsync<TedarikciOdeme>();
        await _db.DeleteAllAsync<TedarikciFiyatGecmisi>();
        await _db.DeleteAllAsync<Calisan>();
        await _db.DeleteAllAsync<CalisanOdeme>();
        await _db.DeleteAllAsync<GiderKategorisi>();
        await _db.DeleteAllAsync<GiderKaydi>();
        await _db.DeleteAllAsync<VeresiyeKisi>();
        await _db.DeleteAllAsync<VeresiyeHareket>();
        await _db.DeleteAllAsync<DegisiklikBildirimi>();
        await _db.DeleteAllAsync<PersonelHesap>();
        await _db.DeleteAllAsync<SyncSilinenKayit>();
    }

    public static string PinHashle(string pin)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"ekmekci_pin::{pin.Trim()}"));
        return Convert.ToHexString(bytes);
    }

    public static string YeniServisKoduUret(string? _ = null)
    {
        // Karışabilecek karakterler (0/O, 1/I/L) hariç 31 karakterli kriptografik alfabe -> 4-4-4
        const string alfabe = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        Span<char> blok = stackalloc char[14];
        for (int i = 0; i < 14; i++)
        {
            if (i == 4 || i == 9)
                blok[i] = '-';
            else
                blok[i] = alfabe[RandomNumberGenerator.GetInt32(alfabe.Length)];
        }
        return new string(blok);
    }

    public async Task SyncSilinenKayitEkleAsync(string tabloAdi, string? syncId)
    {
        if (string.IsNullOrWhiteSpace(syncId)) return;
        await InitAsync();
        await _db!.InsertAsync(new SyncSilinenKayit
        {
            TabloAdi = tabloAdi,
            SyncId = syncId,
            SilinmeTarihi = DateTime.UtcNow
        });
        SupabaseSyncService.Instance.DegisiklikOldu();
    }

    // --- İŞLEM GÜNLÜĞÜ VE KRİTİK DEĞİŞİKLİK BİLDİRİMLERİ ---
    public async Task BildirimEkleAsync(DegisiklikBildirimi bildirim)
    {
        await InitAsync();
        if (string.IsNullOrWhiteSpace(bildirim.SyncId))
            bildirim.SyncId = Guid.NewGuid().ToString("N");
        if (string.IsNullOrWhiteSpace(bildirim.Rol))
        {
            var ayar = await IsletmeAyarGetirAsync();
            bildirim.Rol = ayar?.Rol ?? "Patron";
            if (string.IsNullOrWhiteSpace(bildirim.YapanKisi))
                bildirim.YapanKisi = ayar?.KullaniciAdi ?? "Patron";
        }
        bildirim.GuncellenmeTarihi = NowUtcVeEsitle();
        await _db!.InsertAsync(bildirim);
    }

    public async Task IslemLoglaAsync(
        string modul,
        string kategori,
        string baslik,
        string eskiDeger,
        string yeniDeger,
        string? hedefTarihIso = null,
        bool kritikMi = false)
    {
        var ayar = await IsletmeAyarGetirAsync();
        await BildirimEkleAsync(new DegisiklikBildirimi
        {
            YapanKisi = string.IsNullOrWhiteSpace(ayar?.KullaniciAdi) ? "Patron" : ayar.KullaniciAdi,
            Rol = string.IsNullOrWhiteSpace(ayar?.Rol) ? "Patron" : ayar.Rol,
            Modul = modul,
            KritikMi = kritikMi,
            IslemTarihi = DateTime.Now,
            HedefTarih = string.IsNullOrWhiteSpace(hedefTarihIso) ? DateTime.Today.ToString("yyyy-MM-dd") : hedefTarihIso,
            Kategori = kategori,
            Baslik = baslik,
            EskiDeger = eskiDeger ?? string.Empty,
            YeniDeger = yeniDeger ?? string.Empty,
            OkunduMu = !kritikMi // Normal günlük işlem logları kritik okunmamış rozetini şişirmez
        });
    }

    public async Task<List<DegisiklikBildirimi>> BildirimleriGetirAsync(bool? sadeceKritik = null)
    {
        await InitAsync();
        var liste = await _db!.Table<DegisiklikBildirimi>().ToListAsync();
        if (sadeceKritik.HasValue)
            liste = liste.Where(x => x.KritikMi == sadeceKritik.Value).ToList();
        return liste.OrderByDescending(x => x.IslemTarihi).ThenByDescending(x => x.Id).ToList();
    }

    public async Task<int> OkunmamisBildirimSayisiGetirAsync()
    {
        await InitAsync();
        return await _db!.Table<DegisiklikBildirimi>().Where(x => x.KritikMi && !x.OkunduMu).CountAsync();
    }

    public async Task<int> EskiLoglariTemizleAsync(int gun = 90)
    {
        await InitAsync();
        DateTime sinir = DateTime.Now.AddDays(-Math.Max(gun, 7));
        return await _db!.ExecuteAsync("DELETE FROM DegisiklikBildirimi WHERE IslemTarihi < ?", sinir);
    }

    public async Task<List<PersonelHesap>> PersonelleriYerelGetirAsync(string? rol = null)
    {
        await InitAsync();
        var q = _db!.Table<PersonelHesap>();
        var liste = string.IsNullOrWhiteSpace(rol)
            ? await q.ToListAsync()
            : await q.Where(x => x.Rol == rol).ToListAsync();
        return liste.OrderByDescending(x => x.AktifMi).ThenBy(x => x.Ad, TrIgnoreCase).ToList();
    }

    public async Task PersonelleriYerelKaydetAsync(IEnumerable<PersonelHesap> liste, string? rol = null)
    {
        await InitAsync();
        if (string.IsNullOrWhiteSpace(rol))
            await _db!.DeleteAllAsync<PersonelHesap>();
        else
            await _db!.ExecuteAsync("DELETE FROM PersonelHesap WHERE Rol = ?", rol);

        foreach (var p in liste)
            await _db.InsertOrReplaceAsync(p);
    }

    public async Task BildirimOkunduIsaretleAsync(int id)
    {
        await InitAsync();
        var item = await _db!.FindAsync<DegisiklikBildirimi>(id);
        if (item != null && !item.OkunduMu)
        {
            item.OkunduMu = true;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task TumBildirimleriOkunduYapAsync()
    {
        await InitAsync();
        var okunmamislar = await _db!.Table<DegisiklikBildirimi>().Where(x => !x.OkunduMu).ToListAsync();
        foreach (var b in okunmamislar)
        {
            b.OkunduMu = true;
            b.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(b);
        }
    }

    public async Task BildirimSilAsync(int id)
    {
        await InitAsync();
        var item = await _db!.FindAsync<DegisiklikBildirimi>(id);
        if (item != null)
        {
            await SyncSilinenKayitEkleAsync("degisiklik_bildirimi", item.SyncId);
            await _db.DeleteAsync(item);
        }
    }

    // --- ÜRÜN ÇEŞİTLERİ ---
    public async Task<List<UrunCesidi>> UrunCesitleriniGetirAsync()
    {
        await InitAsync();
        return await _db!.Table<UrunCesidi>().Where(x => x.AktifMi).ToListAsync();
    }

    public async Task UrunCesidiKaydetAsync(UrunCesidi cesit)
    {
        await InitAsync();
        cesit.GuncellenmeTarihi = NowUtcVeEsitle();
        if (cesit.Id == 0) await _db!.InsertAsync(cesit);
        else await _db!.UpdateAsync(cesit);
    }

    public async Task UrunCesidiPasifeAlAsync(int id)
    {
        await InitAsync();
        var item = await _db!.FindAsync<UrunCesidi>(id);
        if (item != null)
        {
            item.AktifMi = false;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task<UrunCesidi?> UrunCesidiAdlaGetirAsync(string ad)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<UrunCesidi>().ToListAsync();
        return tumu.FirstOrDefault(x => TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    // --- ÜRÜNLER ---
    public async Task<List<Urun>> UrunleriGetirAsync(bool sadeceAktif = true)
    {
        await InitAsync();
        var query = _db!.Table<Urun>();
        return sadeceAktif
            ? await query.Where(x => x.AktifMi).ToListAsync()
            : await query.ToListAsync();
    }

    public async Task UrunKaydetAsync(Urun urun)
    {
        await InitAsync();
        urun.GuncellenmeTarihi = NowUtcVeEsitle();
        if (urun.Id == 0) await _db!.InsertAsync(urun);
        else await _db!.UpdateAsync(urun);
    }

    public async Task UrunPasifeAlAsync(int id)
        => await UrunAktiflikAyarlaAsync(id, false);

    public async Task UrunAktiflikAyarlaAsync(int id, bool aktifMi)
    {
        await InitAsync();
        var item = await _db!.FindAsync<Urun>(id);
        if (item != null)
        {
            item.AktifMi = aktifMi;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task<Urun?> UrunAdlaGetirAsync(string ad, int haricId = 0)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<Urun>().ToListAsync();
        return tumu.FirstOrDefault(x => x.Id != haricId && TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    // --- MÜŞTERİ GRUPLARI ---
    public async Task<List<MusteriGrubu>> MusteriGruplariniGetirAsync()
    {
        await InitAsync();
        return await _db!.Table<MusteriGrubu>().Where(x => x.AktifMi).ToListAsync();
    }

    public async Task MusteriGrubuKaydetAsync(MusteriGrubu grup)
    {
        await InitAsync();
        grup.GuncellenmeTarihi = NowUtcVeEsitle();
        if (grup.Id == 0) await _db!.InsertAsync(grup);
        else await _db!.UpdateAsync(grup);
    }

    public async Task MusteriGrubuPasifeAlAsync(int id)
    {
        await InitAsync();
        var item = await _db!.FindAsync<MusteriGrubu>(id);
        if (item != null)
        {
            item.AktifMi = false;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task<MusteriGrubu?> MusteriGrubuAdlaGetirAsync(string ad)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<MusteriGrubu>().ToListAsync();
        return tumu.FirstOrDefault(x => TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    // --- MÜŞTERİLER ---
    public async Task<List<Musteri>> MusterileriGetirAsync(bool sadeceAktif = true)
    {
        await InitAsync();
        var query = _db!.Table<Musteri>();
        var liste = sadeceAktif
            ? await query.Where(x => x.AktifMi).ToListAsync()
            : await query.ToListAsync();
        return liste.OrderBy(x => x.SiraNo).ThenBy(x => x.Id).ToList();
    }

    public async Task<int> MusteriKaydetAsync(Musteri musteri)
    {
        await InitAsync();
        musteri.GuncellenmeTarihi = NowUtcVeEsitle();
        if (musteri.Id == 0)
        {
            var mevcutlar = await _db!.Table<Musteri>().ToListAsync();
            musteri.SiraNo = mevcutlar.Count > 0 ? mevcutlar.Max(x => x.SiraNo) + 1 : 1;
            await _db.InsertAsync(musteri);
        }
        else
        {
            await _db!.UpdateAsync(musteri);
        }
        return musteri.Id;
    }

    public async Task MusteriPasifeAlAsync(int id)
        => await MusteriAktiflikAyarlaAsync(id, false);

    public async Task MusteriAktiflikAyarlaAsync(int id, bool aktifMi)
    {
        await InitAsync();
        var item = await _db!.FindAsync<Musteri>(id);
        if (item != null)
        {
            item.AktifMi = aktifMi;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task<Musteri?> MusteriAdlaGetirAsync(string ad, int haricId = 0)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<Musteri>().ToListAsync();
        return tumu.FirstOrDefault(x => x.Id != haricId && TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    // --- MÜŞTERİ ÜRÜN AYARLARI ---
    public async Task<List<MusteriUrunAyar>> MusteriUrunAyarlariniGetirAsync(int musteriId)
    {
        await InitAsync();
        return await _db!.Table<MusteriUrunAyar>().Where(x => x.MusteriId == musteriId).ToListAsync();
    }

    public async Task MusteriUrunAyarlariniKaydetAsync(int musteriId, List<MusteriUrunAyar> ayarlar)
    {
        await InitAsync();
        string bugunIso = DateTime.Today.ToString("yyyy-MM-dd");
        var mevcutGecmis = await _db!.Table<MusteriFiyatGecmisi>()
            .Where(x => x.MusteriId == musteriId)
            .ToListAsync();

        var eskiler = await _db.Table<MusteriUrunAyar>().Where(x => x.MusteriId == musteriId).ToListAsync();
        var eskiSyncByUrun = eskiler.ToDictionary(x => x.UrunId, x => x.SyncId);
        foreach (var eski in eskiler)
            await _db.DeleteAsync(eski);

        foreach (var ayar in ayarlar)
        {
            ayar.Id = 0;
            ayar.MusteriId = musteriId;
            ayar.SyncId = eskiSyncByUrun.TryGetValue(ayar.UrunId, out var sid) && !string.IsNullOrWhiteSpace(sid)
                ? sid
                : Guid.NewGuid().ToString("N");
            ayar.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.InsertAsync(ayar);

            if (ayar.AktifMi && ayar.OzelFiyat > 0)
            {
                var urunGecmisi = mevcutGecmis.Where(x => x.UrunId == ayar.UrunId).ToList();
                if (urunGecmisi.Count > 0)
                {
                    decimal mevcutGecerli = GecerliFiyatBul(urunGecmisi, musteriId, ayar.UrunId, bugunIso, ayar.OzelFiyat);
                    if (mevcutGecerli != ayar.OzelFiyat)
                    {
                        var bugunKayit = urunGecmisi.FirstOrDefault(x => x.BaslangicTarihi == bugunIso);
                        if (bugunKayit != null)
                        {
                            bugunKayit.Fiyat = ayar.OzelFiyat;
                            bugunKayit.GuncellenmeTarihi = NowUtcVeEsitle();
                            await _db.UpdateAsync(bugunKayit);
                        }
                        else
                        {
                            await _db.InsertAsync(new MusteriFiyatGecmisi
                            {
                                MusteriId = musteriId,
                                UrunId = ayar.UrunId,
                                BaslangicTarihi = bugunIso,
                                Fiyat = ayar.OzelFiyat,
                                GuncellenmeTarihi = NowUtcVeEsitle()
                            });
                        }
                    }
                }

                // Bugünkü mevcut satışların veya 0 ₺ donmuş kayıtların birim fiyatını otomatik güncelle
                var guncellenecekSatislar = await _db.QueryAsync<GunlukSatis>(
                    "SELECT * FROM GunlukSatis WHERE MusteriId = ? AND UrunId = ? AND (Tarih = ? OR BirimFiyat <= 0)",
                    musteriId, ayar.UrunId, bugunIso);
                foreach (var satis in guncellenecekSatislar)
                {
                    if (satis.BirimFiyat != ayar.OzelFiyat)
                    {
                        satis.BirimFiyat = ayar.OzelFiyat;
                        satis.GuncellenmeTarihi = NowUtcVeEsitle();
                        await _db.UpdateAsync(satis);
                    }
                }
            }
        }
    }

    // --- GÜNLÜK SATIŞ VE TAHSİLAT ---
    private static List<GunlukSatis> TemizleSatis(List<GunlukSatis> liste)
    {
        foreach (var s in liste) s.BirimFiyat = R2(s.BirimFiyat);
        return liste;
    }

    private static List<GelenUrunKayit> TemizleGelen(List<GelenUrunKayit> liste)
    {
        foreach (var g in liste) g.BirimFiyat = R2(g.BirimFiyat);
        return liste;
    }

    public async Task<List<GunlukSatis>> GunlukSatislariGetirAsync(string tarihIso)
    {
        await InitAsync();
        return TemizleSatis(await _db!.Table<GunlukSatis>().Where(x => x.Tarih == tarihIso).ToListAsync());
    }

    public async Task GunlukSatisKaydetAsync(GunlukSatis satis)
    {
        await InitAsync();
        satis.VerilenAdet = Math.Max(0, satis.VerilenAdet);
        satis.IadeAdet = Math.Max(0, satis.IadeAdet);
        satis.BirimFiyat = Math.Max(0m, R2(satis.BirimFiyat));
        satis.GuncellenmeTarihi = NowUtcVeEsitle();
        var mevcut = await _db!.Table<GunlukSatis>()
            .FirstOrDefaultAsync(x => x.Tarih == satis.Tarih && x.MusteriId == satis.MusteriId && x.UrunId == satis.UrunId);

        if (satis.VerilenAdet <= 0 && satis.IadeAdet <= 0)
        {
            if (mevcut != null)
            {
                await SyncSilinenKayitEkleAsync("gunluk_satis", mevcut.SyncId);
                await _db.DeleteAsync(mevcut);
            }
            return;
        }

        if (mevcut == null)
        {
            if (string.IsNullOrWhiteSpace(satis.SyncId))
                satis.SyncId = Guid.NewGuid().ToString("N");
            await _db.InsertAsync(satis);
        }
        else
        {
            satis.Id = mevcut.Id;
            satis.SyncId = string.IsNullOrWhiteSpace(mevcut.SyncId) ? Guid.NewGuid().ToString("N") : mevcut.SyncId;
            await _db.UpdateAsync(satis);
        }
    }

    private static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private static List<Tahsilat> TemizleTahsilat(List<Tahsilat> liste)
    {
        foreach (var t in liste) { t.Tutar = R2(t.Tutar); t.KusuratSilinen = R2(t.KusuratSilinen); }
        return liste;
    }

    private static List<TedarikciOdeme> TemizleTedOdeme(List<TedarikciOdeme> liste)
    {
        foreach (var o in liste) { o.Tutar = R2(o.Tutar); o.KusuratSilinen = R2(o.KusuratSilinen); }
        return liste;
    }

    public async Task<List<Tahsilat>> GunlukTahsilatlariGetirAsync(string tarihIso)
    {
        await InitAsync();
        return TemizleTahsilat(await _db!.Table<Tahsilat>().Where(x => x.Tarih == tarihIso).ToListAsync());
    }

    public async Task TahsilatKaydetAsync(Tahsilat tahsilat)
    {
        await InitAsync();
        tahsilat.GuncellenmeTarihi = NowUtcVeEsitle();
        if (tahsilat.Id == 0) await _db!.InsertAsync(tahsilat);
        else await _db!.UpdateAsync(tahsilat);
    }

    // --- YEDEKLEME VE SIKIŞTIRMA (BAKIM) ---
    public async Task<string> YedekAlZipAsync(string? hedefKlasor = null)
    {
        await InitAsync();

        string dosyaAdi = $"ekmekci_yedek_{DateTime.Now:yyyyMMdd_HHmmss}.zip";
        string klasor = string.IsNullOrWhiteSpace(hedefKlasor) ? FileSystem.CacheDirectory : hedefKlasor;
        Directory.CreateDirectory(klasor);

        string zipYolu = Path.Combine(klasor, dosyaAdi);
        string geciciDbYolu = Path.Combine(FileSystem.CacheDirectory, $"backup_{Guid.NewGuid():N}.db");

        try
        {
            // SQLite'in resmi online yedekleme API'si (açık bağlantıda kilit/WAL hatası vermez)
            await _db!.BackupAsync(geciciDbYolu);

            // GÜVENLİK: Paylaşılabilecek yedek dosyasından canlı oturum token'ı, PIN hash ve personel önbelleğini temizle
            var temizDb = new SQLiteAsyncConnection(geciciDbYolu, SQLiteOpenFlags.ReadWrite);
            try
            {
                await temizDb.ExecuteAsync("UPDATE IsletmeAyar SET OturumToken = '', PatronPinHash = ''");
                await temizDb.ExecuteAsync("DELETE FROM PersonelHesap");
            }
            catch { }
            finally
            {
                await temizDb.CloseAsync();
            }

            if (File.Exists(zipYolu)) File.Delete(zipYolu);

            using var archive = ZipFile.Open(zipYolu, ZipArchiveMode.Create);
            archive.CreateEntryFromFile(geciciDbYolu, "ekmekci.db", CompressionLevel.Optimal);

            return zipYolu;
        }
        finally
        {
            if (File.Exists(geciciDbYolu))
                File.Delete(geciciDbYolu);
        }
    }

    public async Task VeritabaniSikistirAsync()
    {
        await InitAsync();
        await _db!.ExecuteAsync("VACUUM;");
    }
    public async Task GunlukTahsilatKaydetVeyaGuncelleAsync(string tarihIso, int musteriId, decimal tutar, string odemeTipi, decimal kusuratSilinen = 0m)
    {
        await InitAsync();
        tutar = Math.Round(Math.Max(0m, tutar), 2, MidpointRounding.AwayFromZero);
        kusuratSilinen = Math.Clamp(Math.Round(kusuratSilinen, 2, MidpointRounding.AwayFromZero), 0m, 5m);

        var mevcut = await _db!.Table<Tahsilat>()
            .FirstOrDefaultAsync(x => x.Tarih == tarihIso && x.MusteriId == musteriId && x.OdemeTipi == odemeTipi);

        if (mevcut == null)
        {
            if (tutar > 0 || kusuratSilinen > 0)
            {
                await _db.InsertAsync(new Tahsilat
                {
                    Tarih = tarihIso,
                    MusteriId = musteriId,
                    Tutar = tutar,
                    KusuratSilinen = kusuratSilinen,
                    OdemeTipi = odemeTipi,
                    GuncellenmeTarihi = NowUtcVeEsitle()
                });
            }
        }
        else if (tutar <= 0 && kusuratSilinen <= 0)
        {
            await SyncSilinenKayitEkleAsync("tahsilat", mevcut.SyncId);
            await _db.DeleteAsync(mevcut);
        }
        else
        {
            mevcut.Tutar = tutar;
            mevcut.KusuratSilinen = kusuratSilinen;
            mevcut.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(mevcut);
        }
    }

    public async Task GunlukTahsilatNakitIbanKaydetAsync(string tarihIso, int musteriId, decimal nakitTutar, decimal ibanTutar, decimal kusuratSilinen = 0m)
    {
        await InitAsync();
        decimal nakitKusurat = nakitTutar > 0 || ibanTutar <= 0 ? kusuratSilinen : 0m;
        decimal ibanKusurat = nakitTutar <= 0 && ibanTutar > 0 ? kusuratSilinen : 0m;
        await GunlukTahsilatKaydetVeyaGuncelleAsync(tarihIso, musteriId, nakitTutar, "Nakit", nakitKusurat);
        await GunlukTahsilatKaydetVeyaGuncelleAsync(tarihIso, musteriId, ibanTutar, "IBAN", ibanKusurat);
    }

    public async Task<decimal> MusteriGuncelBorcGetirAsync(Musteri musteri, string tarihIso)
    {
        await InitAsync();
        var satislar = await _db!.QueryAsync<GunlukSatis>(
            "SELECT * FROM GunlukSatis WHERE MusteriId = ? AND Tarih <= ?",
            musteri.Id, tarihIso);

        var tahsilatlar = await _db.QueryAsync<Tahsilat>(
            "SELECT * FROM Tahsilat WHERE MusteriId = ? AND Tarih <= ?",
            musteri.Id, tarihIso);

        decimal toplamSatis = satislar.Sum(s => (s.VerilenAdet - s.IadeAdet) * s.BirimFiyat);
        decimal toplamCariDusum = tahsilatlar.Sum(t => t.CariDusum);

        return Math.Round(musteri.DevredenBorc + toplamSatis - toplamCariDusum, 2, MidpointRounding.AwayFromZero);
    }

    // --- RAPORLAMA SORGULARI ---
    public async Task<List<MusteriUrunAyar>> TumMusteriUrunAyarlariniGetirAsync()
    {
        await InitAsync();
        return await _db!.Table<MusteriUrunAyar>().ToListAsync();
    }

    public async Task<List<GunlukSatis>> GunlukSatislariTarihAraligindaGetirAsync(string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return TemizleSatis(await _db!.QueryAsync<GunlukSatis>(
            "SELECT * FROM GunlukSatis WHERE Tarih >= ? AND Tarih <= ?",
            baslangicIso, bitisIso));
    }

    public async Task<List<Tahsilat>> TahsilatlariTarihAraligindaGetirAsync(string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return TemizleTahsilat(await _db!.QueryAsync<Tahsilat>(
            "SELECT * FROM Tahsilat WHERE Tarih >= ? AND Tarih <= ?",
            baslangicIso, bitisIso));
    }

    public async Task<List<GunlukSatis>> TumSatislariTariheKadarGetirAsync(string tarihIso)
    {
        await InitAsync();
        return TemizleSatis(await _db!.QueryAsync<GunlukSatis>(
            "SELECT * FROM GunlukSatis WHERE Tarih <= ?",
            tarihIso));
    }

    public async Task<List<Tahsilat>> TumTahsilatlariTariheKadarGetirAsync(string tarihIso)
    {
        await InitAsync();
        return TemizleTahsilat(await _db!.QueryAsync<Tahsilat>(
            "SELECT * FROM Tahsilat WHERE Tarih <= ?",
            tarihIso));
    }

    public async Task<List<GunlukSatis>> MusteriAylikSatislariGetirAsync(int musteriId, string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return TemizleSatis(await _db!.QueryAsync<GunlukSatis>(
            "SELECT * FROM GunlukSatis WHERE MusteriId = ? AND Tarih >= ? AND Tarih <= ?",
            musteriId, baslangicIso, bitisIso));
    }

    public async Task<List<Tahsilat>> MusteriAylikTahsilatlariGetirAsync(int musteriId, string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return TemizleTahsilat(await _db!.QueryAsync<Tahsilat>(
            "SELECT * FROM Tahsilat WHERE MusteriId = ? AND Tarih >= ? AND Tarih <= ?",
            musteriId, baslangicIso, bitisIso));
    }

    public async Task<decimal> MusteriOncekiDevirBorcuGetirAsync(Musteri musteri, string baslangicIso)
    {
        await InitAsync();
        var satislar = await _db!.QueryAsync<GunlukSatis>(
            "SELECT * FROM GunlukSatis WHERE MusteriId = ? AND Tarih < ?",
            musteri.Id, baslangicIso);

        var tahsilatlar = await _db.QueryAsync<Tahsilat>(
            "SELECT * FROM Tahsilat WHERE MusteriId = ? AND Tarih < ?",
            musteri.Id, baslangicIso);

        decimal toplamSatis = satislar.Sum(s => (s.VerilenAdet - s.IadeAdet) * s.BirimFiyat);
        decimal toplamCariDusum = tahsilatlar.Sum(t => t.CariDusum);

        return Math.Round(musteri.DevredenBorc + toplamSatis - toplamCariDusum, 2, MidpointRounding.AwayFromZero);
    }

    // --- TARİHLİ FİYAT GEÇMİŞİ VE ZAM YÖNETİMİ (SERVİS & ANA KASA) ---
    public static decimal GecerliFiyatBul(
        IEnumerable<MusteriFiyatGecmisi> gecmis,
        int musteriId,
        int urunId,
        string tarihIso,
        decimal varsayilanFiyat)
    {
        var kayit = gecmis
            .Where(x => x.MusteriId == musteriId && x.UrunId == urunId && string.CompareOrdinal(x.BaslangicTarihi, tarihIso) <= 0)
            .OrderByDescending(x => x.BaslangicTarihi, StringComparer.Ordinal)
            .ThenByDescending(x => x.Id)
            .FirstOrDefault();

        return kayit != null ? kayit.Fiyat : varsayilanFiyat;
    }

    public static MusteriFiyatGecmisi? GelecekMusteriZamiBul(
        IEnumerable<MusteriFiyatGecmisi> gecmis,
        int musteriId,
        int urunId,
        string referansTarihIso)
    {
        return gecmis
            .Where(x => x.MusteriId == musteriId && x.UrunId == urunId && string.CompareOrdinal(x.BaslangicTarihi, referansTarihIso) > 0)
            .OrderBy(x => x.BaslangicTarihi, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    public static decimal TedarikciGecerliFiyatBul(
        IEnumerable<TedarikciFiyatGecmisi> gecmis,
        int tedarikciId,
        int kasaUrunId,
        string tarihIso,
        decimal varsayilanFiyat)
    {
        var kayit = gecmis
            .Where(x => x.TedarikciId == tedarikciId && x.KasaUrunId == kasaUrunId && string.CompareOrdinal(x.BaslangicTarihi, tarihIso) <= 0)
            .OrderByDescending(x => x.BaslangicTarihi, StringComparer.Ordinal)
            .ThenByDescending(x => x.Id)
            .FirstOrDefault();

        return kayit != null ? kayit.Fiyat : varsayilanFiyat;
    }

    public static TedarikciFiyatGecmisi? GelecekTedarikciZamiBul(
        IEnumerable<TedarikciFiyatGecmisi> gecmis,
        int tedarikciId,
        int kasaUrunId,
        string referansTarihIso)
    {
        return gecmis
            .Where(x => x.TedarikciId == tedarikciId && x.KasaUrunId == kasaUrunId && string.CompareOrdinal(x.BaslangicTarihi, referansTarihIso) > 0)
            .OrderBy(x => x.BaslangicTarihi, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    public async Task<List<MusteriFiyatGecmisi>> TumMusteriFiyatGecmisiniGetirAsync()
    {
        await InitAsync();
        return await _db!.Table<MusteriFiyatGecmisi>().ToListAsync();
    }

    public async Task<List<TedarikciFiyatGecmisi>> TumTedarikciFiyatGecmisiniGetirAsync()
    {
        await InitAsync();
        return await _db!.Table<TedarikciFiyatGecmisi>().ToListAsync();
    }

    /// <summary>
    /// Servis tarafında seçilen ürün ve başlangıç tarihinden itibaren her müşteri için girilen yeni fiyatı kaydeder.
    /// Başlangıç tarihinden önceki kayıtlar kesinlikle değişmez; başlangıç tarihi ve sonrasındaki kayıtlar güncellenir.
    /// </summary>
    public async Task<(int GuncellenenMusteri, int GuncellenenKayit)> MusteriTarihliZamUygulaAsync(
        int urunId,
        string baslangicTarihiIso,
        Dictionary<int, decimal> musteriYeniFiyatlar)
    {
        await InitAsync();
        string bugunIso = DateTime.Today.ToString("yyyy-MM-dd");
        int guncellenenMusteri = 0;
        int guncellenenKayit = 0;

        foreach (var (musteriId, hamFiyat) in musteriYeniFiyatlar)
        {
            if (hamFiyat <= 0) continue;
            decimal yeniFiyat = Math.Max(0, hamFiyat);

            var mevcutAyar = await _db!.Table<MusteriUrunAyar>()
                .FirstOrDefaultAsync(x => x.MusteriId == musteriId && x.UrunId == urunId);

            var gecmis = await _db.Table<MusteriFiyatGecmisi>()
                .Where(x => x.MusteriId == musteriId && x.UrunId == urunId)
                .ToListAsync();

            // Zam tarihinden önceki günlerin eski fiyatını korumak için taban kayıt oluştur
            bool oncekiKayitVar = gecmis.Any(x => string.CompareOrdinal(x.BaslangicTarihi, baslangicTarihiIso) < 0);
            if (!oncekiKayitVar && mevcutAyar != null && mevcutAyar.OzelFiyat > 0)
            {
                var taban = new MusteriFiyatGecmisi
                {
                    MusteriId = musteriId,
                    UrunId = urunId,
                    BaslangicTarihi = "0001-01-01",
                    Fiyat = mevcutAyar.OzelFiyat,
                    GuncellenmeTarihi = NowUtcVeEsitle()
                };
                await _db.InsertAsync(taban);
                gecmis.Add(taban);
            }

            // Seçilen tarih için fiyat kaydını ekle veya güncelle
            var ayniGun = gecmis.FirstOrDefault(x => x.BaslangicTarihi == baslangicTarihiIso);
            if (ayniGun != null)
            {
                ayniGun.Fiyat = yeniFiyat;
                ayniGun.GuncellenmeTarihi = NowUtcVeEsitle();
                await _db.UpdateAsync(ayniGun);
            }
            else
            {
                var yeniKayit = new MusteriFiyatGecmisi
                {
                    MusteriId = musteriId,
                    UrunId = urunId,
                    BaslangicTarihi = baslangicTarihiIso,
                    Fiyat = yeniFiyat,
                    GuncellenmeTarihi = NowUtcVeEsitle()
                };
                await _db.InsertAsync(yeniKayit);
                gecmis.Add(yeniKayit);
            }

            // Bugün itibarıyla geçerli fiyatı Müşteri-Ürün ayarına yansıt
            decimal bugunFiyati = GecerliFiyatBul(gecmis, musteriId, urunId, bugunIso, yeniFiyat);
            if (mevcutAyar != null)
            {
                mevcutAyar.OzelFiyat = bugunFiyati;
                mevcutAyar.AktifMi = true;
                mevcutAyar.GuncellenmeTarihi = NowUtcVeEsitle();
                await _db.UpdateAsync(mevcutAyar);
            }
            else
            {
                await _db.InsertAsync(new MusteriUrunAyar
                {
                    MusteriId = musteriId,
                    UrunId = urunId,
                    AktifMi = true,
                    IadeAlinirMi = false,
                    OzelFiyat = bugunFiyati,
                    GuncellenmeTarihi = NowUtcVeEsitle()
                });
            }

            // Başlangıç tarihi ve sonrasındaki (varsa bir sonraki zam tarihine kadar olan) mevcut satış kayıtlarını güncelle
            string? sonrakiZamTarihi = gecmis
                .Where(x => string.CompareOrdinal(x.BaslangicTarihi, baslangicTarihiIso) > 0)
                .OrderBy(x => x.BaslangicTarihi, StringComparer.Ordinal)
                .Select(x => x.BaslangicTarihi)
                .FirstOrDefault();

            List<GunlukSatis> etkilenecekSatislar = sonrakiZamTarihi == null
                ? await _db.QueryAsync<GunlukSatis>(
                    "SELECT * FROM GunlukSatis WHERE MusteriId = ? AND UrunId = ? AND Tarih >= ?",
                    musteriId, urunId, baslangicTarihiIso)
                : await _db.QueryAsync<GunlukSatis>(
                    "SELECT * FROM GunlukSatis WHERE MusteriId = ? AND UrunId = ? AND Tarih >= ? AND Tarih < ?",
                    musteriId, urunId, baslangicTarihiIso, sonrakiZamTarihi);

            foreach (var satis in etkilenecekSatislar)
            {
                if (satis.BirimFiyat != yeniFiyat)
                {
                    satis.BirimFiyat = yeniFiyat;
                    satis.GuncellenmeTarihi = NowUtcVeEsitle();
                    await _db.UpdateAsync(satis);
                    guncellenenKayit++;
                }
            }

            guncellenenMusteri++;
        }

        return (guncellenenMusteri, guncellenenKayit);
    }

    /// <summary>
    /// Ana Kasa gelen ürünler tarafında seçilen tedarikçi ve başlangıç tarihinden itibaren her ürün için girilen yeni alış fiyatını kaydeder.
    /// Başlangıç tarihinden önceki kayıtlar kesinlikle değişmez; başlangıç tarihi ve sonrasındaki kayıtlar güncellenir.
    /// </summary>
    public async Task<(int GuncellenenUrun, int GuncellenenKayit)> TedarikciTarihliZamUygulaAsync(
        int tedarikciId,
        string baslangicTarihiIso,
        Dictionary<int, decimal> urunYeniFiyatlar)
    {
        await InitAsync();
        string bugunIso = DateTime.Today.ToString("yyyy-MM-dd");
        int guncellenenUrun = 0;
        int guncellenenKayit = 0;

        foreach (var (kasaUrunId, hamFiyat) in urunYeniFiyatlar)
        {
            if (hamFiyat <= 0) continue;
            decimal yeniFiyat = Math.Max(0, hamFiyat);

            var mevcutAyar = await _db!.Table<TedarikciUrunAyar>()
                .FirstOrDefaultAsync(x => x.TedarikciId == tedarikciId && x.KasaUrunId == kasaUrunId);

            var gecmis = await _db.Table<TedarikciFiyatGecmisi>()
                .Where(x => x.TedarikciId == tedarikciId && x.KasaUrunId == kasaUrunId)
                .ToListAsync();

            bool oncekiKayitVar = gecmis.Any(x => string.CompareOrdinal(x.BaslangicTarihi, baslangicTarihiIso) < 0);
            if (!oncekiKayitVar && mevcutAyar != null && mevcutAyar.OzelFiyat > 0)
            {
                var taban = new TedarikciFiyatGecmisi
                {
                    TedarikciId = tedarikciId,
                    KasaUrunId = kasaUrunId,
                    BaslangicTarihi = "0001-01-01",
                    Fiyat = mevcutAyar.OzelFiyat,
                    GuncellenmeTarihi = NowUtcVeEsitle()
                };
                await _db.InsertAsync(taban);
                gecmis.Add(taban);
            }

            var ayniGun = gecmis.FirstOrDefault(x => x.BaslangicTarihi == baslangicTarihiIso);
            if (ayniGun != null)
            {
                ayniGun.Fiyat = yeniFiyat;
                ayniGun.GuncellenmeTarihi = NowUtcVeEsitle();
                await _db.UpdateAsync(ayniGun);
            }
            else
            {
                var yeniKayit = new TedarikciFiyatGecmisi
                {
                    TedarikciId = tedarikciId,
                    KasaUrunId = kasaUrunId,
                    BaslangicTarihi = baslangicTarihiIso,
                    Fiyat = yeniFiyat,
                    GuncellenmeTarihi = NowUtcVeEsitle()
                };
                await _db.InsertAsync(yeniKayit);
                gecmis.Add(yeniKayit);
            }

            decimal bugunFiyati = TedarikciGecerliFiyatBul(gecmis, tedarikciId, kasaUrunId, bugunIso, yeniFiyat);
            if (mevcutAyar != null)
            {
                mevcutAyar.OzelFiyat = bugunFiyati;
                mevcutAyar.AktifMi = true;
                mevcutAyar.GuncellenmeTarihi = NowUtcVeEsitle();
                await _db.UpdateAsync(mevcutAyar);
            }
            else
            {
                await _db.InsertAsync(new TedarikciUrunAyar
                {
                    TedarikciId = tedarikciId,
                    KasaUrunId = kasaUrunId,
                    AktifMi = true,
                    IadeAlinirMi = true,
                    OzelFiyat = bugunFiyati,
                    GuncellenmeTarihi = NowUtcVeEsitle()
                });
            }

            string? sonrakiZamTarihi = gecmis
                .Where(x => string.CompareOrdinal(x.BaslangicTarihi, baslangicTarihiIso) > 0)
                .OrderBy(x => x.BaslangicTarihi, StringComparer.Ordinal)
                .Select(x => x.BaslangicTarihi)
                .FirstOrDefault();

            List<GelenUrunKayit> etkilenecekKayitlar = sonrakiZamTarihi == null
                ? await _db.QueryAsync<GelenUrunKayit>(
                    "SELECT * FROM GelenUrunKayit WHERE TedarikciId = ? AND KasaUrunId = ? AND Tarih >= ?",
                    tedarikciId, kasaUrunId, baslangicTarihiIso)
                : await _db.QueryAsync<GelenUrunKayit>(
                    "SELECT * FROM GelenUrunKayit WHERE TedarikciId = ? AND KasaUrunId = ? AND Tarih >= ? AND Tarih < ?",
                    tedarikciId, kasaUrunId, baslangicTarihiIso, sonrakiZamTarihi);

            foreach (var kayit in etkilenecekKayitlar)
            {
                if (kayit.BirimFiyat != yeniFiyat)
                {
                    kayit.BirimFiyat = yeniFiyat;
                    kayit.GuncellenmeTarihi = NowUtcVeEsitle();
                    await _db.UpdateAsync(kayit);
                    guncellenenKayit++;
                }
            }

            guncellenenUrun++;
        }

        return (guncellenenUrun, guncellenenKayit);
    }

    public async Task<int> MusteriFiyatGecmisiSilAsync(int gecmisId)
    {
        await InitAsync();
        var silinecek = await _db!.FindAsync<MusteriFiyatGecmisi>(gecmisId);
        if (silinecek == null || silinecek.BaslangicTarihi == "0001-01-01") return 0;

        int musteriId = silinecek.MusteriId;
        int urunId = silinecek.UrunId;
        string tarihIso = silinecek.BaslangicTarihi;

        await SyncSilinenKayitEkleAsync("musteri_fiyat_gecmisi", silinecek.SyncId);
        await _db.DeleteAsync(silinecek);

        var kalanGecmis = await _db.Table<MusteriFiyatGecmisi>()
            .Where(x => x.MusteriId == musteriId && x.UrunId == urunId)
            .ToListAsync();

        var ayar = await _db.Table<MusteriUrunAyar>()
            .FirstOrDefaultAsync(x => x.MusteriId == musteriId && x.UrunId == urunId);

        string bugunIso = DateTime.Today.ToString("yyyy-MM-dd");
        decimal fallbackFiyat = ayar?.OzelFiyat ?? 0;
        decimal yeniBugunFiyat = GecerliFiyatBul(kalanGecmis, musteriId, urunId, bugunIso, fallbackFiyat);

        if (ayar != null && yeniBugunFiyat > 0)
        {
            ayar.OzelFiyat = yeniBugunFiyat;
            ayar.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(ayar);
        }

        // Silinen zam tarihinden bir sonraki zam tarihine kadar olan kayıtları bir önceki geçerli fiyata geri çek
        decimal oncekiGecerli = GecerliFiyatBul(kalanGecmis, musteriId, urunId, tarihIso, fallbackFiyat);
        string? sonrakiTarih = kalanGecmis
            .Where(x => string.CompareOrdinal(x.BaslangicTarihi, tarihIso) > 0)
            .OrderBy(x => x.BaslangicTarihi, StringComparer.Ordinal)
            .Select(x => x.BaslangicTarihi)
            .FirstOrDefault();

        List<GunlukSatis> etkilenecek = sonrakiTarih == null
            ? await _db.QueryAsync<GunlukSatis>(
                "SELECT * FROM GunlukSatis WHERE MusteriId = ? AND UrunId = ? AND Tarih >= ?",
                musteriId, urunId, tarihIso)
            : await _db.QueryAsync<GunlukSatis>(
                "SELECT * FROM GunlukSatis WHERE MusteriId = ? AND UrunId = ? AND Tarih >= ? AND Tarih < ?",
                musteriId, urunId, tarihIso, sonrakiTarih);

        int geriCekilen = 0;
        foreach (var s in etkilenecek)
        {
            if (s.BirimFiyat != oncekiGecerli && oncekiGecerli > 0)
            {
                s.BirimFiyat = oncekiGecerli;
                s.GuncellenmeTarihi = NowUtcVeEsitle();
                await _db.UpdateAsync(s);
                geriCekilen++;
            }
        }
        return geriCekilen;
    }

    public async Task<int> TedarikciFiyatGecmisiSilAsync(int gecmisId)
    {
        await InitAsync();
        var silinecek = await _db!.FindAsync<TedarikciFiyatGecmisi>(gecmisId);
        if (silinecek == null || silinecek.BaslangicTarihi == "0001-01-01") return 0;

        int tedarikciId = silinecek.TedarikciId;
        int kasaUrunId = silinecek.KasaUrunId;
        string tarihIso = silinecek.BaslangicTarihi;

        await SyncSilinenKayitEkleAsync("tedarikci_fiyat_gecmisi", silinecek.SyncId);
        await _db.DeleteAsync(silinecek);

        var kalanGecmis = await _db.Table<TedarikciFiyatGecmisi>()
            .Where(x => x.TedarikciId == tedarikciId && x.KasaUrunId == kasaUrunId)
            .ToListAsync();

        var ayar = await _db.Table<TedarikciUrunAyar>()
            .FirstOrDefaultAsync(x => x.TedarikciId == tedarikciId && x.KasaUrunId == kasaUrunId);

        string bugunIso = DateTime.Today.ToString("yyyy-MM-dd");
        decimal fallbackFiyat = ayar?.OzelFiyat ?? 0;
        decimal yeniBugunFiyat = TedarikciGecerliFiyatBul(kalanGecmis, tedarikciId, kasaUrunId, bugunIso, fallbackFiyat);

        if (ayar != null && yeniBugunFiyat > 0)
        {
            ayar.OzelFiyat = yeniBugunFiyat;
            ayar.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(ayar);
        }

        decimal oncekiGecerli = TedarikciGecerliFiyatBul(kalanGecmis, tedarikciId, kasaUrunId, tarihIso, fallbackFiyat);
        string? sonrakiTarih = kalanGecmis
            .Where(x => string.CompareOrdinal(x.BaslangicTarihi, tarihIso) > 0)
            .OrderBy(x => x.BaslangicTarihi, StringComparer.Ordinal)
            .Select(x => x.BaslangicTarihi)
            .FirstOrDefault();

        List<GelenUrunKayit> etkilenecek = sonrakiTarih == null
            ? await _db.QueryAsync<GelenUrunKayit>(
                "SELECT * FROM GelenUrunKayit WHERE TedarikciId = ? AND KasaUrunId = ? AND Tarih >= ?",
                tedarikciId, kasaUrunId, tarihIso)
            : await _db.QueryAsync<GelenUrunKayit>(
                "SELECT * FROM GelenUrunKayit WHERE TedarikciId = ? AND KasaUrunId = ? AND Tarih >= ? AND Tarih < ?",
                tedarikciId, kasaUrunId, tarihIso, sonrakiTarih);

        int geriCekilen = 0;
        foreach (var k in etkilenecek)
        {
            if (k.BirimFiyat != oncekiGecerli && oncekiGecerli > 0)
            {
                k.BirimFiyat = oncekiGecerli;
                k.GuncellenmeTarihi = NowUtcVeEsitle();
                await _db.UpdateAsync(k);
                geriCekilen++;
            }
        }
        return geriCekilen;
    }

    // --- VERİTABANI İSTATİSTİK & GERİ YÜKLEME ---
    public async Task<(long BoyutByte, int AktifMusteri, int AktifUrun, int SatisKaydi, int TahsilatKaydi, int AktifTedarikci, int AktifKasaUrun, int GelenKaydi, int KasaIslemKaydi)> VeritabaniBilgiGetirAsync()
    {
        await InitAsync();
        long boyut = File.Exists(DbPath) ? new FileInfo(DbPath).Length : 0;
        int musteri = await _db!.Table<Musteri>().Where(x => x.AktifMi).CountAsync();
        int urun = await _db.Table<Urun>().Where(x => x.AktifMi).CountAsync();
        int satis = await _db.Table<GunlukSatis>().CountAsync();
        int tahsilat = await _db.Table<Tahsilat>().CountAsync();
        int tedarikci = await _db.Table<Tedarikci>().Where(x => x.AktifMi).CountAsync();
        int kasaUrun = await _db.Table<KasaUrun>().Where(x => x.AktifMi).CountAsync();
        int gelen = await _db.Table<GelenUrunKayit>().CountAsync();
        int kasaIslem = await _db.Table<GiderKaydi>().CountAsync()
                      + await _db.Table<CalisanOdeme>().CountAsync()
                      + await _db.Table<TedarikciOdeme>().CountAsync()
                      + await _db.Table<GunlukKasaGelir>().CountAsync();
        return (boyut, musteri, urun, satis, tahsilat, tedarikci, kasaUrun, gelen, kasaIslem);
    }

    public async Task YedekGeriYukleAsync(string kaynakYolu)
    {
        if (!File.Exists(kaynakYolu))
            throw new FileNotFoundException("Seçilen yedek dosyası bulunamadı.");

        string geciciDbYolu = Path.Combine(FileSystem.CacheDirectory, $"restore_{Guid.NewGuid():N}.db");
        string guvenlikYedekYolu = DbPath + ".bak";

        try
        {
            if (kaynakYolu.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = ZipFile.OpenRead(kaynakYolu);
                var dbEntry = archive.Entries.FirstOrDefault(e =>
                    e.Name.Equals("ekmekci.db", StringComparison.OrdinalIgnoreCase) ||
                    e.Name.EndsWith(".db", StringComparison.OrdinalIgnoreCase));

                if (dbEntry == null)
                    throw new InvalidOperationException("ZIP arşivi içinde geçerli bir .db dosyası bulunamadı.");
                if (dbEntry.Length > 250L * 1024 * 1024)
                    throw new InvalidOperationException("Yedek dosyası boyutu güvenlik sınırını (250 MB) aşıyor.");

                dbEntry.ExtractToFile(geciciDbYolu, overwrite: true);
            }
            else
            {
                if (new FileInfo(kaynakYolu).Length > 250L * 1024 * 1024)
                    throw new InvalidOperationException("Yedek dosyası boyutu güvenlik sınırını (250 MB) aşıyor.");
                File.Copy(kaynakYolu, geciciDbYolu, overwrite: true);
            }

            // SQLite dosya başlığını doğrula ("SQLite format 3\0")
            byte[] header = new byte[16];
            using (var fs = File.OpenRead(geciciDbYolu))
            {
                int okunan = await fs.ReadAsync(header, 0, header.Length);
                string imza = System.Text.Encoding.ASCII.GetString(header, 0, okunan);
                if (okunan < 16 || !imza.StartsWith("SQLite format 3"))
                    throw new InvalidOperationException("Seçilen dosya geçerli bir SQLite veritabanı değil.");
            }

            // Canlı veritabanına dokunmadan önce geçici DB'de bütünlük kontrolü yap
            var dogrulamaDb = new SQLiteAsyncConnection(geciciDbYolu, SQLiteOpenFlags.ReadOnly);
            try
            {
                string checkSonuc = await dogrulamaDb.ExecuteScalarAsync<string>("PRAGMA quick_check;");
                if (!string.Equals(checkSonuc, "ok", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Yedek veritabanı bozuk (bütünlük kontrolü: {checkSonuc}).");
            }
            finally
            {
                await dogrulamaDb.CloseAsync();
            }

            // Mevcut cihazın aktif oturum ve Supabase ayarlarını koru (yedekteki boş/farklı oturum aktif oturumu ezmesin)
            IsletmeAyar? mevcutOturum = null;
            if (_db != null)
            {
                try { mevcutOturum = await _db.FindAsync<IsletmeAyar>(1); } catch { }
                await _db.CloseAsync();
                _db = null;
            }

            if (File.Exists(DbPath))
                File.Copy(DbPath, guvenlikYedekYolu, overwrite: true);

            try
            {
                if (File.Exists(DbPath + "-wal")) File.Delete(DbPath + "-wal");
                if (File.Exists(DbPath + "-shm")) File.Delete(DbPath + "-shm");

                File.Copy(geciciDbYolu, DbPath, overwrite: true);
                await InitAsync();

                if (mevcutOturum != null && !string.IsNullOrWhiteSpace(mevcutOturum.IsletmeId))
                {
                    await IsletmeAyarKaydetAsync(mevcutOturum);
                }

                if (File.Exists(guvenlikYedekYolu))
                    File.Delete(guvenlikYedekYolu);
            }
            catch
            {
                if (File.Exists(guvenlikYedekYolu))
                {
                    File.Copy(guvenlikYedekYolu, DbPath, overwrite: true);
                    File.Delete(guvenlikYedekYolu);
                }
                await InitAsync();
                throw;
            }
        }
        finally
        {
            if (File.Exists(geciciDbYolu))
                File.Delete(geciciDbYolu);
        }
    }

    // =========================================================================
    // ANA KASA — TEZGAH GELİRİ
    // =========================================================================
    public async Task<GunlukKasaGelir?> GunlukKasaGelirGetirAsync(string tarihIso)
    {
        await InitAsync();
        return await _db!.Table<GunlukKasaGelir>().FirstOrDefaultAsync(x => x.Tarih == tarihIso);
    }

    public async Task GunlukKasaGelirKaydetAsync(string tarihIso, decimal nakit, decimal pos, decimal iban, string not = "")
    {
        await InitAsync();
        var mevcut = await _db!.Table<GunlukKasaGelir>().FirstOrDefaultAsync(x => x.Tarih == tarihIso);
        if (mevcut == null)
        {
            await _db.InsertAsync(new GunlukKasaGelir
            {
                Tarih = tarihIso,
                TezgahNakit = nakit,
                TezgahPos = pos,
                TezgahIban = iban,
                Not = not,
                GuncellenmeTarihi = NowUtcVeEsitle()
            });
        }
        else
        {
            mevcut.TezgahNakit = nakit;
            mevcut.TezgahPos = pos;
            mevcut.TezgahIban = iban;
            mevcut.Not = not;
            mevcut.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(mevcut);
        }
    }

    public async Task<List<GunlukKasaGelir>> KasaGelirleriAralikGetirAsync(string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return await _db!.QueryAsync<GunlukKasaGelir>(
            "SELECT * FROM GunlukKasaGelir WHERE Tarih >= ? AND Tarih <= ?",
            baslangicIso, bitisIso);
    }

    public async Task<List<GunlukKasaGelir>> TumKasaGelirleriTariheKadarGetirAsync(string tarihIso)
    {
        await InitAsync();
        return await _db!.QueryAsync<GunlukKasaGelir>(
            "SELECT * FROM GunlukKasaGelir WHERE Tarih <= ?",
            tarihIso);
    }

    // =========================================================================
    // ANA KASA — KASA ÜRÜN ÇEŞİTLERİ & KASA ÜRÜNLERİ
    // =========================================================================
    public async Task<List<KasaUrunCesidi>> KasaUrunCesitleriniGetirAsync()
    {
        await InitAsync();
        return await _db!.Table<KasaUrunCesidi>().Where(x => x.AktifMi).ToListAsync();
    }

    public async Task<KasaUrunCesidi?> KasaUrunCesidiAdlaGetirAsync(string ad)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<KasaUrunCesidi>().ToListAsync();
        return tumu.FirstOrDefault(x => TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    public async Task KasaUrunCesidiKaydetAsync(KasaUrunCesidi cesit)
    {
        await InitAsync();
        cesit.GuncellenmeTarihi = NowUtcVeEsitle();
        if (cesit.Id == 0) await _db!.InsertAsync(cesit);
        else await _db!.UpdateAsync(cesit);
    }

    public async Task KasaUrunCesidiPasifeAlAsync(int id)
    {
        await InitAsync();
        var item = await _db!.FindAsync<KasaUrunCesidi>(id);
        if (item != null)
        {
            item.AktifMi = false;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task<List<KasaUrun>> KasaUrunleriniGetirAsync(bool sadeceAktif = true)
    {
        await InitAsync();
        var q = _db!.Table<KasaUrun>();
        var liste = sadeceAktif ? await q.Where(x => x.AktifMi).ToListAsync() : await q.ToListAsync();
        return liste.OrderByDescending(x => x.AktifMi).ThenBy(x => x.Id).ToList();
    }

    public async Task<KasaUrun?> KasaUrunAdlaGetirAsync(string ad, int haricId = 0)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<KasaUrun>().ToListAsync();
        return tumu.FirstOrDefault(x => x.Id != haricId && TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    public async Task KasaUrunKaydetAsync(KasaUrun urun)
    {
        await InitAsync();
        urun.GuncellenmeTarihi = NowUtcVeEsitle();
        if (urun.Id == 0) await _db!.InsertAsync(urun);
        else await _db!.UpdateAsync(urun);
    }

    public async Task KasaUrunAktiflikAyarlaAsync(int id, bool aktifMi)
    {
        await InitAsync();
        var item = await _db!.FindAsync<KasaUrun>(id);
        if (item != null)
        {
            item.AktifMi = aktifMi;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    // --- TEDARİKÇİ ÜRÜN AYARLARI (SERVİS MÜŞTERİ AYARI MANTIĞI) ---
    public async Task<List<TedarikciUrunAyar>> TedarikciUrunAyarlariniGetirAsync(int tedarikciId)
    {
        await InitAsync();
        return await _db!.Table<TedarikciUrunAyar>().Where(x => x.TedarikciId == tedarikciId).ToListAsync();
    }

    public async Task<List<TedarikciUrunAyar>> TumTedarikciUrunAyarlariniGetirAsync()
    {
        await InitAsync();
        return await _db!.Table<TedarikciUrunAyar>().ToListAsync();
    }

    public async Task TedarikciUrunAyarlariniKaydetAsync(int tedarikciId, List<TedarikciUrunAyar> ayarlar)
    {
        await InitAsync();
        string bugunIso = DateTime.Today.ToString("yyyy-MM-dd");
        var mevcutGecmis = await _db!.Table<TedarikciFiyatGecmisi>()
            .Where(x => x.TedarikciId == tedarikciId)
            .ToListAsync();

        var eskiler = await _db.Table<TedarikciUrunAyar>().Where(x => x.TedarikciId == tedarikciId).ToListAsync();
        var eskiSyncByUrun = eskiler.ToDictionary(x => x.KasaUrunId, x => x.SyncId);
        foreach (var eski in eskiler)
            await _db.DeleteAsync(eski);

        foreach (var ayar in ayarlar)
        {
            ayar.Id = 0;
            ayar.TedarikciId = tedarikciId;
            ayar.SyncId = eskiSyncByUrun.TryGetValue(ayar.KasaUrunId, out var sid) && !string.IsNullOrWhiteSpace(sid)
                ? sid
                : Guid.NewGuid().ToString("N");
            ayar.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.InsertAsync(ayar);

            if (ayar.AktifMi && ayar.OzelFiyat > 0)
            {
                var urunGecmisi = mevcutGecmis.Where(x => x.KasaUrunId == ayar.KasaUrunId).ToList();
                if (urunGecmisi.Count > 0)
                {
                    decimal mevcutGecerli = TedarikciGecerliFiyatBul(urunGecmisi, tedarikciId, ayar.KasaUrunId, bugunIso, ayar.OzelFiyat);
                    if (mevcutGecerli != ayar.OzelFiyat)
                    {
                        var bugunKayit = urunGecmisi.FirstOrDefault(x => x.BaslangicTarihi == bugunIso);
                        if (bugunKayit != null)
                        {
                            bugunKayit.Fiyat = ayar.OzelFiyat;
                            bugunKayit.GuncellenmeTarihi = NowUtcVeEsitle();
                            await _db.UpdateAsync(bugunKayit);
                        }
                        else
                        {
                            await _db.InsertAsync(new TedarikciFiyatGecmisi
                            {
                                TedarikciId = tedarikciId,
                                KasaUrunId = ayar.KasaUrunId,
                                BaslangicTarihi = bugunIso,
                                Fiyat = ayar.OzelFiyat,
                                GuncellenmeTarihi = NowUtcVeEsitle()
                            });
                        }
                    }
                }

                // Bugünkü gelen ürün kayıtlarının veya 0 ₺ donmuş kayıtların alış fiyatını otomatik güncelle
                var guncellenecekKayitlar = await _db.QueryAsync<GelenUrunKayit>(
                    "SELECT * FROM GelenUrunKayit WHERE TedarikciId = ? AND KasaUrunId = ? AND (Tarih = ? OR BirimFiyat <= 0)",
                    tedarikciId, ayar.KasaUrunId, bugunIso);
                foreach (var kayit in guncellenecekKayitlar)
                {
                    if (kayit.BirimFiyat != ayar.OzelFiyat)
                    {
                        kayit.BirimFiyat = ayar.OzelFiyat;
                        kayit.GuncellenmeTarihi = NowUtcVeEsitle();
                        await _db.UpdateAsync(kayit);
                    }
                }
            }
        }
    }

    // =========================================================================
    // ANA KASA — TEDARİKÇİLER & GELEN ÜRÜNLER
    // =========================================================================
    public async Task<List<Tedarikci>> TedarikcileriGetirAsync(bool sadeceAktif = true)
    {
        await InitAsync();
        var q = _db!.Table<Tedarikci>();
        var liste = sadeceAktif ? await q.Where(x => x.AktifMi).ToListAsync() : await q.ToListAsync();
        return liste.OrderByDescending(x => x.AktifMi).ThenBy(x => x.SiraNo).ThenBy(x => x.Id).ToList();
    }

    public async Task<Tedarikci?> TedarikciAdlaGetirAsync(string ad, int haricId = 0)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<Tedarikci>().ToListAsync();
        return tumu.FirstOrDefault(x => x.Id != haricId && TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    public async Task<int> TedarikciKaydetAsync(Tedarikci tedarikci)
    {
        await InitAsync();
        tedarikci.GuncellenmeTarihi = NowUtcVeEsitle();
        if (tedarikci.Id == 0)
        {
            var mevcutlar = await _db!.Table<Tedarikci>().ToListAsync();
            tedarikci.SiraNo = mevcutlar.Count > 0 ? mevcutlar.Max(x => x.SiraNo) + 1 : 1;
            await _db.InsertAsync(tedarikci);
        }
        else
        {
            await _db!.UpdateAsync(tedarikci);
        }
        return tedarikci.Id;
    }

    public async Task TedarikciAktiflikAyarlaAsync(int id, bool aktifMi)
    {
        await InitAsync();
        var item = await _db!.FindAsync<Tedarikci>(id);
        if (item != null)
        {
            item.AktifMi = aktifMi;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task<List<TedarikciUrun>> TedarikciUrunleriniGetirAsync(int tedarikciId, bool sadeceAktif = true)
    {
        await InitAsync();
        var q = _db!.Table<TedarikciUrun>().Where(x => x.TedarikciId == tedarikciId);
        var liste = sadeceAktif ? await q.Where(x => x.AktifMi).ToListAsync() : await q.ToListAsync();
        return liste.OrderByDescending(x => x.AktifMi).ThenBy(x => x.Id).ToList();
    }

    public async Task<List<TedarikciUrun>> TumTedarikciUrunleriniGetirAsync(bool sadeceAktif = false)
    {
        await InitAsync();
        var q = _db!.Table<TedarikciUrun>();
        return sadeceAktif ? await q.Where(x => x.AktifMi).ToListAsync() : await q.ToListAsync();
    }

    public async Task<TedarikciUrun?> TedarikciUrunAdlaGetirAsync(int tedarikciId, string ad, int haricId = 0)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<TedarikciUrun>().Where(x => x.TedarikciId == tedarikciId).ToListAsync();
        return tumu.FirstOrDefault(x => x.Id != haricId && TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    public async Task TedarikciUrunKaydetAsync(TedarikciUrun urun)
    {
        await InitAsync();
        urun.GuncellenmeTarihi = NowUtcVeEsitle();
        if (urun.Id == 0) await _db!.InsertAsync(urun);
        else await _db!.UpdateAsync(urun);
    }

    public async Task TedarikciUrunAktiflikAyarlaAsync(int id, bool aktifMi)
    {
        await InitAsync();
        var item = await _db!.FindAsync<TedarikciUrun>(id);
        if (item != null)
        {
            item.AktifMi = aktifMi;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task<List<GelenUrunKayit>> GunlukGelenUrunleriGetirAsync(string tarihIso)
    {
        await InitAsync();
        return TemizleGelen(await _db!.Table<GelenUrunKayit>().Where(x => x.Tarih == tarihIso).ToListAsync());
    }

    public async Task<List<GelenUrunKayit>> GelenUrunlerAralikGetirAsync(string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return TemizleGelen(await _db!.QueryAsync<GelenUrunKayit>(
            "SELECT * FROM GelenUrunKayit WHERE Tarih >= ? AND Tarih <= ?",
            baslangicIso, bitisIso));
    }

    public async Task<List<GelenUrunKayit>> TumGelenUrunlerTariheKadarGetirAsync(string tarihIso)
    {
        await InitAsync();
        return TemizleGelen(await _db!.QueryAsync<GelenUrunKayit>(
            "SELECT * FROM GelenUrunKayit WHERE Tarih <= ?",
            tarihIso));
    }

    public async Task<decimal> TedarikciOncekiDevirBorcuGetirAsync(Tedarikci tedarikci, string baslangicIso)
    {
        await InitAsync();
        var gelenler = await _db!.QueryAsync<GelenUrunKayit>(
            "SELECT * FROM GelenUrunKayit WHERE TedarikciId = ? AND Tarih < ?",
            tedarikci.Id, baslangicIso);

        var odemeler = await _db.QueryAsync<TedarikciOdeme>(
            "SELECT * FROM TedarikciOdeme WHERE TedarikciId = ? AND Tarih < ?",
            tedarikci.Id, baslangicIso);

        decimal toplamAlim = gelenler.Sum(g => (g.GelenAdet - g.IadeAdet) * g.BirimFiyat);
        decimal toplamOdeme = odemeler.Sum(o => o.CariDusum);
        return Math.Round(tedarikci.DevredenBorc + toplamAlim - toplamOdeme, 2, MidpointRounding.AwayFromZero);
    }

    public async Task GelenUrunKaydetAsync(GelenUrunKayit kayit)
    {
        await InitAsync();
        kayit.GelenAdet = Math.Max(0, kayit.GelenAdet);
        kayit.IadeAdet = Math.Max(0, kayit.IadeAdet);
        kayit.BirimFiyat = Math.Max(0m, R2(kayit.BirimFiyat));
        kayit.GuncellenmeTarihi = NowUtcVeEsitle();
        GelenUrunKayit? mevcut;
        if (kayit.KasaUrunId > 0)
        {
            mevcut = await _db!.Table<GelenUrunKayit>()
                .FirstOrDefaultAsync(x => x.Tarih == kayit.Tarih && x.TedarikciId == kayit.TedarikciId && x.KasaUrunId == kayit.KasaUrunId);
        }
        else
        {
            mevcut = await _db!.Table<GelenUrunKayit>()
                .FirstOrDefaultAsync(x => x.Tarih == kayit.Tarih && x.TedarikciId == kayit.TedarikciId && x.TedarikciUrunId == kayit.TedarikciUrunId);
        }

        if (kayit.GelenAdet <= 0 && kayit.IadeAdet <= 0)
        {
            if (mevcut != null)
            {
                await SyncSilinenKayitEkleAsync("gelen_urun_kayit", mevcut.SyncId);
                await _db.DeleteAsync(mevcut);
            }
            return;
        }

        if (mevcut == null)
        {
            if (string.IsNullOrWhiteSpace(kayit.SyncId))
                kayit.SyncId = Guid.NewGuid().ToString("N");
            await _db.InsertAsync(kayit);
        }
        else
        {
            kayit.Id = mevcut.Id;
            kayit.SyncId = string.IsNullOrWhiteSpace(mevcut.SyncId) ? Guid.NewGuid().ToString("N") : mevcut.SyncId;
            await _db.UpdateAsync(kayit);
        }
    }

    public async Task<List<TedarikciOdeme>> GunlukTedarikciOdemeleriGetirAsync(string tarihIso)
    {
        await InitAsync();
        return TemizleTedOdeme(await _db!.Table<TedarikciOdeme>().Where(x => x.Tarih == tarihIso).ToListAsync());
    }

    public async Task<List<TedarikciOdeme>> TedarikciOdemeleriAralikGetirAsync(string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return TemizleTedOdeme(await _db!.QueryAsync<TedarikciOdeme>(
            "SELECT * FROM TedarikciOdeme WHERE Tarih >= ? AND Tarih <= ?",
            baslangicIso, bitisIso));
    }

    public async Task<List<TedarikciOdeme>> TumTedarikciOdemeleriTariheKadarGetirAsync(string tarihIso)
    {
        await InitAsync();
        return TemizleTedOdeme(await _db!.QueryAsync<TedarikciOdeme>(
            "SELECT * FROM TedarikciOdeme WHERE Tarih <= ?",
            tarihIso));
    }

    public async Task TedarikciOdemeNakitIbanKaydetAsync(string tarihIso, int tedarikciId, decimal nakitTutar, decimal ibanTutar, decimal kusuratSilinen = 0m)
    {
        await InitAsync();
        decimal nakitKusurat = nakitTutar > 0 || ibanTutar <= 0 ? kusuratSilinen : 0m;
        decimal ibanKusurat = nakitTutar <= 0 && ibanTutar > 0 ? kusuratSilinen : 0m;
        await TedarikciOdemeKaydetVeyaGuncelleAsync(tarihIso, tedarikciId, nakitTutar, "Nakit", nakitKusurat);
        await TedarikciOdemeKaydetVeyaGuncelleAsync(tarihIso, tedarikciId, ibanTutar, "IBAN", ibanKusurat);
    }

    public async Task TedarikciOdemeKaydetVeyaGuncelleAsync(string tarihIso, int tedarikciId, decimal tutar, string odemeTipi, decimal kusuratSilinen = 0m)
    {
        await InitAsync();
        tutar = Math.Round(Math.Max(0m, tutar), 2, MidpointRounding.AwayFromZero);
        kusuratSilinen = Math.Clamp(Math.Round(kusuratSilinen, 2, MidpointRounding.AwayFromZero), 0m, 5m);

        var mevcut = await _db!.Table<TedarikciOdeme>()
            .FirstOrDefaultAsync(x => x.Tarih == tarihIso && x.TedarikciId == tedarikciId && x.OdemeTipi == odemeTipi);

        if (mevcut == null)
        {
            if (tutar > 0 || kusuratSilinen > 0)
            {
                await _db.InsertAsync(new TedarikciOdeme
                {
                    Tarih = tarihIso,
                    TedarikciId = tedarikciId,
                    Tutar = tutar,
                    KusuratSilinen = kusuratSilinen,
                    OdemeTipi = odemeTipi,
                    GuncellenmeTarihi = NowUtcVeEsitle()
                });
            }
        }
        else
        {
            if (tutar <= 0 && kusuratSilinen <= 0)
            {
                await SyncSilinenKayitEkleAsync("tedarikci_odeme", mevcut.SyncId);
                await _db.DeleteAsync(mevcut);
            }
            else
            {
                mevcut.Tutar = tutar;
                mevcut.KusuratSilinen = kusuratSilinen;
                mevcut.GuncellenmeTarihi = NowUtcVeEsitle();
                await _db.UpdateAsync(mevcut);
            }
        }
    }

    // =========================================================================
    // ANA KASA — ÇALIŞANLAR & ÖDENEN GÜNLER / AVANSLAR
    // =========================================================================
    public async Task<List<Calisan>> CalisanlariGetirAsync(bool sadeceAktif = true)
    {
        await InitAsync();
        var q = _db!.Table<Calisan>();
        var liste = sadeceAktif ? await q.Where(x => x.AktifMi).ToListAsync() : await q.ToListAsync();
        return liste.OrderByDescending(x => x.AktifMi).ThenBy(x => x.Ad).ToList();
    }

    public async Task<Calisan?> CalisanAdlaGetirAsync(string ad, int haricId = 0)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<Calisan>().ToListAsync();
        return tumu.FirstOrDefault(x => x.Id != haricId && TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    public async Task CalisanKaydetAsync(Calisan calisan)
    {
        await InitAsync();
        calisan.GuncellenmeTarihi = NowUtcVeEsitle();
        if (calisan.Id == 0) await _db!.InsertAsync(calisan);
        else await _db!.UpdateAsync(calisan);
    }

    public async Task CalisanAktiflikAyarlaAsync(int id, bool aktifMi)
    {
        await InitAsync();
        var item = await _db!.FindAsync<Calisan>(id);
        if (item != null)
        {
            item.AktifMi = aktifMi;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task<List<CalisanOdeme>> GunlukCalisanOdemeleriGetirAsync(string tarihIso)
    {
        await InitAsync();
        return await _db!.Table<CalisanOdeme>().Where(x => x.Tarih == tarihIso).ToListAsync();
    }

    public async Task<List<CalisanOdeme>> CalisanOdemeleriAralikGetirAsync(string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return await _db!.QueryAsync<CalisanOdeme>(
            "SELECT * FROM CalisanOdeme WHERE Tarih >= ? AND Tarih <= ? ORDER BY Tarih DESC, Id DESC",
            baslangicIso, bitisIso);
    }

    public async Task<List<CalisanOdeme>> CalisanKisiOdemeleriGetirAsync(int calisanId, string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return await _db!.QueryAsync<CalisanOdeme>(
            "SELECT * FROM CalisanOdeme WHERE CalisanId = ? AND Tarih >= ? AND Tarih <= ? ORDER BY Tarih DESC, Id DESC",
            calisanId, baslangicIso, bitisIso);
    }

    public async Task<List<CalisanOdeme>> TumCalisanOdemeleriTariheKadarGetirAsync(string tarihIso)
    {
        await InitAsync();
        return await _db!.QueryAsync<CalisanOdeme>(
            "SELECT * FROM CalisanOdeme WHERE Tarih <= ?",
            tarihIso);
    }

    public async Task CalisanOdemeKaydetAsync(CalisanOdeme odeme)
    {
        await InitAsync();
        odeme.GuncellenmeTarihi = NowUtcVeEsitle();
        if (odeme.Id == 0) await _db!.InsertAsync(odeme);
        else await _db!.UpdateAsync(odeme);
    }

    public async Task CalisanOdemeSilAsync(int id)
    {
        await InitAsync();
        var item = await _db!.FindAsync<CalisanOdeme>(id);
        if (item != null)
        {
            await SyncSilinenKayitEkleAsync("calisan_odeme", item.SyncId);
            await _db.DeleteAsync(item);
        }
    }

    // =========================================================================
    // ANA KASA — DİNAMİK GİDER KATEGORİLERİ & GİDER KAYITLARI (KATEGORİLİ + GEÇİCİ)
    // =========================================================================
    public async Task<List<GiderKategorisi>> GiderKategorileriniGetirAsync(bool sadeceAktif = true)
    {
        await InitAsync();
        var q = _db!.Table<GiderKategorisi>();
        var liste = sadeceAktif ? await q.Where(x => x.AktifMi).ToListAsync() : await q.ToListAsync();
        return liste.OrderByDescending(x => x.AktifMi).ThenBy(x => x.Ad).ToList();
    }

    public async Task<GiderKategorisi?> GiderKategorisiAdlaGetirAsync(string ad)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<GiderKategorisi>().ToListAsync();
        return tumu.FirstOrDefault(x => TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    public async Task GiderKategorisiKaydetAsync(GiderKategorisi kat)
    {
        await InitAsync();
        kat.GuncellenmeTarihi = NowUtcVeEsitle();
        if (kat.Id == 0) await _db!.InsertAsync(kat);
        else await _db!.UpdateAsync(kat);
    }

    public async Task GiderKategorisiPasifeAlAsync(int id)
    {
        await InitAsync();
        var item = await _db!.FindAsync<GiderKategorisi>(id);
        if (item != null)
        {
            item.AktifMi = false;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task<List<GiderKaydi>> GunlukGiderleriGetirAsync(string tarihIso)
    {
        await InitAsync();
        var liste = await _db!.Table<GiderKaydi>().Where(x => x.Tarih == tarihIso).ToListAsync();
        return liste.OrderByDescending(x => x.Id).ToList();
    }

    public async Task<List<GiderKaydi>> GiderlerAralikGetirAsync(string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return await _db!.QueryAsync<GiderKaydi>(
            "SELECT * FROM GiderKaydi WHERE Tarih >= ? AND Tarih <= ? ORDER BY Tarih DESC, Id DESC",
            baslangicIso, bitisIso);
    }

    public async Task<List<GiderKaydi>> TumGiderlerTariheKadarGetirAsync(string tarihIso)
    {
        await InitAsync();
        return await _db!.QueryAsync<GiderKaydi>(
            "SELECT * FROM GiderKaydi WHERE Tarih <= ?",
            tarihIso);
    }

    public async Task GiderKaydiKaydetAsync(GiderKaydi gider)
    {
        await InitAsync();
        gider.GuncellenmeTarihi = NowUtcVeEsitle();
        if (gider.Id == 0) await _db!.InsertAsync(gider);
        else await _db!.UpdateAsync(gider);
    }

    public async Task GiderKaydiSilAsync(int id)
    {
        await InitAsync();
        var item = await _db!.FindAsync<GiderKaydi>(id);
        if (item != null)
        {
            await SyncSilinenKayitEkleAsync("gider_kaydi", item.SyncId);
            await _db.DeleteAsync(item);
        }
    }

    // =========================================================================
    // ANA KASA — VERESİYE DEFTERİ (GELİR/GİDERE EKLENMEZ)
    // =========================================================================
    public async Task<List<VeresiyeKisi>> VeresiyeKisileriniGetirAsync(bool sadeceAktif = true)
    {
        await InitAsync();
        var q = _db!.Table<VeresiyeKisi>();
        var liste = sadeceAktif ? await q.Where(x => x.AktifMi).ToListAsync() : await q.ToListAsync();
        return liste.OrderByDescending(x => x.AktifMi).ThenBy(x => x.Ad, TrIgnoreCase).ToList();
    }

    public async Task<VeresiyeKisi?> VeresiyeKisiAdlaGetirAsync(string ad, int haricId = 0)
    {
        await InitAsync();
        string hedef = ad.Trim();
        var tumu = await _db!.Table<VeresiyeKisi>().ToListAsync();
        return tumu.FirstOrDefault(x => x.Id != haricId && TrIgnoreCase.Equals(x.Ad.Trim(), hedef));
    }

    public async Task<int> VeresiyeKisiKaydetAsync(VeresiyeKisi kisi)
    {
        await InitAsync();
        kisi.GuncellenmeTarihi = NowUtcVeEsitle();
        if (kisi.Id == 0)
        {
            if (string.IsNullOrWhiteSpace(kisi.SyncId))
                kisi.SyncId = Guid.NewGuid().ToString("N");
            await _db!.InsertAsync(kisi);
        }
        else
        {
            await _db!.UpdateAsync(kisi);
        }
        return kisi.Id;
    }

    public async Task VeresiyeKisiAktiflikAyarlaAsync(int id, bool aktifMi)
    {
        await InitAsync();
        var item = await _db!.FindAsync<VeresiyeKisi>(id);
        if (item != null)
        {
            item.AktifMi = aktifMi;
            item.GuncellenmeTarihi = NowUtcVeEsitle();
            await _db.UpdateAsync(item);
        }
    }

    public async Task<List<VeresiyeHareket>> GunlukVeresiyeHareketleriGetirAsync(string tarihIso)
    {
        await InitAsync();
        var liste = await _db!.Table<VeresiyeHareket>().Where(x => x.Tarih == tarihIso).ToListAsync();
        return liste.OrderByDescending(x => x.Id).ToList();
    }

    public async Task<List<VeresiyeHareket>> VeresiyeHareketleriAralikGetirAsync(string baslangicIso, string bitisIso)
    {
        await InitAsync();
        return await _db!.QueryAsync<VeresiyeHareket>(
            "SELECT * FROM VeresiyeHareket WHERE Tarih >= ? AND Tarih <= ? ORDER BY Tarih ASC, Id ASC",
            baslangicIso, bitisIso);
    }

    public async Task<List<VeresiyeHareket>> TumVeresiyeHareketleriTariheKadarGetirAsync(string tarihIso)
    {
        await InitAsync();
        return await _db!.QueryAsync<VeresiyeHareket>(
            "SELECT * FROM VeresiyeHareket WHERE Tarih <= ?",
            tarihIso);
    }

    public async Task<decimal> VeresiyeOncekiDevirBorcuGetirAsync(VeresiyeKisi kisi, string baslangicTarihIso)
    {
        await InitAsync();
        var oncekiler = await _db!.QueryAsync<VeresiyeHareket>(
            "SELECT * FROM VeresiyeHareket WHERE VeresiyeKisiId = ? AND Tarih < ?",
            kisi.Id, baslangicTarihIso);
        decimal borcEk = oncekiler.Where(x => x.Tur != "Ödeme").Sum(x => x.Tutar);
        decimal odemeEk = oncekiler.Where(x => x.Tur == "Ödeme").Sum(x => x.Tutar);
        return kisi.OncekiBorc + borcEk - odemeEk;
    }

    public async Task VeresiyeHareketKaydetAsync(VeresiyeHareket hareket)
    {
        await InitAsync();
        hareket.GuncellenmeTarihi = NowUtcVeEsitle();
        if (hareket.Id == 0)
        {
            if (string.IsNullOrWhiteSpace(hareket.SyncId))
                hareket.SyncId = Guid.NewGuid().ToString("N");
            await _db!.InsertAsync(hareket);
        }
        else
        {
            await _db!.UpdateAsync(hareket);
        }
    }

    public async Task VeresiyeHareketSilAsync(int id)
    {
        await InitAsync();
        var item = await _db!.FindAsync<VeresiyeHareket>(id);
        if (item != null)
        {
            await SyncSilinenKayitEkleAsync("veresiye_hareket", item.SyncId);
            await _db.DeleteAsync(item);
        }
    }
}