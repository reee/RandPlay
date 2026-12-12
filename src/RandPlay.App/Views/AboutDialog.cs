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

        var details = new StackPanel { Spacing = 8 };
        details.Children.Add(Line(AppInfo.ProductName, classes: "display"));
        details.Children.Add(Line(localization[LocKeys.AboutText], wrap: true));
        details.Children.Add(Meta(localization.Format(LocKeys.AboutVersion, version)));
        if (isPortable)
        {
            details.Children.Add(Meta(localization[LocKeys.AboutPortable]));
        }

        details.Children.Add(Meta(localization[LocKeys.AboutThirdParty], wrap: true, topMargin: 12));

        Window window = DialogWindow.Create(owner, localization[LocKeys.AboutTitle], 460, details, close);
        close.Click += (_, _) => window.Close();
        return window;
    }

    private static TextBlock Line(string text, bool wrap = false, double topMargin = 0, string? classes = null)
    {
        var block = new TextBlock
        {
            Text = text,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Margin = new Thickness(0, topMargin, 0, 0),
        };
        if (classes is not null)
        {
            block.Classes.Add(classes);
        }

        return block;
    }

    // 版本、便携模式与第三方说明都是次要信息，用 .meta 类取字号与颜色（功能规格 §7.7）。
    private static TextBlock Meta(string text, bool wrap = false, double topMargin = 0)
        => Line(text, wrap, topMargin, classes: "meta");
}
