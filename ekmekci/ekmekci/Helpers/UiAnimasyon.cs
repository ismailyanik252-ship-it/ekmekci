namespace ekmekci.Helpers;

public static class UiAnimasyon
{
    public static async Task TiklamaEfektiAsync(object? sender)
    {
        if (sender is not VisualElement view) return;

        await Task.WhenAll(
            view.ScaleToAsync(0.97, 65, Easing.CubicOut),
            view.FadeToAsync(0.86, 65, Easing.CubicOut));

        await Task.WhenAll(
            view.ScaleToAsync(1.0, 85, Easing.CubicIn),
            view.FadeToAsync(1.0, 85, Easing.CubicIn));
    }

    public static void HoverEkle(View view)
    {
        var pointer = new PointerGestureRecognizer();
        pointer.PointerEntered += async (s, e) => await view.ScaleToAsync(1.01, 100, Easing.CubicOut);
        pointer.PointerExited += async (s, e) => await view.ScaleToAsync(1.0, 100, Easing.CubicOut);
        view.GestureRecognizers.Add(pointer);
    }
}
