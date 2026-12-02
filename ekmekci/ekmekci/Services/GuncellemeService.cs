using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json.Nodes;

namespace ekmekci.Services;

public sealed class GuncellemeBilgi
{
    public bool YeniSurumVar { get; init; }
    public int MevcutSurumKodu { get; init; }
    public string MevcutSurumAdi { get; init; } = "1.0";
    public int YeniSurumKodu { get; init; }
    public string YeniSurumAdi { get; init; } = "1.0";
    public string IndirmeUrl { get; init; } = string.Empty;
    public string Notlar { get; init; } = string.Empty;
    public bool ZorunluMu { get; init; }
    public string? HataMesaji { get; init; }
}

public sealed class GuncellemeService
{
    private static GuncellemeService? _instance;
    public static GuncellemeService Instance => _instance ??= new GuncellemeService();

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private bool _otomatikKontrolYapildi;
    private bool _uyariGosterildi;

    public GuncellemeBilgi? SonBilgi { get; private set; }

    public static string PlatformKodu
    {
        get
        {
#if ANDROID
            return "android";
#elif WINDOWS
            return "windows";
#elif IOS
            return "ios";
#elif MACCATALYST
            return "maccatalyst";
#else
            return "windows";
#endif
        }
    }

    private static string? MetadataOku(string anahtar)
        => typeof(GuncellemeService).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == anahtar)?.Value;

    public static string MevcutSurumAdi
    {
        get
        {
            string? meta = MetadataOku("EkmekciSurumAdi");
            if (!string.IsNullOrWhiteSpace(meta)) return meta;
            try
            {
                string v = AppInfo.Current.VersionString;
                return string.IsNullOrWhiteSpace(v) ? "1.1" : v;
            }
            catch
            {
                return "1.1";
            }
        }
    }

    public static int MevcutSurumKodu
    {
        get
        {
            string? meta = MetadataOku("EkmekciSurumKodu");
            if (int.TryParse(meta, out int metaKod) && metaKod > 0)
                return metaKod;
            try
            {
                string b = AppInfo.Current.BuildString;
                if (int.TryParse(b, out int kod) && kod > 0)
                    return kod;
            }
            catch { }
            return 2;
        }
    }

    public async Task<GuncellemeBilgi> KontrolEtAsync(bool sadeceOturumdaBirKez = false)
    {
        if (sadeceOturumdaBirKez && _otomatikKontrolYapildi && SonBilgi != null)
            return SonBilgi;

        _otomatikKontrolYapildi = true;
        int yerelKod = MevcutSurumKodu;
        string yerelAd = MevcutSurumAdi;

        try
        {
            var ayar = await DatabaseService.Instance.IsletmeAyarGetirAsync();
            string url = string.IsNullOrWhiteSpace(ayar?.SupabaseUrl)
                ? SupabaseSyncService.VarsayilanSupabaseUrl
                : ayar.SupabaseUrl.Trim().TrimEnd('/');
            string key = string.IsNullOrWhiteSpace(ayar?.SupabaseAnonKey)
                ? SupabaseSyncService.VarsayilanSupabaseKey
                : ayar.SupabaseAnonKey.Trim();

            using var req = new HttpRequestMessage(
                HttpMethod.Get,
                $"{url}/rest/v1/uygulama_surum?platform=eq.{PlatformKodu}&select=*");
            req.Headers.Add("apikey", key);
            if (key.Count(c => c == '.') == 2)
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode)
            {
                return new GuncellemeBilgi
                {
                    MevcutSurumKodu = yerelKod,
                    MevcutSurumAdi = yerelAd,
                    HataMesaji = $"Sürüm sunucusuna ulaşılamadı ({(int)res.StatusCode})."
                };
            }

            string json = await res.Content.ReadAsStringAsync();
            var arr = JsonNode.Parse(json)?.AsArray();
            if (arr == null || arr.Count == 0)
            {
                SonBilgi = new GuncellemeBilgi
                {
                    YeniSurumVar = false,
                    MevcutSurumKodu = yerelKod,
                    MevcutSurumAdi = yerelAd,
                    YeniSurumKodu = yerelKod,
                    YeniSurumAdi = yerelAd
                };
                return SonBilgi;
            }

            var obj = arr[0]!.AsObject();
            int uzakKod = obj["surum_kodu"]?.GetValue<int>() ?? yerelKod;
            string uzakAd = obj["surum_adi"]?.GetValue<string>() ?? yerelAd;
            string indirmeUrl = obj["indirme_url"]?.GetValue<string>()?.Trim() ?? string.Empty;
            string notlar = obj["notlar"]?.GetValue<string>()?.Trim() ?? string.Empty;
            bool zorunlu = obj["zorunlu_mu"]?.GetValue<bool>() ?? false;

            SonBilgi = new GuncellemeBilgi
            {
                YeniSurumVar = uzakKod > yerelKod,
                MevcutSurumKodu = yerelKod,
                MevcutSurumAdi = yerelAd,
                YeniSurumKodu = uzakKod,
                YeniSurumAdi = uzakAd,
                IndirmeUrl = indirmeUrl,
                Notlar = notlar,
                ZorunluMu = zorunlu
            };
            return SonBilgi;
        }
        catch (Exception ex)
        {
            return new GuncellemeBilgi
            {
                MevcutSurumKodu = yerelKod,
                MevcutSurumAdi = yerelAd,
                HataMesaji = $"Bağlantı yok veya zaman aşımı: {ex.Message}"
            };
        }
    }

    public bool OtomatikUyariGosterilmeliMi(GuncellemeBilgi bilgi)
    {
        if (!bilgi.YeniSurumVar) return false;
        if (bilgi.ZorunluMu) return true;
        if (_uyariGosterildi) return false;
        _uyariGosterildi = true;
        return true;
    }

    public async Task GuncellemeDiyaloguGosterAsync(Page sayfa, GuncellemeBilgi bilgi)
    {
        string notMetni = string.IsNullOrWhiteSpace(bilgi.Notlar)
            ? ""
            : $"\n\nYenilikler:\n{bilgi.Notlar}";

        bool linkVar = Uri.TryCreate(bilgi.IndirmeUrl, UriKind.Absolute, out var uri)
                       && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

        if (linkVar)
        {
            string mesaj = $"Mevcut sürüm: v{bilgi.MevcutSurumAdi} (Build {bilgi.MevcutSurumKodu})\nYeni sürüm: v{bilgi.YeniSurumAdi} (Build {bilgi.YeniSurumKodu}){notMetni}\n\nVerileriniz ve oturumunuz silinmeden doğrudan güncelleyebilirsiniz.";
            bool indir = bilgi.ZorunluMu
                ? await sayfa.DisplayAlertAsync("Zorunlu Güncelleme", mesaj, "Şimdi İndir", "Kapat")
                : await sayfa.DisplayAlertAsync("Yeni Güncelleme Mevcut", mesaj, "Şimdi İndir", "Sonra");

            if (indir && uri != null)
                await Launcher.Default.OpenAsync(uri);
        }
        else
        {
            string dosyaAdi = PlatformKodu == "android" ? "Ekmekci.apk" : "Ekmekci_Windows.zip";
            string mesaj = $"Mevcut sürüm: v{bilgi.MevcutSurumAdi} (Build {bilgi.MevcutSurumKodu})\nYeni sürüm: v{bilgi.YeniSurumAdi} (Build {bilgi.YeniSurumKodu}){notMetni}\n\nGüncel '{dosyaAdi}' dosyasını yöneticinizden alıp mevcut uygulamanın üzerine kurabilirsiniz (verileriniz silinmez).";
            await sayfa.DisplayAlertAsync("Yeni Güncelleme Mevcut", mesaj, "Tamam");
        }
    }
}
