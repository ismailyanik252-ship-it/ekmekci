using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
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
    public string YamaUrl { get; init; } = string.Empty;
    public string YamaSha256 { get; init; } = string.Empty;
    public string Notlar { get; init; } = string.Empty;
    public bool ZorunluMu { get; init; }
    public string? HataMesaji { get; init; }
}

public sealed class GuncellemeService
{
    private static GuncellemeService? _instance;
    public static GuncellemeService Instance => _instance ??= new GuncellemeService();

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly HttpClient _downloadHttp = new() { Timeout = TimeSpan.FromMinutes(2) };
    private bool _otomatikKontrolYapildi;
    private bool _uyariGosterildi;
    private volatile bool _yamaCalisiyor;

    public GuncellemeBilgi? SonBilgi { get; private set; }

    public GuncellemeService()
    {
        _downloadHttp.DefaultRequestHeaders.UserAgent.ParseAdd("EkmekciUpdater/1.0");
    }

#if TEST_KLON
    public static bool TestKlonuMu => true;
#else
    public static bool TestKlonuMu => false;
#endif

    public static string PlatformKodu
    {
        get
        {
#if ANDROID
            const string temel = "android";
#elif WINDOWS
            const string temel = "windows";
#elif IOS
            const string temel = "ios";
#elif MACCATALYST
            const string temel = "maccatalyst";
#else
            const string temel = "windows";
#endif
            return TestKlonuMu ? temel + "_test" : temel;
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
                return string.IsNullOrWhiteSpace(v) ? "1.3" : v;
            }
            catch
            {
                return "1.3";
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
            return 4;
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
            string yamaUrl = obj["yama_url"]?.GetValue<string>()?.Trim() ?? string.Empty;
            string yamaSha256 = obj["yama_sha256"]?.GetValue<string>()?.Trim() ?? string.Empty;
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
                YamaUrl = yamaUrl,
                YamaSha256 = yamaSha256,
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

    private static readonly string[] GuvenliIndirmeHostlari =
    [
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
        "raw.githubusercontent.com",
        "dbqeygnlfpqsvtocwjjq.supabase.co"
    ];

    public static bool GecerliHttpLinkiMi(string? link, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(link) || !Uri.TryCreate(link, UriKind.Absolute, out var parsed))
            return false;

        // GÜVENLİK: Yalnızca HTTPS ve resmi/güvenilir yayın alan adlarına izin ver
        if (parsed.Scheme != Uri.UriSchemeHttps)
            return false;

        string host = parsed.Host.ToLowerInvariant();
        if (!GuvenliIndirmeHostlari.Any(h => host == h || host.EndsWith("." + h, StringComparison.Ordinal)))
            return false;

        uri = parsed;
        return true;
    }

    public async Task GuncellemeDiyaloguGosterAsync(Page sayfa, GuncellemeBilgi bilgi, Action<string>? durumBildir = null)
    {
        string notMetni = string.IsNullOrWhiteSpace(bilgi.Notlar)
            ? ""
            : $"\n\nYenilikler:\n{bilgi.Notlar}";

#if WINDOWS
        if (GecerliHttpLinkiMi(bilgi.YamaUrl, out var yamaUri) && yamaUri != null)
        {
            string mesaj = $"Mevcut sürüm: v{bilgi.MevcutSurumAdi} (Build {bilgi.MevcutSurumKodu})\nYeni sürüm: v{bilgi.YeniSurumAdi} (Build {bilgi.YeniSurumKodu}){notMetni}\n\nSadece değişen dosyalar (~2 MB) otomatik indirilip uygulanacak ve uygulama birkaç saniye içinde yeniden açılacaktır. Verileriniz silinmez.";
            bool onayla = bilgi.ZorunluMu
                ? await sayfa.DisplayAlertAsync("Zorunlu Hızlı Güncelleme", mesaj, "Şimdi Güncelle", "Kapat")
                : await sayfa.DisplayAlertAsync("Yeni Güncelleme Mevcut", mesaj, "Hızlı Güncelle (~2 MB)", "Sonra");

            if (onayla)
                await WindowsHizliYamaUygulaAsync(sayfa, bilgi, yamaUri, durumBildir);
            return;
        }
#endif

        if (GecerliHttpLinkiMi(bilgi.IndirmeUrl, out var uri) && uri != null)
        {
            string mesaj = $"Mevcut sürüm: v{bilgi.MevcutSurumAdi} (Build {bilgi.MevcutSurumKodu})\nYeni sürüm: v{bilgi.YeniSurumAdi} (Build {bilgi.YeniSurumKodu}){notMetni}\n\nVerileriniz ve oturumunuz silinmeden doğrudan güncelleyebilirsiniz.";
            bool indir = bilgi.ZorunluMu
                ? await sayfa.DisplayAlertAsync("Zorunlu Güncelleme", mesaj, "Şimdi İndir", "Kapat")
                : await sayfa.DisplayAlertAsync("Yeni Güncelleme Mevcut", mesaj, "Şimdi İndir", "Sonra");

            if (indir)
                await Launcher.Default.OpenAsync(uri);
        }
        else
        {
            bool androidMi = PlatformKodu.StartsWith("android", StringComparison.OrdinalIgnoreCase);
            string dosyaAdi = TestKlonuMu
                ? (androidMi ? "Ekmekci_Test.apk" : "Ekmekci_Test_Windows.zip")
                : (androidMi ? "Ekmekci.apk" : "Ekmekci_Windows.zip");
            string mesaj = $"Mevcut sürüm: v{bilgi.MevcutSurumAdi} (Build {bilgi.MevcutSurumKodu})\nYeni sürüm: v{bilgi.YeniSurumAdi} (Build {bilgi.YeniSurumKodu}){notMetni}\n\nGüncel '{dosyaAdi}' dosyasını yöneticinizden alıp mevcut uygulamanın üzerine kurabilirsiniz (verileriniz silinmez).";
            await sayfa.DisplayAlertAsync("Yeni Güncelleme Mevcut", mesaj, "Tamam");
        }
    }

#if WINDOWS
    private async Task WindowsHizliYamaUygulaAsync(Page sayfa, GuncellemeBilgi bilgi, Uri yamaUri, Action<string>? durumBildir)
    {
        if (_yamaCalisiyor) return;
        _yamaCalisiyor = true;

        try
        {
            durumBildir?.Invoke("Yama paketi indiriliyor (~2 MB)...");

            string tempRoot = Path.Combine(Path.GetTempPath(), $"ekmekci_yama_{Guid.NewGuid():N}");
            string zipYolu = Path.Combine(tempRoot, "yama.zip");
            string icerikKlasoru = Path.Combine(tempRoot, "icerik");
            Directory.CreateDirectory(icerikKlasoru);

            byte[] zipBytes = await _downloadHttp.GetByteArrayAsync(yamaUri);
            if (!string.IsNullOrWhiteSpace(bilgi.YamaSha256))
            {
                string gercekHash = Convert.ToHexString(SHA256.HashData(zipBytes));
                if (!gercekHash.Equals(bilgi.YamaSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Yama paketi SHA-256 güvenlik doğrulamasından geçemedi.");
            }
            await File.WriteAllBytesAsync(zipYolu, zipBytes);

            durumBildir?.Invoke("Yama doğrulanıyor ve hazırlanıyor...");
            ZipFile.ExtractToDirectory(zipYolu, icerikKlasoru, overwriteFiles: true);

            string anaAdi = typeof(GuncellemeService).Assembly.GetName().Name ?? "ekmekci";
            if (!File.Exists(Path.Combine(icerikKlasoru, $"{anaAdi}.dll")))
                throw new InvalidOperationException($"İndirilen yama paketinde {anaAdi}.dll bulunamadı.");

            string uygulamaKlasoru = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string? exeYolu = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exeYolu) || !File.Exists(exeYolu))
                exeYolu = Path.Combine(uygulamaKlasoru, $"{anaAdi}.exe");

            int mevcutPid = Environment.ProcessId;
            string scriptYolu = Path.Combine(Path.GetTempPath(), $"ekmekci_apply_{Guid.NewGuid():N}.ps1");

            static string PsEscape(string s) => s.Replace("'", "''");

            string psIcerik = $@"
$ErrorActionPreference = 'SilentlyContinue'
$pidToWait = {mevcutPid}
$src = '{PsEscape(icerikKlasoru)}'
$dst = '{PsEscape(uygulamaKlasoru)}'
$exe = '{PsEscape(exeYolu)}'
$tmp = '{PsEscape(tempRoot)}'

for ($i = 0; $i -lt 40; $i++) {{
    if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) {{ break }}
    Start-Sleep -Milliseconds 300
}}
Start-Sleep -Milliseconds 400

Copy-Item -Path (Join-Path $src '*') -Destination $dst -Recurse -Force
Start-Process -FilePath $exe -WorkingDirectory $dst
Start-Sleep -Milliseconds 500
Remove-Item -Path $tmp -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue
";
            await File.WriteAllTextAsync(scriptYolu, psIcerik, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            durumBildir?.Invoke("Güncelleme uygulanıyor, uygulama yeniden açılacak...");

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{scriptYolu}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            Process.Start(psi);

            Application.Current?.Quit();
            await Task.Delay(350);
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            durumBildir?.Invoke($"Hızlı yama başarısız: {ex.Message}");
            if (GecerliHttpLinkiMi(bilgi.IndirmeUrl, out var fallbackUri) && fallbackUri != null)
            {
                bool tarayici = await sayfa.DisplayAlertAsync(
                    "Otomatik Yama Başarısız",
                    $"Hızlı yama uygulanamadı:\n{ex.Message}\n\nTarayıcıdan indirmek ister misiniz?",
                    "Tarayıcıda Aç",
                    "İptal");
                if (tarayici)
                    await Launcher.Default.OpenAsync(fallbackUri);
            }
            else
            {
                await sayfa.DisplayAlertAsync("Güncelleme Hatası", $"Hızlı yama uygulanamadı:\n{ex.Message}", "Tamam");
            }
        }
        finally
        {
            _yamaCalisiyor = false;
        }
    }
#endif
}
