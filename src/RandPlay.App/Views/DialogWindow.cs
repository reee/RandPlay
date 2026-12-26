using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace RandPlay.App.Views;

/// <summary>
/// 用代码搭建的对话框共用的外观（功能规格 §7.4、OP-1）：宽度固定、高度随内容、
/// 不可调整大小；内容依次竖排，与窗口边框留出相同的空白。
/// 底色与正文字号来自 AppStyles.axaml 里的 Window 样式，这里不重复设置。
/// </summary>
internal static class DialogWindow
{
    /// <summary>
    /// <paramref name="owner"/> 有值时继承它的图标、在它上面居中，并且不出现在任务栏；
    /// 没有时这个窗口自己就是主窗口：在屏幕上居中，并且出现在任务栏里。
    /// </summary>
    public static Window Create(Window? owner, string title, double width, params Control[] content)
    {
        bool isMainWindow = owner is null;

        var panel = new StackPanel { Margin = new Thickness(24), Spacing = 20 };
        panel.Children.AddRange(content);

        return new Window
        {
            Icon = owner?.Icon,
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            // 模态对话框不提供最小化：它归属主窗口，最小化后只会剩下一个孤立的窗口按钮。
            CanMinimize = isMainWindow,
            // 固定尺寸的对话框同样不提供最大化。
            CanMaximize = false,
            ShowInTaskbar = isMainWindow,
            WindowStartupLocation = isMainWindow
                ? WindowStartupLocation.CenterScreen
                : WindowStartupLocation.CenterOwner,
            Content = panel,
        };
    }
}
