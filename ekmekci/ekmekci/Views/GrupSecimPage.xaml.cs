using ekmekci.Helpers;
using ekmekci.Services;
using Microsoft.Maui.Controls.Shapes;

namespace ekmekci.Views;

public partial class GrupSecimPage : ContentPage
{
    private bool _gecisYapiliyor;

    public GrupSecimPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _gecisYapiliyor = false;
        await GruplariYukleAsync();
    }

    private async Task GruplariYukleAsync()
    {
        var gruplar = await DatabaseService.Instance.MusteriGruplariniGetirAsync();
        var musteriler = await DatabaseService.Instance.MusterileriGetirAsync(sadeceAktif: true);

        GrupListesiContainer.Children.Clear();

        GrupListesiContainer.Children.Add(GrupKartiOlustur(
            "Tüm Gruplar",
            $"{musteriler.Count} aktif dükkanın tamamı",
            "📋",
            "Tüm Gruplar",
            anaKartMi: true));

        foreach (var grup in gruplar)
        {
            int adet = musteriler.Count(m => m.GrupId == grup.Id);
            GrupListesiContainer.Children.Add(GrupKartiOlustur(
                grup.Ad,
                $"{adet} aktif dükkan",
                "🚚",
                grup.Ad,
                anaKartMi: false));
        }
    }

    private Border GrupKartiOlustur(string baslik, string altBaslik, string ikon, string grupAdi, bool anaKartMi)
    {
        var kart = new Border
        {
            BackgroundColor = anaKartMi ? Color.FromArgb("#1976D2") : Color.FromArgb("#191C22"),
            Stroke = anaKartMi ? Color.FromArgb("#42A5F5") : Color.FromArgb("#2A2F3A"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            Padding = new Thickness(16, 14),
            MinimumHeightRequest = anaKartMi ? 80 : 74
        };

        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            ColumnSpacing = 14,
            VerticalOptions = LayoutOptions.Center
        };

        grid.Add(new Border
        {
            WidthRequest = 44,
            HeightRequest = 44,
            BackgroundColor = anaKartMi ? Color.FromArgb("#2B8AE8") : Color.FromArgb("#222731"),
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            VerticalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = ikon,
                FontSize = 20,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            }
        }, 0, 0);

        var yaziStack = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
        yaziStack.Children.Add(new Label
        {
            Text = baslik,
            TextColor = Color.FromArgb("#F5F7FA"),
            FontSize = anaKartMi ? 17 : 16,
            FontAttributes = FontAttributes.Bold
        });
        yaziStack.Children.Add(new Label
        {
            Text = altBaslik,
            TextColor = anaKartMi ? Color.FromArgb("#DCEEFF") : Color.FromArgb("#9AA3B2"),
            FontSize = 12.5
        });
        grid.Add(yaziStack, 1, 0);

        grid.Add(new Label
        {
            Text = "›",
            TextColor = anaKartMi ? Colors.White : Color.FromArgb("#6B7485"),
            FontSize = 24,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center
        }, 2, 0);

        kart.Content = grid;

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (s, e) =>
        {
            if (_gecisYapiliyor) return;
            _gecisYapiliyor = true;
            try
            {
                await UiAnimasyon.TiklamaEfektiAsync(kart);
                await Shell.Current.GoToAsync($"{nameof(GunlukTabloPage)}?grupAdi={Uri.EscapeDataString(grupAdi)}");
            }
            finally
            {
                _gecisYapiliyor = false;
            }
        };
        kart.GestureRecognizers.Add(tap);
        UiAnimasyon.HoverEkle(kart);

        return kart;
    }
}
