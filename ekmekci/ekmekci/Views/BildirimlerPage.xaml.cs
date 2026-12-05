using System.Globalization;
using ekmekci.Helpers;
using ekmekci.Models;
using ekmekci.Services;
using Microsoft.Maui.Controls.Shapes;

namespace ekmekci.Views;

public partial class BildirimlerPage : ContentPage
{
    private static readonly CultureInfo TrKultur = new("tr-TR");
    private bool _sadeceKritikSekme = true;
    private bool _filtreYukleniyor;
    private int _gosterimLimiti = 80;
    private List<DegisiklikBildirimi> _tumKayitlar = [];

    public BildirimlerPage()
    {
        InitializeComponent();
        PickerModul.ItemsSource = new List<string> { "Tüm Modüller", "Servis", "AnaKasa", "Sistem" };
        PickerModul.SelectedIndex = 0;

        PickerTarihAralik.ItemsSource = new List<string> { "Son 90 Gün", "Bugün", "Son 7 Gün", "Son 30 Gün" };
        PickerTarihAralik.SelectedIndex = 0;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!await DatabaseService.Instance.PatronMuAsync())
        {
            await Shell.Current.GoToAsync("//MainPage");
            return;
        }
        await VeriyiYukleVeCizAsync();
    }

    private void OnSekmeKritikClicked(object? sender, EventArgs e)
    {
        _sadeceKritikSekme = true;
        _gosterimLimiti = 80;
        SekmeGorunumGuncelle();
        ListeyiCiz();
    }

    private void OnSekmeTumLogClicked(object? sender, EventArgs e)
    {
        _sadeceKritikSekme = false;
        _gosterimLimiti = 80;
        SekmeGorunumGuncelle();
        ListeyiCiz();
    }

    private void SekmeGorunumGuncelle()
    {
        BtnSekmeKritik.BackgroundColor = Color.FromArgb(_sadeceKritikSekme ? "#C87008" : "#222731");
        BtnSekmeKritik.TextColor = _sadeceKritikSekme ? Colors.White : Color.FromArgb("#9AA3B2");

        BtnSekmeTumLog.BackgroundColor = Color.FromArgb(!_sadeceKritikSekme ? "#1976D2" : "#222731");
        BtnSekmeTumLog.TextColor = !_sadeceKritikSekme ? Colors.White : Color.FromArgb("#9AA3B2");
    }

    private void OnFiltreDegisti(object? sender, EventArgs e)
    {
        if (_filtreYukleniyor) return;
        _gosterimLimiti = 80;
        ListeyiCiz();
    }

    private async Task VeriyiYukleVeCizAsync()
    {
        _tumKayitlar = await DatabaseService.Instance.BildirimleriGetirAsync();

        _filtreYukleniyor = true;
        try
        {
            string? oncekiKisi = PickerKisi.SelectedItem?.ToString();
            var kisiler = new List<string> { "Tüm Kişiler" };
            kisiler.AddRange(_tumKayitlar
                .Select(x => string.IsNullOrWhiteSpace(x.YapanKisi) ? "Patron" : x.YapanKisi)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(x => x));
            PickerKisi.ItemsSource = kisiler;
            int idx = !string.IsNullOrWhiteSpace(oncekiKisi) ? kisiler.IndexOf(oncekiKisi) : 0;
            PickerKisi.SelectedIndex = idx >= 0 ? idx : 0;
        }
        finally
        {
            _filtreYukleniyor = false;
        }

        SekmeGorunumGuncelle();
        ListeyiCiz();
    }

    private void ListeyiCiz()
    {
        int okunmamisKritik = _tumKayitlar.Count(x => x.KritikMi && !x.OkunduMu);
        LblBildirimBaslik.Text = okunmamisKritik > 0
            ? $"Bildirimler ({okunmamisKritik} yeni kritik)"
            : $"Bildirimler & Günlük ({_tumKayitlar.Count})";

        BtnSekmeKritik.Text = okunmamisKritik > 0
            ? $"Kritik Uyarılar ({okunmamisKritik})"
            : $"Kritik Uyarılar ({_tumKayitlar.Count(x => x.KritikMi)})";
        BtnSekmeTumLog.Text = $"Tüm Günlük ({_tumKayitlar.Count})";

        IEnumerable<DegisiklikBildirimi> filtreli = _tumKayitlar;

        if (_sadeceKritikSekme)
            filtreli = filtreli.Where(x => x.KritikMi);

        string seciliKisi = PickerKisi.SelectedItem?.ToString() ?? "Tüm Kişiler";
        if (seciliKisi != "Tüm Kişiler")
            filtreli = filtreli.Where(x => string.Equals(x.YapanKisi, seciliKisi, StringComparison.CurrentCultureIgnoreCase));

        string seciliModul = PickerModul.SelectedItem?.ToString() ?? "Tüm Modüller";
        if (seciliModul != "Tüm Modüller")
            filtreli = filtreli.Where(x => string.Equals(x.Modul, seciliModul, StringComparison.OrdinalIgnoreCase));

        string seciliDonem = PickerTarihAralik.SelectedItem?.ToString() ?? "Son 90 Gün";
        DateTime? baslangic = seciliDonem switch
        {
            "Bugün" => DateTime.Today,
            "Son 7 Gün" => DateTime.Today.AddDays(-7),
            "Son 30 Gün" => DateTime.Today.AddDays(-30),
            _ => DateTime.Today.AddDays(-90)
        };
        if (baslangic.HasValue)
            filtreli = filtreli.Where(x => x.IslemTarihi >= baslangic.Value);

        string arama = EntryArama?.Text?.Trim() ?? "";
        if (!string.IsNullOrWhiteSpace(arama))
        {
            filtreli = filtreli.Where(x =>
                (x.Baslik?.Contains(arama, StringComparison.CurrentCultureIgnoreCase) ?? false) ||
                (x.YapanKisi?.Contains(arama, StringComparison.CurrentCultureIgnoreCase) ?? false) ||
                (x.Kategori?.Contains(arama, StringComparison.CurrentCultureIgnoreCase) ?? false) ||
                (x.EskiDeger?.Contains(arama, StringComparison.CurrentCultureIgnoreCase) ?? false) ||
                (x.YeniDeger?.Contains(arama, StringComparison.CurrentCultureIgnoreCase) ?? false));
        }

        var eslesen = filtreli.ToList();
        LblFiltreOzet.Text = $"{eslesen.Count} kayıt bulundu • Son 90 gün otomatik saklanır";

        BildirimListesiContainer.Children.Clear();

        if (eslesen.Count == 0)
        {
            BildirimListesiContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#191C22"),
                Stroke = Color.FromArgb("#2A2F3A"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(20, 28),
                Content = new Label
                {
                    Text = _sadeceKritikSekme
                        ? "Filtreye uygun kritik bildirim yok.\nGeçmiş gün değişiklikleri, fiyat/zam ve küsürat silme işlemleri burada görünür."
                        : "Filtreye uygun işlem kaydı bulunamadı.",
                    TextColor = Color.FromArgb("#8A94A6"),
                    FontSize = 13,
                    HorizontalTextAlignment = TextAlignment.Center
                }
            });
            return;
        }

        foreach (var b in eslesen.Take(_gosterimLimiti))
        {
            string hedefTarihMetin = DateTime.TryParseExact(b.HedefTarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var hdt)
                ? hdt.ToString("dd MMMM yyyy", TrKultur)
                : b.HedefTarih;

            bool yeniKritik = b.KritikMi && !b.OkunduMu;
            var kart = new Border
            {
                BackgroundColor = yeniKritik ? Color.FromArgb("#211E17") : Color.FromArgb("#161920"),
                Stroke = yeniKritik ? Color.FromArgb("#C87008") : Color.FromArgb("#2A2F3A"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(14, 10)
            };

            var stack = new VerticalStackLayout { Spacing = 5 };

            var ust = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 8
            };

            var solEtiket = new HorizontalStackLayout { Spacing = 6 };
            if (yeniKritik)
            {
                solEtiket.Children.Add(new Border
                {
                    BackgroundColor = Color.FromArgb("#C87008"),
                    StrokeThickness = 0,
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Padding = new Thickness(6, 2),
                    VerticalOptions = LayoutOptions.Center,
                    Content = new Label { Text = "YENİ", TextColor = Colors.White, FontSize = 10, FontAttributes = FontAttributes.Bold }
                });
            }

            string modulRenk = b.Modul == "AnaKasa" ? "#1E3A2F" : "#262D3B";
            string modulYazi = b.Modul == "AnaKasa" ? "#81C784" : "#90CAF9";
            solEtiket.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb(modulRenk),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                Padding = new Thickness(7, 2),
                VerticalOptions = LayoutOptions.Center,
                Content = new Label { Text = b.Kategori, TextColor = Color.FromArgb(modulYazi), FontSize = 10.5, FontAttributes = FontAttributes.Bold }
            });

            string rolEtiket = string.IsNullOrWhiteSpace(b.Rol) ? "" : $" ({b.Rol})";
            solEtiket.Children.Add(new Label
            {
                Text = $"{b.YapanKisi}{rolEtiket} • {b.IslemTarihi:dd.MM HH:mm}",
                TextColor = Color.FromArgb("#9AA3B2"),
                FontSize = 11.5,
                VerticalOptions = LayoutOptions.Center
            });

            var btnSil = new Button
            {
                Text = "✕",
                BackgroundColor = Color.FromArgb("#3D1C22"),
                TextColor = Color.FromArgb("#F28B82"),
                FontSize = 11,
                WidthRequest = 28,
                HeightRequest = 24,
                Padding = 0,
                CornerRadius = 7
            };
            btnSil.Clicked += async (s, e) =>
            {
                await DatabaseService.Instance.BildirimSilAsync(b.Id);
                SupabaseSyncService.Instance.ArkaPlandaEsitle();
                await VeriyiYukleVeCizAsync();
            };

            ust.Add(solEtiket, 0, 0);
            ust.Add(btnSil, 1, 0);
            stack.Add(ust);

            stack.Add(new Label
            {
                Text = $"{b.Baslik}  ({hedefTarihMetin})",
                TextColor = Color.FromArgb("#F5F7FA"),
                FontSize = 13.5,
                FontAttributes = FontAttributes.Bold
            });

            stack.Add(new Label
            {
                Text = $"{b.EskiDeger}  →  {b.YeniDeger}",
                TextColor = b.KritikMi ? Color.FromArgb("#FFCC80") : Color.FromArgb("#CFD8DC"),
                FontSize = 12.5,
                FontAttributes = b.KritikMi ? FontAttributes.Bold : FontAttributes.None
            });

            if (yeniKritik)
            {
                var tap = new TapGestureRecognizer();
                tap.Tapped += async (s, e) =>
                {
                    await DatabaseService.Instance.BildirimOkunduIsaretleAsync(b.Id);
                    SupabaseSyncService.Instance.ArkaPlandaEsitle();
                    await VeriyiYukleVeCizAsync();
                };
                kart.GestureRecognizers.Add(tap);
            }

            kart.Content = stack;
            BildirimListesiContainer.Children.Add(kart);
        }

        if (eslesen.Count > _gosterimLimiti)
        {
            var btnDahaFazla = new Button
            {
                Text = $"Daha Fazla Göster ({eslesen.Count - _gosterimLimiti} kayıt daha)",
                BackgroundColor = Color.FromArgb("#222731"),
                TextColor = Color.FromArgb("#90CAF9"),
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 42,
                CornerRadius = 12
            };
            btnDahaFazla.Clicked += (s, e) =>
            {
                _gosterimLimiti += 80;
                ListeyiCiz();
            };
            BildirimListesiContainer.Children.Add(btnDahaFazla);
        }
    }

    private async void OnEsitleClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        var (ok, msg) = await SupabaseSyncService.Instance.EsitleAsync();
        await VeriyiYukleVeCizAsync();
        if (!ok)
            await DisplayAlertAsync("Eşitleme", msg, "Tamam");
    }

    private async void OnTumunuOkuClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        await DatabaseService.Instance.TumBildirimleriOkunduYapAsync();
        SupabaseSyncService.Instance.ArkaPlandaEsitle();
        await VeriyiYukleVeCizAsync();
    }
}
