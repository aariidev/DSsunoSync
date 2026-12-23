using System.Windows;

namespace ArideevSunoPresence;

internal static class ToastCenter
{
    private static readonly List<ToastNotificationWindow> OpenToasts = [];
    private const double Gap = 10;
    private const double MarginEdge = 18;
    private const int MaxVisibleToasts = 3;

    public static async Task<ToastAction> ShowAsync(Window owner, ToastRequest request)
    {
        while (OpenToasts.Count >= MaxVisibleToasts)
        {
            var oldest = OpenToasts[0];
            OpenToasts.RemoveAt(0);
            _ = oldest.CloseAnimatedAsync(ToastAction.Dismissed);
        }

        var toast = new ToastNotificationWindow(request);
        CopyTheme(owner, toast);
        OpenToasts.Add(toast);
        Reflow();
        toast.Closed += (_, _) =>
        {
            OpenToasts.Remove(toast);
            Reflow();
        };
        return await toast.ShowAsync();
    }

    private static void CopyTheme(Window owner, Window toast)
    {
        foreach (var key in new[]
                 {
                     "PanelFill", "ThemeAccentBrush", "ThemeAccentStrongBrush", "ThemeControlFillBrush",
                     "CardBorderBrush", "PrimaryFill", "ProgressFill"
                 })
        {
            if (owner.Resources[key] is { } resource)
                toast.Resources[key] = resource;
            else if (Application.Current?.Resources[key] is { } appResource)
                toast.Resources[key] = appResource;
        }
    }

    private static void Reflow()
    {
        var workArea = SystemParameters.WorkArea;
        var top = workArea.Top + MarginEdge;
        foreach (var toast in OpenToasts.ToArray())
        {
            toast.Left = workArea.Right - toast.Width - MarginEdge;
            toast.Top = top;
            top += toast.Height + Gap;
        }
    }
}
