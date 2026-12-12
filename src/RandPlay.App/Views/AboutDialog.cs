using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RandPlay.App.Localization;
using RandPlay.Core;

namespace RandPlay.App.Views;

/// <summary>"关于 RandPlay"对话框（功能规格 FR-12.1、FR-11.2）。</summary>
internal static class AboutDialog
{
    public static Window Create(
        Window owner,
        LocalizationService localization,
        string version,
        bool isPortable)
    {
        var close = new Button
        {
            Content = localization[LocKeys.CommonClose],
            MinWidth = 88,
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        var details = new StackPanel { Spacing = 6 };
        details.Children.Add(new TextBlock
        {
            Text = AppInfo.ProductName,
            FontSize = 20,
            FontWeight = FontWeight.SemiBold,
        });
        details.Children.Add(Line(localization[LocKeys.AboutText], wrap: true));
        details.Children.Add(Line(localization.Format(LocKeys.AboutVersion, version)));
        if (isPortable)
        {
            details.Children.Add(Line(localization[LocKeys.AboutPortable]));
        }

        details.Children.Add(Line(localization[LocKeys.AboutThirdParty], wrap: true, topMargin: 12));

        Window window = DialogWindow.Create(owner, localization[LocKeys.AboutTitle], 460, details, close);
        close.Click += (_, _) => window.Close();
        return window;
    }

    private static TextBlock Line(string text, bool wrap = false, double topMargin = 0)
        => new()
        {
            Text = text,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Margin = new Thickness(0, topMargin, 0, 0),
        };
}
