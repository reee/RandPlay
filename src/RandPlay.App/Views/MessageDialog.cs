using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RandPlay.App.Localization;

namespace RandPlay.App.Views;

/// <summary>
/// 需要用户注意或决定的模态对话框（功能规格 §7.4）。
/// 内容很简单，直接用代码搭建，不走 XAML。
/// </summary>
internal static class MessageDialog
{
    /// <summary>显示一条错误信息，用户关闭后返回。</summary>
    public static async Task ShowErrorAsync(Window owner, LocalizationService localization, string message)
    {
        var ok = new Button
        {
            Content = localization[LocKeys.CommonOK],
            MinWidth = 88,
            IsDefault = true,
            IsCancel = true,
        };
        // 只有一个动作的对话框，默认按钮用强调色不会产生歧义。
        ok.Classes.Add("accent");

        Window window = Create(owner, localization[LocKeys.ErrorTitle], message, ok);
        ok.Click += (_, _) => window.Close();
        await window.ShowDialog(owner);
    }

    /// <summary>显示需要用户决定的问题。</summary>
    /// <returns>用户选择了"是"为 <c>true</c>；选择"否"或直接关闭对话框都是 <c>false</c>。</returns>
    public static async Task<bool> ConfirmAsync(
        Window owner,
        LocalizationService localization,
        string title,
        string message)
    {
        var yes = new Button
        {
            Content = localization[LocKeys.CommonYes],
            MinWidth = 88,
        };

        // "否"是默认按钮：回车与 Esc 都等同于取消。
        var no = new Button
        {
            Content = localization[LocKeys.CommonNo],
            MinWidth = 88,
            IsDefault = true,
            IsCancel = true,
        };

        Window window = Create(owner, title, message, yes, no);
        bool confirmed = false;
        yes.Click += (_, _) =>
        {
            confirmed = true;
            window.Close();
        };
        no.Click += (_, _) => window.Close();

        await window.ShowDialog(owner);
        return confirmed;
    }

    // 按钮靠右排成一行。IsDefault / IsCancel 只让回车、Esc 作用于按钮；鼠标点击时要自己关闭窗口，
    // 所以每个按钮都由调用方接上 Click。
    private static Window Create(Window owner, string title, string message, params Button[] buttons)
    {
        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        buttonRow.Children.AddRange(buttons);

        return DialogWindow.Create(
            owner,
            title,
            440,
            new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            buttonRow);
    }
}
