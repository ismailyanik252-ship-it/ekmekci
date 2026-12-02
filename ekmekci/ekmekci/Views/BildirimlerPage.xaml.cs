using System.Globalization;
using ekmekci.Helpers;
using ekmekci.Services;
using Microsoft.Maui.Controls.Shapes;

namespace ekmekci.Views;

public partial class BildirimlerPage : ContentPage
{
    private static readonly CultureInfo TrKultur = new("tr-TR");

    public BildirimlerPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!await DatabaseService.Instance.PatronMuAsync())
        {
            await Shell.Current.GoToAsync("//MainPage");
            return;
        }
        await ListeyiYukleVeCizAsync();
    }

    private async Task ListeyiYukleVeCizAsync()
    {
        var bildirimler = await DatabaseService.Instance.BildirimleriGetirAsync();
        int okunmamis = bildirimler.Count(x => !x.OkunduMu);
        LblBildirimBaslik.Text = okunmamis > 0
            ? $"Bildirimler ({okunmamis} yeni)"
            : $"Bildirimler ({bildirimler.Count})";

        BildirimListesiContainer.Children.Clear();

        if (bildirimler.Count == 0)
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
                    Text = "Henüz geçmiş gün değişiklik bildirimi yok.\nServisçi önceki günlerde bir kayıt değiştirdiğinde burada görünür.",
                    TextColor = Color.FromArgb("#8A94A6"),
                    FontSize = 13,
                    HorizontalTextAlignment = TextAlignment.Center
                }
            });
            return;
        }

        foreach (var b in bildirimler)
        {
            string hedefTarihMetin = DateTime.TryParseExact(b.HedefTarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var hdt)
                ? hdt.ToString("dd MMMM yyyy", TrKultur)
                : b.HedefTarih;

            var kart = new Border
            {
                BackgroundColor = b.OkunduMu ? Color.FromArgb("#161920") : Color.FromArgb("#211E17"),
                Stroke = b.OkunduMu ? Color.FromArgb("#2A2F3A") : Color.FromArgb("#C87008"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(14, 12)
            };

            var stack = new VerticalStackLayout { Spacing = 6 };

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
            if (!b.OkunduMu)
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
            solEtiket.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#262D3B"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                Padding = new Thickness(7, 2),
                VerticalOptions = LayoutOptions.Center,
                Content = new Label { Text = b.Kategori, TextColor = Color.FromArgb("#90CAF9"), FontSize = 10.5, FontAttributes = FontAttributes.Bold }
            });
            solEtiket.Children.Add(new Label
            {
                Text = $"{b.YapanKisi} • {b.IslemTarihi:dd.MM HH:mm}",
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
                WidthRequest = 30,
                HeightRequest = 26,
                Padding = 0,
                CornerRadius = 8
            };
            btnSil.Clicked += async (s, e) =>
            {
                await DatabaseService.Instance.BildirimSilAsync(b.Id);
                SupabaseSyncService.Instance.ArkaPlandaEsitle();
                await ListeyiYukleVeCizAsync();
            };

            ust.Add(solEtiket, 0, 0);
            ust.Add(btnSil, 1, 0);
            stack.Add(ust);

            stack.Add(new Label
            {
                Text = $"{b.Baslik}  ({hedefTarihMetin})",
                TextColor = Color.FromArgb("#F5F7FA"),
                FontSize = 14,
                FontAttributes = FontAttributes.Bold
            });

            stack.Add(new Label
            {
                Text = $"{b.EskiDeger}  →  {b.YeniDeger}",
                TextColor = Color.FromArgb("#FFCC80"),
                FontSize = 13,
                FontAttributes = FontAttributes.Bold
            });

            var tap = new TapGestureRecognizer();
            tap.Tapped += async (s, e) =>
            {
                if (!b.OkunduMu)
                {
                    await DatabaseService.Instance.BildirimOkunduIsaretleAsync(b.Id);
                    SupabaseSyncService.Instance.ArkaPlandaEsitle();
                    await ListeyiYukleVeCizAsync();
                }
            };
            kart.GestureRecognizers.Add(tap);

            kart.Content = stack;
            BildirimListesiContainer.Children.Add(kart);
        }
    }

    private async void OnEsitleClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        var (ok, msg) = await SupabaseSyncService.Instance.EsitleAsync();
        await ListeyiYukleVeCizAsync();
        if (!ok)
            await DisplayAlertAsync("Eşitleme", msg, "Tamam");
    }

    private async void OnTumunuOkuClicked(object? sender, EventArgs e)
    {
        await UiAnimasyon.TiklamaEfektiAsync(sender);
        await DatabaseService.Instance.TumBildirimleriOkunduYapAsync();
        SupabaseSyncService.Instance.ArkaPlandaEsitle();
        await ListeyiYukleVeCizAsync();
    }
}
