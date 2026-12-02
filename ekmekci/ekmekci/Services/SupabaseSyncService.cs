using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ekmekci.Models;

namespace ekmekci.Services;

public class SupabaseSyncService
{
    public const string VarsayilanSupabaseUrl = "https://dbqeygnlfpqsvtocwjjq.supabase.co";
    public const string VarsayilanSupabaseKey = "sb_publishable__QMOCEo93wLLKm1bDv2VVw_fiznPhBg";

    private static SupabaseSyncService? _instance;
    public static SupabaseSyncService Instance => _instance ??= new SupabaseSyncService();

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private volatile bool _syncCalisiyor;
    private CancellationTokenSource? _debounceCts;
    private readonly object _debounceLock = new();

    private static string TemizUrl(string? url)
    {
        string ham = string.IsNullOrWhiteSpace(url) ? VarsayilanSupabaseUrl : url;
        return ham.Trim().TrimEnd('/');
    }

    private static string TemizKey(string? key)
        => string.IsNullOrWhiteSpace(key) ? VarsayilanSupabaseKey : key.Trim();

    private HttpRequestMessage IstekOlustur(HttpMethod method, string baseUrl, string anonKey, string path, string? jsonBody = null, bool upsert = false, string? oturumToken = null)
    {
        string temizKey = TemizKey(anonKey);
        var req = new HttpRequestMessage(method, $"{TemizUrl(baseUrl)}/rest/v1/{path}");
        req.Headers.Add("apikey", temizKey);
        if (temizKey.Count(c => c == '.') == 2)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", temizKey);
        if (!string.IsNullOrWhiteSpace(oturumToken))
            req.Headers.Add("x-ekmekci-token", oturumToken.Trim());
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (upsert)
            req.Headers.Add("Prefer", "resolution=merge-duplicates,return=minimal");
        if (jsonBody != null)
            req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        return req;
    }

    private async Task<(JsonObject? Sonuc, string? Hata)> RpcCagirAsync(string rpcAdi, JsonObject body, string? oturumToken = null, string? url = null, string? key = null)
    {
        try
        {
            using var req = IstekOlustur(HttpMethod.Post, TemizUrl(url), TemizKey(key), $"rpc/{rpcAdi}", body.ToJsonString(), oturumToken: oturumToken);
            using var res = await _http.SendAsync(req);
            string text = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
                return (null, $"Sunucu hatası ({(int)res.StatusCode}): {text}");

            var obj = JsonNode.Parse(text)?.AsObject();
            return (obj, null);
        }
        catch (Exception ex)
        {
            return (null, $"Bağlantı hatası: {ex.Message}");
        }
    }

    public async Task<(IsletmeAyar? Ayar, string Mesaj)> YeniFirinOlusturRpcAsync(string isletmeId, string firinAdi, string servisKodu, string patronPinHash)
    {
        var (res, err) = await RpcCagirAsync("rpc_yeni_firin_olustur", new JsonObject
        {
            ["p_isletme_id"] = isletmeId,
            ["p_firin_adi"] = firinAdi.Trim(),
            ["p_servis_kodu"] = servisKodu.Trim().ToUpperInvariant(),
            ["p_patron_pin_hash"] = patronPinHash
        });

        if (err != null) return (null, err);
        if (res == null || !Bool(res, "ok"))
            return (null, Str(res ?? new JsonObject(), "hata") is { Length: > 0 } h ? h : "Fırın oluşturulamadı.");

        var ayar = new IsletmeAyar
        {
            Id = 1,
            IsletmeId = Str(res, "isletme_id"),
            FirinAdi = Str(res, "firin_adi"),
            ServisKodu = Str(res, "servis_kodu"),
            PatronPinHash = patronPinHash,
            OturumToken = Str(res, "oturum_token"),
            Rol = "Patron",
            KullaniciAdi = "Patron",
            YetkiGecmisDegistir = Bool(res, "yetki_gecmis_degistir", true),
            YetkiZamYap = Bool(res, "yetki_zam_yap", true),
            YetkiFiyatDegistir = Bool(res, "yetki_fiyat_degistir", true),
            YetkiMusteriYonetim = Bool(res, "yetki_musteri_yonetim", true),
            YetkiUrunYonetim = Bool(res, "yetki_urun_yonetim", true),
            YetkiKontrolRapor = Bool(res, "yetki_kontrol_rapor", true),
            SupabaseUrl = VarsayilanSupabaseUrl,
            SupabaseAnonKey = VarsayilanSupabaseKey,
            SonEsitlemeTarihi = DateTime.Now,
            GuncellenmeTarihi = DateTime.UtcNow
        };
        return (ayar, "Fırın bulutta güvenli şekilde oluşturuldu.");
    }

    public async Task<(IsletmeAyar? Ayar, string Mesaj)> PatronGirisRpcAsync(string firinAdi, string patronPinHash)
    {
        var (res, err) = await RpcCagirAsync("rpc_patron_giris", new JsonObject
        {
            ["p_firin_adi"] = firinAdi.Trim(),
            ["p_patron_pin_hash"] = patronPinHash
        });

        if (err != null) return (null, err);
        if (res == null || !Bool(res, "ok"))
            return (null, Str(res ?? new JsonObject(), "hata") is { Length: > 0 } h ? h : "Giriş başarısız.");

        var ayar = new IsletmeAyar
        {
            Id = 1,
            IsletmeId = Str(res, "isletme_id"),
            FirinAdi = Str(res, "firin_adi"),
            ServisKodu = Str(res, "servis_kodu"),
            PatronPinHash = patronPinHash,
            OturumToken = Str(res, "oturum_token"),
            Rol = "Patron",
            KullaniciAdi = "Patron",
            YetkiGecmisDegistir = Bool(res, "yetki_gecmis_degistir", true),
            YetkiZamYap = Bool(res, "yetki_zam_yap", true),
            YetkiFiyatDegistir = Bool(res, "yetki_fiyat_degistir", true),
            YetkiMusteriYonetim = Bool(res, "yetki_musteri_yonetim", true),
            YetkiUrunYonetim = Bool(res, "yetki_urun_yonetim", true),
            YetkiKontrolRapor = Bool(res, "yetki_kontrol_rapor", true),
            SupabaseUrl = VarsayilanSupabaseUrl,
            SupabaseAnonKey = VarsayilanSupabaseKey,
            GuncellenmeTarihi = DateTime.UtcNow
        };
        return (ayar, "Patron girişi doğrulandı.");
    }

    public async Task<(IsletmeAyar? Ayar, string Mesaj)> ServisciGirisRpcAsync(string servisKodu)
    {
        var (res, err) = await RpcCagirAsync("rpc_servisci_giris", new JsonObject
        {
            ["p_servis_kodu"] = servisKodu.Trim().ToUpperInvariant()
        });

        if (err != null) return (null, err);
        if (res == null || !Bool(res, "ok"))
            return (null, Str(res ?? new JsonObject(), "hata") is { Length: > 0 } h ? h : "Servis kodu bulunamadı.");

        var ayar = new IsletmeAyar
        {
            Id = 1,
            IsletmeId = Str(res, "isletme_id"),
            FirinAdi = Str(res, "firin_adi"),
            ServisKodu = Str(res, "servis_kodu"),
            OturumToken = Str(res, "oturum_token"),
            Rol = "Servisci",
            YetkiGecmisDegistir = Bool(res, "yetki_gecmis_degistir", true),
            YetkiZamYap = Bool(res, "yetki_zam_yap", true),
            YetkiFiyatDegistir = Bool(res, "yetki_fiyat_degistir", true),
            YetkiMusteriYonetim = Bool(res, "yetki_musteri_yonetim", true),
            YetkiUrunYonetim = Bool(res, "yetki_urun_yonetim", true),
            YetkiKontrolRapor = Bool(res, "yetki_kontrol_rapor", true),
            SupabaseUrl = VarsayilanSupabaseUrl,
            SupabaseAnonKey = VarsayilanSupabaseKey,
            GuncellenmeTarihi = DateTime.UtcNow
        };
        return (ayar, "Servis kodu doğrulandı.");
    }

    public async Task<(bool Basarili, string Mesaj)> PatronAyarGuncelleRpcAsync(IsletmeAyar ayar, bool koduYenile = false)
    {
        if (string.IsNullOrWhiteSpace(ayar.OturumToken))
            return (false, "Oturum tokenı eksik; lütfen tekrar Patron girişi yapın.");

        var (res, err) = await RpcCagirAsync("rpc_patron_ayar_guncelle", new JsonObject
        {
            ["p_isletme_id"] = ayar.IsletmeId,
            ["p_servis_kodu"] = ayar.ServisKodu,
            ["p_yetki_gecmis"] = ayar.YetkiGecmisDegistir,
            ["p_yetki_zam"] = ayar.YetkiZamYap,
            ["p_yetki_fiyat"] = ayar.YetkiFiyatDegistir,
            ["p_yetki_musteri"] = ayar.YetkiMusteriYonetim,
            ["p_yetki_urun"] = ayar.YetkiUrunYonetim,
            ["p_yetki_kontrol"] = ayar.YetkiKontrolRapor,
            ["p_kodu_yenile"] = koduYenile
        }, oturumToken: ayar.OturumToken, url: ayar.SupabaseUrl, key: ayar.SupabaseAnonKey);

        if (err != null) return (false, err);
        if (res == null || !Bool(res, "ok"))
            return (false, Str(res ?? new JsonObject(), "hata") is { Length: > 0 } h ? h : "Ayarlar buluta kaydedilemedi.");

        return (true, "Ayarlar buluta kaydedildi.");
    }

    public void DegisiklikOldu()
    {
        if (_syncCalisiyor) return;

        CancellationToken token;
        lock (_debounceLock)
        {
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = new CancellationTokenSource();
            token = _debounceCts.Token;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2000, token);
                if (!token.IsCancellationRequested)
                    await EsitleAsync();
            }
            catch { }
        });
    }

    public void ArkaPlandaEsitle()
        => DegisiklikOldu();

    public async Task<(bool Basarili, string Mesaj)> EsitleAsync()
    {
        var ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
        if (ayar == null || string.IsNullOrWhiteSpace(ayar.IsletmeId))
            return (false, "Henüz fırın oturumu açılmamış.");

        if (string.IsNullOrWhiteSpace(ayar.OturumToken))
            return (false, "Güvenlik güncellemesi için Ayarlar'dan çıkış yapıp tekrar giriş yapın.");

        string url = TemizUrl(ayar.SupabaseUrl);
        string key = TemizKey(ayar.SupabaseAnonKey);
        string token = ayar.OturumToken;

        if (!await _syncLock.WaitAsync(0))
            return (false, "Eşitleme zaten devam ediyor.");

        _syncCalisiyor = true;
        try
        {
            string isl = ayar.IsletmeId;
            bool patronMu = ayar.Rol == "Patron";
            var db = await DatabaseService.Instance.GetConnectionAsync();

            // 1. İşletme yetkileri ve kod geçerliliğini RPC ile eşitle
            if (patronMu)
            {
                var (ok, msg) = await PatronAyarGuncelleRpcAsync(ayar, koduYenile: false);
                if (!ok) return (false, msg);
            }
            else
            {
                var (res, err) = await RpcCagirAsync("rpc_servisci_durum_getir", new JsonObject
                {
                    ["p_isletme_id"] = isl
                }, oturumToken: token, url: url, key: key);

                if (err != null) return (false, err);
                if (res != null && Bool(res, "kod_iptal"))
                    return (false, "KOD_IPTAL: Patron servis kodunu yeniledi. Yeni kodla tekrar giriş yapın.");

                if (res != null && Bool(res, "ok"))
                {
                    ayar.FirinAdi = Str(res, "firin_adi");
                    ayar.YetkiGecmisDegistir = Bool(res, "yetki_gecmis_degistir", true);
                    ayar.YetkiZamYap = Bool(res, "yetki_zam_yap", true);
                    ayar.YetkiFiyatDegistir = Bool(res, "yetki_fiyat_degistir", true);
                    ayar.YetkiMusteriYonetim = Bool(res, "yetki_musteri_yonetim", true);
                    ayar.YetkiUrunYonetim = Bool(res, "yetki_urun_yonetim", true);
                    ayar.YetkiKontrolRapor = Bool(res, "yetki_kontrol_rapor", true);
                    await DatabaseService.Instance.IsletmeAyarKaydetAsync(ayar);
                }
            }

            // 2. Yerelde silinen kayıtları buluta (silinen_kayitlar + ilgili tablo) aktar
            var yerelSilinenler = await db.Table<SyncSilinenKayit>().ToListAsync();
            foreach (var s in yerelSilinenler)
            {
                await UpsertSilinenKayitAsync(url, key, token, isl, s.TabloAdi, s.SyncId);
                if (await DeleteRowAsync(url, key, token, s.TabloAdi, s.SyncId, isl))
                    await db.DeleteAsync(s);
            }

            // 2B. Diğer cihazlarda silinmiş kayıtları buluttan çekip yerelden de temizle (Zombi kayıt önleme!)
            var bulutSilinenler = await GetArrayAsync(url, key, token, $"silinen_kayitlar?isletme_id=eq.{Uri.EscapeDataString(isl)}");
            foreach (var item in bulutSilinenler)
            {
                var r = item!.AsObject();
                await YereldenSyncIdIleSilAsync(db, Str(r, "tablo_adi"), Str(r, "sync_id"));
            }

            // 3. SERVİS TABLOLARI (Hem Patron hem Servisçi)
            await SyncUrunCesidiAsync(db, url, key, token, isl);
            await SyncUrunAsync(db, url, key, token, isl);
            await SyncMusteriGrubuAsync(db, url, key, token, isl);
            await SyncMusteriAsync(db, url, key, token, isl);
            await SyncMusteriUrunAyarAsync(db, url, key, token, isl);
            await SyncMusteriFiyatGecmisiAsync(db, url, key, token, isl);
            await SyncGunlukSatisAsync(db, url, key, token, isl);
            await SyncTahsilatAsync(db, url, key, token, isl);
            await SyncBildirimlerAsync(db, url, key, token, isl);

            // 4. ANA KASA TABLOLARI (SADECE PATRON)
            if (patronMu)
            {
                await SyncGunlukKasaGelirAsync(db, url, key, token, isl);
                await SyncKasaUrunCesidiAsync(db, url, key, token, isl);
                await SyncKasaUrunAsync(db, url, key, token, isl);
                await SyncTedarikciAsync(db, url, key, token, isl);
                await SyncTedarikciUrunAyarAsync(db, url, key, token, isl);
                await SyncTedarikciFiyatGecmisiAsync(db, url, key, token, isl);
                await SyncGelenUrunKayitAsync(db, url, key, token, isl);
                await SyncTedarikciOdemeAsync(db, url, key, token, isl);
                await SyncCalisanAsync(db, url, key, token, isl);
                await SyncCalisanOdemeAsync(db, url, key, token, isl);
                await SyncGiderKategorisiAsync(db, url, key, token, isl);
                await SyncGiderKaydiAsync(db, url, key, token, isl);
                await SyncVeresiyeKisiAsync(db, url, key, token, isl);
                await SyncVeresiyeHareketAsync(db, url, key, token, isl);
            }

            ayar.SonEsitlemeTarihi = DateTime.Now;
            await DatabaseService.Instance.IsletmeAyarKaydetAsync(ayar);
            return (true, $"Eşitleme tamamlandı ({DateTime.Now:HH:mm}).");
        }
        catch (Exception ex)
        {
            return (false, $"Eşitleme hatası: {ex.Message}");
        }
        finally
        {
            _syncCalisiyor = false;
            _syncLock.Release();
        }
    }

    private async Task UpsertSilinenKayitAsync(string url, string key, string token, string isl, string tabloAdi, string syncId)
    {
        try
        {
            var payload = new JsonObject
            {
                ["isletme_id"] = isl,
                ["tablo_adi"] = tabloAdi,
                ["sync_id"] = syncId,
                ["silinme_tarihi"] = DateTime.UtcNow.ToString("O")
            };
            using var req = IstekOlustur(HttpMethod.Post, url, key, "silinen_kayitlar?on_conflict=isletme_id,tablo_adi,sync_id", payload.ToJsonString(), upsert: true, oturumToken: token);
            using var res = await _http.SendAsync(req);
        }
        catch { }
    }

    private static async Task YereldenSyncIdIleSilAsync(SQLite.SQLiteAsyncConnection db, string tabloAdi, string syncId)
    {
        if (string.IsNullOrWhiteSpace(syncId)) return;
        string? yerelTablo = tabloAdi switch
        {
            "gunluk_satis" => "GunlukSatis",
            "tahsilat" => "Tahsilat",
            "degisiklik_bildirimi" => "DegisiklikBildirimi",
            "musteri_fiyat_gecmisi" => "MusteriFiyatGecmisi",
            "tedarikci_fiyat_gecmisi" => "TedarikciFiyatGecmisi",
            "gelen_urun_kayit" => "GelenUrunKayit",
            "tedarikci_odeme" => "TedarikciOdeme",
            "calisan_odeme" => "CalisanOdeme",
            "gider_kaydi" => "GiderKaydi",
            "veresiye_hareket" => "VeresiyeHareket",
            _ => null
        };
        if (yerelTablo != null)
            await db.ExecuteAsync($"DELETE FROM {yerelTablo} WHERE SyncId = ?", syncId);
    }

    // =========================================================================
    // HTTP YARDIMCILARI
    // =========================================================================
    private async Task<JsonArray> GetArrayAsync(string url, string key, string token, string query)
    {
        using var req = IstekOlustur(HttpMethod.Get, url, key, query, oturumToken: token);
        using var res = await _http.SendAsync(req);
        res.EnsureSuccessStatusCode();
        string text = await res.Content.ReadAsStringAsync();
        return JsonNode.Parse(text)?.AsArray() ?? new JsonArray();
    }

    private async Task UpsertBatchAsync(string url, string key, string token, string table, JsonArray rows)
    {
        if (rows.Count == 0) return;
        using var req = IstekOlustur(HttpMethod.Post, url, key, $"{table}?on_conflict=sync_id", rows.ToJsonString(), upsert: true, oturumToken: token);
        using var res = await _http.SendAsync(req);
        res.EnsureSuccessStatusCode();
    }

    private async Task<bool> DeleteRowAsync(string url, string key, string token, string table, string syncId, string isletmeId)
    {
        try
        {
            string q = $"{table}?sync_id=eq.{Uri.EscapeDataString(syncId)}&isletme_id=eq.{Uri.EscapeDataString(isletmeId)}";
            using var req = IstekOlustur(HttpMethod.Delete, url, key, q, oturumToken: token);
            using var res = await _http.SendAsync(req);
            return res.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    private static string Str(JsonObject o, string key) => o[key]?.GetValue<string>() ?? "";
    private static bool Bool(JsonObject o, string key, bool def = false) => o[key] != null ? o[key]!.GetValue<bool>() : def;
    private static int Int(JsonObject o, string key) => o[key] != null ? o[key]!.GetValue<int>() : 0;
    private static decimal Dec(JsonObject o, string key)
    {
        if (o[key] == null) return 0;
        if (decimal.TryParse(o[key]!.ToJsonString().Trim('"'), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var d))
            return d;
        return 0;
    }
    private static DateTime Utc(JsonObject o, string key)
    {
        string s = Str(o, key);
        if (DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var dt))
            return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        return DateTime.UtcNow;
    }
    // SQLite DateTimeKind.Unspecified döndürür; tüm kayıtları UtcNow yazdığımız için Unspecified doğrudan UTC'dir
    private static DateTime ToUtc(DateTime dt)
        => dt.Kind == DateTimeKind.Utc ? dt : DateTime.SpecifyKind(dt, DateTimeKind.Utc);

    private static string EnsureSyncId(string? id) => string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id;

    // =========================================================================
    // SERVİS TABLO EŞİTLEMELERİ
    // =========================================================================
    private async Task SyncUrunCesidiAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var locals = await db.Table<UrunCesidi>().ToListAsync();
        foreach (var l in locals)
        {
            if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); }
        }
        var remotes = await GetArrayAsync(url, key, token, $"urun_cesidi?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;

            if (!localBySync.TryGetValue(sid, out var loc))
            {
                await db.InsertAsync(new UrunCesidi { SyncId = sid, Ad = Str(r, "ad"), AktifMi = Bool(r, "aktif_mi", true), GuncellenmeTarihi = rDt });
            }
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Ad = Str(r, "ad"); loc.AktifMi = Bool(r, "aktif_mi", true); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }

        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["ad"] = l.Ad, ["aktif_mi"] = l.AktifMi, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        }
        await UpsertBatchAsync(url, key, token, "urun_cesidi", push);
    }

    private async Task SyncUrunAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var cesitler = await db.Table<UrunCesidi>().ToListAsync();
        var cesitIdToSync = cesitler.ToDictionary(x => x.Id, x => x.SyncId);
        var cesitSyncToId = cesitler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<Urun>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }

        var remotes = await GetArrayAsync(url, key, token, $"urun?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            int cesitId = cesitSyncToId.TryGetValue(Str(r, "cesit_sync_id"), out var cid) ? cid : 0;

            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new Urun { SyncId = sid, Ad = Str(r, "ad"), CesitId = cesitId, AktifMi = Bool(r, "aktif_mi", true), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Ad = Str(r, "ad"); loc.CesitId = cesitId; loc.AktifMi = Bool(r, "aktif_mi", true); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }

        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject
                {
                    ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["ad"] = l.Ad,
                    ["cesit_sync_id"] = cesitIdToSync.TryGetValue(l.CesitId, out var csid) ? csid : "",
                    ["aktif_mi"] = l.AktifMi, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O")
                });
        }
        await UpsertBatchAsync(url, key, token, "urun", push);
    }

    private async Task SyncMusteriGrubuAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var locals = await db.Table<MusteriGrubu>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }

        var remotes = await GetArrayAsync(url, key, token, $"musteri_grubu?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;

            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new MusteriGrubu { SyncId = sid, Ad = Str(r, "ad"), AktifMi = Bool(r, "aktif_mi", true), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Ad = Str(r, "ad"); loc.AktifMi = Bool(r, "aktif_mi", true); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }

        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["ad"] = l.Ad, ["aktif_mi"] = l.AktifMi, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        }
        await UpsertBatchAsync(url, key, token, "musteri_grubu", push);
    }

    private async Task SyncMusteriAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var gruplar = await db.Table<MusteriGrubu>().ToListAsync();
        var grupIdToSync = gruplar.ToDictionary(x => x.Id, x => x.SyncId);
        var grupSyncToId = gruplar.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<Musteri>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }

        var remotes = await GetArrayAsync(url, key, token, $"musteri?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            int grupId = grupSyncToId.TryGetValue(Str(r, "grup_sync_id"), out var gid) ? gid : 0;

            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new Musteri { SyncId = sid, Ad = Str(r, "ad"), GrupId = grupId, SiraNo = Int(r, "sira_no"), DevredenBorc = Dec(r, "devreden_borc"), AktifMi = Bool(r, "aktif_mi", true), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Ad = Str(r, "ad"); loc.GrupId = grupId; loc.SiraNo = Int(r, "sira_no"); loc.DevredenBorc = Dec(r, "devreden_borc"); loc.AktifMi = Bool(r, "aktif_mi", true); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }

        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject
                {
                    ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["ad"] = l.Ad,
                    ["grup_sync_id"] = grupIdToSync.TryGetValue(l.GrupId, out var gsid) ? gsid : "",
                    ["sira_no"] = l.SiraNo, ["devreden_borc"] = l.DevredenBorc, ["aktif_mi"] = l.AktifMi,
                    ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O")
                });
        }
        await UpsertBatchAsync(url, key, token, "musteri", push);
    }

    private async Task SyncMusteriUrunAyarAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var musteriler = await db.Table<Musteri>().ToListAsync();
        var urunler = await db.Table<Urun>().ToListAsync();
        var mIdToS = musteriler.ToDictionary(x => x.Id, x => x.SyncId);
        var mSToId = musteriler.ToDictionary(x => x.SyncId, x => x.Id);
        var uIdToS = urunler.ToDictionary(x => x.Id, x => x.SyncId);
        var uSToId = urunler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<MusteriUrunAyar>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }

        var remotes = await GetArrayAsync(url, key, token, $"musteri_urun_ayar?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!mSToId.TryGetValue(Str(r, "musteri_sync_id"), out int mId) || !uSToId.TryGetValue(Str(r, "urun_sync_id"), out int uId))
                continue;

            var loc = localBySync.TryGetValue(sid, out var l1) ? l1 : locals.FirstOrDefault(x => x.MusteriId == mId && x.UrunId == uId);
            if (loc == null)
                await db.InsertAsync(new MusteriUrunAyar { SyncId = sid, MusteriId = mId, UrunId = uId, AktifMi = Bool(r, "aktif_mi"), IadeAlinirMi = Bool(r, "iade_alinir_mi"), OzelFiyat = Dec(r, "ozel_fiyat"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.SyncId = sid; loc.AktifMi = Bool(r, "aktif_mi"); loc.IadeAlinirMi = Bool(r, "iade_alinir_mi"); loc.OzelFiyat = Dec(r, "ozel_fiyat"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }

        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!mIdToS.TryGetValue(l.MusteriId, out var mSid) || !uIdToS.TryGetValue(l.UrunId, out var uSid)) continue;
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject
                {
                    ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["musteri_sync_id"] = mSid, ["urun_sync_id"] = uSid,
                    ["aktif_mi"] = l.AktifMi, ["iade_alinir_mi"] = l.IadeAlinirMi, ["ozel_fiyat"] = l.OzelFiyat,
                    ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O")
                });
        }
        await UpsertBatchAsync(url, key, token, "musteri_urun_ayar", push);
    }

    private async Task SyncMusteriFiyatGecmisiAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var musteriler = await db.Table<Musteri>().ToListAsync();
        var urunler = await db.Table<Urun>().ToListAsync();
        var mIdToS = musteriler.ToDictionary(x => x.Id, x => x.SyncId);
        var mSToId = musteriler.ToDictionary(x => x.SyncId, x => x.Id);
        var uIdToS = urunler.ToDictionary(x => x.Id, x => x.SyncId);
        var uSToId = urunler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<MusteriFiyatGecmisi>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }

        var remotes = await GetArrayAsync(url, key, token, $"musteri_fiyat_gecmisi?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!mSToId.TryGetValue(Str(r, "musteri_sync_id"), out int mId) || !uSToId.TryGetValue(Str(r, "urun_sync_id"), out int uId))
                continue;

            string bt = Str(r, "baslangic_tarihi");
            var loc = localBySync.TryGetValue(sid, out var l1) ? l1 : locals.FirstOrDefault(x => x.MusteriId == mId && x.UrunId == uId && x.BaslangicTarihi == bt);
            if (loc == null)
                await db.InsertAsync(new MusteriFiyatGecmisi { SyncId = sid, MusteriId = mId, UrunId = uId, BaslangicTarihi = bt, Fiyat = Dec(r, "fiyat"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.SyncId = sid; loc.Fiyat = Dec(r, "fiyat"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }

        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!mIdToS.TryGetValue(l.MusteriId, out var mSid) || !uIdToS.TryGetValue(l.UrunId, out var uSid)) continue;
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject
                {
                    ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["musteri_sync_id"] = mSid, ["urun_sync_id"] = uSid,
                    ["baslangic_tarihi"] = l.BaslangicTarihi, ["fiyat"] = l.Fiyat,
                    ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O")
                });
        }
        await UpsertBatchAsync(url, key, token, "musteri_fiyat_gecmisi", push);
    }

    private async Task SyncGunlukSatisAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var musteriler = await db.Table<Musteri>().ToListAsync();
        var urunler = await db.Table<Urun>().ToListAsync();
        var mIdToS = musteriler.ToDictionary(x => x.Id, x => x.SyncId);
        var mSToId = musteriler.ToDictionary(x => x.SyncId, x => x.Id);
        var uIdToS = urunler.ToDictionary(x => x.Id, x => x.SyncId);
        var uSToId = urunler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<GunlukSatis>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }

        var remotes = await GetArrayAsync(url, key, token, $"gunluk_satis?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!mSToId.TryGetValue(Str(r, "musteri_sync_id"), out int mId) || !uSToId.TryGetValue(Str(r, "urun_sync_id"), out int uId))
                continue;

            string tarih = Str(r, "tarih");
            var loc = localBySync.TryGetValue(sid, out var l1) ? l1 : locals.FirstOrDefault(x => x.Tarih == tarih && x.MusteriId == mId && x.UrunId == uId);
            if (loc == null)
                await db.InsertAsync(new GunlukSatis { SyncId = sid, Tarih = tarih, MusteriId = mId, UrunId = uId, VerilenAdet = Int(r, "verilen_adet"), VerilenDetay = Str(r, "verilen_detay"), IadeAdet = Int(r, "iade_adet"), BirimFiyat = Dec(r, "birim_fiyat"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.SyncId = sid; loc.VerilenAdet = Int(r, "verilen_adet"); loc.VerilenDetay = Str(r, "verilen_detay"); loc.IadeAdet = Int(r, "iade_adet"); loc.BirimFiyat = Dec(r, "birim_fiyat"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }

        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!mIdToS.TryGetValue(l.MusteriId, out var mSid) || !uIdToS.TryGetValue(l.UrunId, out var uSid)) continue;
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject
                {
                    ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["tarih"] = l.Tarih, ["musteri_sync_id"] = mSid, ["urun_sync_id"] = uSid,
                    ["verilen_adet"] = l.VerilenAdet, ["verilen_detay"] = l.VerilenDetay, ["iade_adet"] = l.IadeAdet, ["birim_fiyat"] = l.BirimFiyat,
                    ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O")
                });
        }
        await UpsertBatchAsync(url, key, token, "gunluk_satis", push);
    }

    private async Task SyncTahsilatAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var musteriler = await db.Table<Musteri>().ToListAsync();
        var mIdToS = musteriler.ToDictionary(x => x.Id, x => x.SyncId);
        var mSToId = musteriler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<Tahsilat>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }

        var remotes = await GetArrayAsync(url, key, token, $"tahsilat?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!mSToId.TryGetValue(Str(r, "musteri_sync_id"), out int mId)) continue;

            string tarih = Str(r, "tarih");
            string tip = Str(r, "odeme_tipi");
            var loc = localBySync.TryGetValue(sid, out var l1) ? l1 : locals.FirstOrDefault(x => x.Tarih == tarih && x.MusteriId == mId && x.OdemeTipi == tip);
            if (loc == null)
                await db.InsertAsync(new Tahsilat { SyncId = sid, Tarih = tarih, MusteriId = mId, Tutar = Dec(r, "tutar"), OdemeTipi = tip, Not = Str(r, "not_metni"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.SyncId = sid; loc.Tutar = Dec(r, "tutar"); loc.Not = Str(r, "not_metni"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }

        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!mIdToS.TryGetValue(l.MusteriId, out var mSid)) continue;
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject
                {
                    ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["tarih"] = l.Tarih, ["musteri_sync_id"] = mSid,
                    ["tutar"] = l.Tutar, ["odeme_tipi"] = l.OdemeTipi, ["not_metni"] = l.Not,
                    ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O")
                });
        }
        await UpsertBatchAsync(url, key, token, "tahsilat", push);
    }

    private async Task SyncBildirimlerAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var locals = await db.Table<DegisiklikBildirimi>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }

        var remotes = await GetArrayAsync(url, key, token, $"degisiklik_bildirimi?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;

            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new DegisiklikBildirimi
                {
                    SyncId = sid, YapanKisi = Str(r, "yapan_kisi"), IslemTarihi = Utc(r, "islem_tarihi").ToLocalTime(),
                    HedefTarih = Str(r, "hedef_tarih"), Kategori = Str(r, "kategori"), Baslik = Str(r, "baslik"),
                    EskiDeger = Str(r, "eski_deger"), YeniDeger = Str(r, "yeni_deger"), OkunduMu = Bool(r, "okundu_mu"),
                    GuncellenmeTarihi = rDt
                });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.OkunduMu = Bool(r, "okundu_mu"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }

        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject
                {
                    ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["yapan_kisi"] = l.YapanKisi,
                    ["islem_tarihi"] = DateTime.SpecifyKind(l.IslemTarihi, DateTimeKind.Local).ToUniversalTime().ToString("O"), ["hedef_tarih"] = l.HedefTarih,
                    ["kategori"] = l.Kategori, ["baslik"] = l.Baslik, ["eski_deger"] = l.EskiDeger,
                    ["yeni_deger"] = l.YeniDeger, ["okundu_mu"] = l.OkunduMu,
                    ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O")
                });
        }
        await UpsertBatchAsync(url, key, token, "degisiklik_bildirimi", push);
    }

    // =========================================================================
    // ANA KASA TABLO EŞİTLEMELERİ (SADECE PATRON)
    // =========================================================================
    private async Task SyncGunlukKasaGelirAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var locals = await db.Table<GunlukKasaGelir>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }

        var remotes = await GetArrayAsync(url, key, token, $"gunluk_kasa_gelir?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            string tarih = Str(r, "tarih");

            var loc = localBySync.TryGetValue(sid, out var l1) ? l1 : locals.FirstOrDefault(x => x.Tarih == tarih);
            if (loc == null)
                await db.InsertAsync(new GunlukKasaGelir { SyncId = sid, Tarih = tarih, TezgahNakit = Dec(r, "tezgah_nakit"), TezgahPos = Dec(r, "tezgah_pos"), TezgahIban = Dec(r, "tezgah_iban"), Not = Str(r, "not_metni"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.SyncId = sid; loc.TezgahNakit = Dec(r, "tezgah_nakit"); loc.TezgahPos = Dec(r, "tezgah_pos"); loc.TezgahIban = Dec(r, "tezgah_iban"); loc.Not = Str(r, "not_metni"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }

        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["tarih"] = l.Tarih, ["tezgah_nakit"] = l.TezgahNakit, ["tezgah_pos"] = l.TezgahPos, ["tezgah_iban"] = l.TezgahIban, ["not_metni"] = l.Not, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        }
        await UpsertBatchAsync(url, key, token, "gunluk_kasa_gelir", push);
    }

    private async Task SyncKasaUrunCesidiAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var locals = await db.Table<KasaUrunCesidi>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"kasa_urun_cesidi?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new KasaUrunCesidi { SyncId = sid, Ad = Str(r, "ad"), AktifMi = Bool(r, "aktif_mi", true), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Ad = Str(r, "ad"); loc.AktifMi = Bool(r, "aktif_mi", true); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["ad"] = l.Ad, ["aktif_mi"] = l.AktifMi, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        await UpsertBatchAsync(url, key, token, "kasa_urun_cesidi", push);
    }

    private async Task SyncKasaUrunAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var cesitler = await db.Table<KasaUrunCesidi>().ToListAsync();
        var cIdToS = cesitler.ToDictionary(x => x.Id, x => x.SyncId);
        var cSToId = cesitler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<KasaUrun>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"kasa_urun?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            int cid = cSToId.TryGetValue(Str(r, "cesit_sync_id"), out var id) ? id : 0;
            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new KasaUrun { SyncId = sid, Ad = Str(r, "ad"), CesitId = cid, AktifMi = Bool(r, "aktif_mi", true), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Ad = Str(r, "ad"); loc.CesitId = cid; loc.AktifMi = Bool(r, "aktif_mi", true); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["ad"] = l.Ad, ["cesit_sync_id"] = cIdToS.TryGetValue(l.CesitId, out var cs) ? cs : "", ["aktif_mi"] = l.AktifMi, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        await UpsertBatchAsync(url, key, token, "kasa_urun", push);
    }

    private async Task SyncTedarikciAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var locals = await db.Table<Tedarikci>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"tedarikci?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new Tedarikci { SyncId = sid, Ad = Str(r, "ad"), SiraNo = Int(r, "sira_no"), DevredenBorc = Dec(r, "devreden_borc"), AktifMi = Bool(r, "aktif_mi", true), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Ad = Str(r, "ad"); loc.SiraNo = Int(r, "sira_no"); loc.DevredenBorc = Dec(r, "devreden_borc"); loc.AktifMi = Bool(r, "aktif_mi", true); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["ad"] = l.Ad, ["sira_no"] = l.SiraNo, ["devreden_borc"] = l.DevredenBorc, ["aktif_mi"] = l.AktifMi, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        await UpsertBatchAsync(url, key, token, "tedarikci", push);
    }

    private async Task SyncTedarikciUrunAyarAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var tedler = await db.Table<Tedarikci>().ToListAsync();
        var urunler = await db.Table<KasaUrun>().ToListAsync();
        var tIdToS = tedler.ToDictionary(x => x.Id, x => x.SyncId);
        var tSToId = tedler.ToDictionary(x => x.SyncId, x => x.Id);
        var uIdToS = urunler.ToDictionary(x => x.Id, x => x.SyncId);
        var uSToId = urunler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<TedarikciUrunAyar>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"tedarikci_urun_ayar?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!tSToId.TryGetValue(Str(r, "tedarikci_sync_id"), out int tId) || !uSToId.TryGetValue(Str(r, "kasa_urun_sync_id"), out int uId)) continue;
            var loc = localBySync.TryGetValue(sid, out var l1) ? l1 : locals.FirstOrDefault(x => x.TedarikciId == tId && x.KasaUrunId == uId);
            if (loc == null)
                await db.InsertAsync(new TedarikciUrunAyar { SyncId = sid, TedarikciId = tId, KasaUrunId = uId, AktifMi = Bool(r, "aktif_mi"), IadeAlinirMi = Bool(r, "iade_alinir_mi", true), OzelFiyat = Dec(r, "ozel_fiyat"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.SyncId = sid; loc.AktifMi = Bool(r, "aktif_mi"); loc.IadeAlinirMi = Bool(r, "iade_alinir_mi", true); loc.OzelFiyat = Dec(r, "ozel_fiyat"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!tIdToS.TryGetValue(l.TedarikciId, out var tS) || !uIdToS.TryGetValue(l.KasaUrunId, out var uS)) continue;
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["tedarikci_sync_id"] = tS, ["kasa_urun_sync_id"] = uS, ["aktif_mi"] = l.AktifMi, ["iade_alinir_mi"] = l.IadeAlinirMi, ["ozel_fiyat"] = l.OzelFiyat, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        }
        await UpsertBatchAsync(url, key, token, "tedarikci_urun_ayar", push);
    }

    private async Task SyncTedarikciFiyatGecmisiAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var tedler = await db.Table<Tedarikci>().ToListAsync();
        var urunler = await db.Table<KasaUrun>().ToListAsync();
        var tIdToS = tedler.ToDictionary(x => x.Id, x => x.SyncId);
        var tSToId = tedler.ToDictionary(x => x.SyncId, x => x.Id);
        var uIdToS = urunler.ToDictionary(x => x.Id, x => x.SyncId);
        var uSToId = urunler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<TedarikciFiyatGecmisi>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"tedarikci_fiyat_gecmisi?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!tSToId.TryGetValue(Str(r, "tedarikci_sync_id"), out int tId) || !uSToId.TryGetValue(Str(r, "kasa_urun_sync_id"), out int uId)) continue;
            string bt = Str(r, "baslangic_tarihi");
            var loc = localBySync.TryGetValue(sid, out var l1) ? l1 : locals.FirstOrDefault(x => x.TedarikciId == tId && x.KasaUrunId == uId && x.BaslangicTarihi == bt);
            if (loc == null)
                await db.InsertAsync(new TedarikciFiyatGecmisi { SyncId = sid, TedarikciId = tId, KasaUrunId = uId, BaslangicTarihi = bt, Fiyat = Dec(r, "fiyat"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.SyncId = sid; loc.Fiyat = Dec(r, "fiyat"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!tIdToS.TryGetValue(l.TedarikciId, out var tS) || !uIdToS.TryGetValue(l.KasaUrunId, out var uS)) continue;
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["tedarikci_sync_id"] = tS, ["kasa_urun_sync_id"] = uS, ["baslangic_tarihi"] = l.BaslangicTarihi, ["fiyat"] = l.Fiyat, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        }
        await UpsertBatchAsync(url, key, token, "tedarikci_fiyat_gecmisi", push);
    }

    private async Task SyncGelenUrunKayitAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var tedler = await db.Table<Tedarikci>().ToListAsync();
        var urunler = await db.Table<KasaUrun>().ToListAsync();
        var tIdToS = tedler.ToDictionary(x => x.Id, x => x.SyncId);
        var tSToId = tedler.ToDictionary(x => x.SyncId, x => x.Id);
        var uIdToS = urunler.ToDictionary(x => x.Id, x => x.SyncId);
        var uSToId = urunler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<GelenUrunKayit>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"gelen_urun_kayit?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!tSToId.TryGetValue(Str(r, "tedarikci_sync_id"), out int tId) || !uSToId.TryGetValue(Str(r, "kasa_urun_sync_id"), out int uId)) continue;
            string tarih = Str(r, "tarih");
            var loc = localBySync.TryGetValue(sid, out var l1) ? l1 : locals.FirstOrDefault(x => x.Tarih == tarih && x.TedarikciId == tId && x.KasaUrunId == uId);
            if (loc == null)
                await db.InsertAsync(new GelenUrunKayit { SyncId = sid, Tarih = tarih, TedarikciId = tId, KasaUrunId = uId, GelenAdet = Int(r, "gelen_adet"), GelenDetay = Str(r, "gelen_detay"), IadeAdet = Int(r, "iade_adet"), BirimFiyat = Dec(r, "birim_fiyat"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.SyncId = sid; loc.GelenAdet = Int(r, "gelen_adet"); loc.GelenDetay = Str(r, "gelen_detay"); loc.IadeAdet = Int(r, "iade_adet"); loc.BirimFiyat = Dec(r, "birim_fiyat"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!tIdToS.TryGetValue(l.TedarikciId, out var tS) || !uIdToS.TryGetValue(l.KasaUrunId, out var uS)) continue;
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["tarih"] = l.Tarih, ["tedarikci_sync_id"] = tS, ["kasa_urun_sync_id"] = uS, ["gelen_adet"] = l.GelenAdet, ["gelen_detay"] = l.GelenDetay, ["iade_adet"] = l.IadeAdet, ["birim_fiyat"] = l.BirimFiyat, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        }
        await UpsertBatchAsync(url, key, token, "gelen_urun_kayit", push);
    }

    private async Task SyncTedarikciOdemeAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var tedler = await db.Table<Tedarikci>().ToListAsync();
        var tIdToS = tedler.ToDictionary(x => x.Id, x => x.SyncId);
        var tSToId = tedler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<TedarikciOdeme>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"tedarikci_odeme?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!tSToId.TryGetValue(Str(r, "tedarikci_sync_id"), out int tId)) continue;
            string tarih = Str(r, "tarih");
            string tip = Str(r, "odeme_tipi");
            var loc = localBySync.TryGetValue(sid, out var l1) ? l1 : locals.FirstOrDefault(x => x.Tarih == tarih && x.TedarikciId == tId && x.OdemeTipi == tip);
            if (loc == null)
                await db.InsertAsync(new TedarikciOdeme { SyncId = sid, Tarih = tarih, TedarikciId = tId, Tutar = Dec(r, "tutar"), OdemeTipi = tip, Not = Str(r, "not_metni"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.SyncId = sid; loc.Tutar = Dec(r, "tutar"); loc.Not = Str(r, "not_metni"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!tIdToS.TryGetValue(l.TedarikciId, out var tS)) continue;
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["tarih"] = l.Tarih, ["tedarikci_sync_id"] = tS, ["tutar"] = l.Tutar, ["odeme_tipi"] = l.OdemeTipi, ["not_metni"] = l.Not, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        }
        await UpsertBatchAsync(url, key, token, "tedarikci_odeme", push);
    }

    private async Task SyncCalisanAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var locals = await db.Table<Calisan>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"calisan?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new Calisan { SyncId = sid, Ad = Str(r, "ad"), Gorev = Str(r, "gorev"), AktifMi = Bool(r, "aktif_mi", true), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Ad = Str(r, "ad"); loc.Gorev = Str(r, "gorev"); loc.AktifMi = Bool(r, "aktif_mi", true); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["ad"] = l.Ad, ["gorev"] = l.Gorev, ["aktif_mi"] = l.AktifMi, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        await UpsertBatchAsync(url, key, token, "calisan", push);
    }

    private async Task SyncCalisanOdemeAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var calisanlar = await db.Table<Calisan>().ToListAsync();
        var cIdToS = calisanlar.ToDictionary(x => x.Id, x => x.SyncId);
        var cSToId = calisanlar.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<CalisanOdeme>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"calisan_odeme?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!cSToId.TryGetValue(Str(r, "calisan_sync_id"), out int cId)) continue;
            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new CalisanOdeme { SyncId = sid, Tarih = Str(r, "tarih"), CalisanId = cId, Tur = Str(r, "tur"), Tutar = Dec(r, "tutar"), OdemeTipi = Str(r, "odeme_tipi"), Not = Str(r, "not_metni"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Tur = Str(r, "tur"); loc.Tutar = Dec(r, "tutar"); loc.OdemeTipi = Str(r, "odeme_tipi"); loc.Not = Str(r, "not_metni"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!cIdToS.TryGetValue(l.CalisanId, out var cS)) continue;
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["tarih"] = l.Tarih, ["calisan_sync_id"] = cS, ["tur"] = l.Tur, ["tutar"] = l.Tutar, ["odeme_tipi"] = l.OdemeTipi, ["not_metni"] = l.Not, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        }
        await UpsertBatchAsync(url, key, token, "calisan_odeme", push);
    }

    private async Task SyncGiderKategorisiAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var locals = await db.Table<GiderKategorisi>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"gider_kategorisi?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new GiderKategorisi { SyncId = sid, Ad = Str(r, "ad"), AktifMi = Bool(r, "aktif_mi", true), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Ad = Str(r, "ad"); loc.AktifMi = Bool(r, "aktif_mi", true); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["ad"] = l.Ad, ["aktif_mi"] = l.AktifMi, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        await UpsertBatchAsync(url, key, token, "gider_kategorisi", push);
    }

    private async Task SyncGiderKaydiAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var katlar = await db.Table<GiderKategorisi>().ToListAsync();
        var kIdToS = katlar.ToDictionary(x => x.Id, x => x.SyncId);
        var kSToId = katlar.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<GiderKaydi>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"gider_kaydi?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            int kId = kSToId.TryGetValue(Str(r, "kategori_sync_id"), out var id) ? id : 0;
            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new GiderKaydi { SyncId = sid, Tarih = Str(r, "tarih"), KategoriId = kId, GeciciMi = Bool(r, "gecici_mi"), Aciklama = Str(r, "aciklama"), Tutar = Dec(r, "tutar"), OdemeTipi = Str(r, "odeme_tipi"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.KategoriId = kId; loc.GeciciMi = Bool(r, "gecici_mi"); loc.Aciklama = Str(r, "aciklama"); loc.Tutar = Dec(r, "tutar"); loc.OdemeTipi = Str(r, "odeme_tipi"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject
                {
                    ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["tarih"] = l.Tarih,
                    ["kategori_sync_id"] = kIdToS.TryGetValue(l.KategoriId, out var kS) ? kS : "",
                    ["gecici_mi"] = l.GeciciMi, ["aciklama"] = l.Aciklama, ["tutar"] = l.Tutar, ["odeme_tipi"] = l.OdemeTipi,
                    ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O")
                });
        }
        await UpsertBatchAsync(url, key, token, "gider_kaydi", push);
    }

    private async Task SyncVeresiyeKisiAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var locals = await db.Table<VeresiyeKisi>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"veresiye_kisi?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new VeresiyeKisi { SyncId = sid, Ad = Str(r, "ad"), OncekiBorc = Dec(r, "onceki_borc"), Not = Str(r, "not_metni"), AktifMi = Bool(r, "aktif_mi", true), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Ad = Str(r, "ad"); loc.OncekiBorc = Dec(r, "onceki_borc"); loc.Not = Str(r, "not_metni"); loc.AktifMi = Bool(r, "aktif_mi", true); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["ad"] = l.Ad, ["onceki_borc"] = l.OncekiBorc, ["not_metni"] = l.Not, ["aktif_mi"] = l.AktifMi, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        await UpsertBatchAsync(url, key, token, "veresiye_kisi", push);
    }

    private async Task SyncVeresiyeHareketAsync(SQLite.SQLiteAsyncConnection db, string url, string key, string token, string isl)
    {
        var kisiler = await db.Table<VeresiyeKisi>().ToListAsync();
        var kIdToS = kisiler.ToDictionary(x => x.Id, x => x.SyncId);
        var kSToId = kisiler.ToDictionary(x => x.SyncId, x => x.Id);

        var locals = await db.Table<VeresiyeHareket>().ToListAsync();
        foreach (var l in locals) { if (string.IsNullOrWhiteSpace(l.SyncId)) { l.SyncId = Guid.NewGuid().ToString("N"); await db.UpdateAsync(l); } }
        var remotes = await GetArrayAsync(url, key, token, $"veresiye_hareket?isletme_id=eq.{Uri.EscapeDataString(isl)}");
        var localBySync = locals.ToDictionary(x => x.SyncId);
        var remoteBySync = new Dictionary<string, DateTime>();

        foreach (var n in remotes)
        {
            var r = n!.AsObject();
            string sid = Str(r, "sync_id");
            var rDt = Utc(r, "guncellenme_tarihi");
            remoteBySync[sid] = rDt;
            if (!kSToId.TryGetValue(Str(r, "veresiye_kisi_sync_id"), out int kId)) continue;
            if (!localBySync.TryGetValue(sid, out var loc))
                await db.InsertAsync(new VeresiyeHareket { SyncId = sid, Tarih = Str(r, "tarih"), VeresiyeKisiId = kId, Tur = Str(r, "tur"), Tutar = Dec(r, "tutar"), Not = Str(r, "not_metni"), GuncellenmeTarihi = rDt });
            else if (rDt > ToUtc(loc.GuncellenmeTarihi).AddSeconds(1))
            {
                loc.Tarih = Str(r, "tarih"); loc.VeresiyeKisiId = kId; loc.Tur = Str(r, "tur"); loc.Tutar = Dec(r, "tutar"); loc.Not = Str(r, "not_metni"); loc.GuncellenmeTarihi = rDt;
                await db.UpdateAsync(loc);
            }
        }
        var push = new JsonArray();
        foreach (var l in locals)
        {
            if (!kIdToS.TryGetValue(l.VeresiyeKisiId, out var kS)) continue;
            if (!remoteBySync.TryGetValue(l.SyncId, out var rDt) || ToUtc(l.GuncellenmeTarihi) > rDt.AddSeconds(1))
                push.Add(new JsonObject { ["sync_id"] = l.SyncId, ["isletme_id"] = isl, ["tarih"] = l.Tarih, ["veresiye_kisi_sync_id"] = kS, ["tur"] = l.Tur, ["tutar"] = l.Tutar, ["not_metni"] = l.Not, ["guncellenme_tarihi"] = ToUtc(l.GuncellenmeTarihi).ToString("O") });
        }
        await UpsertBatchAsync(url, key, token, "veresiye_hareket", push);
    }
}
