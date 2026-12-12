using Avalonia.Controls;
using RandPlay.App.Localization;
using RandPlay.App.Views;

namespace RandPlay.App.Services;

/// <summary>需要用户注意或决定的对话框。界面层实现它，ViewModel 不直接接触窗口。</summary>
public interface IDialogs
{
    /// <summary>显示一条错误信息，用户关闭后返回。</summary>
    Task ShowErrorAsync(string message);

    /// <summary>显示需要用户决定的问题。返回 <c>true</c> 表示用户选择继续。</summary>
    Task<bool> ConfirmAsync(string title, string message);
}

/// <summary>基于窗口的实现：对话框以主窗口为所有者，居中显示（功能规格 §7.4）。</summary>
public sealed class WindowDialogs(Window owner, LocalizationService localization) : IDialogs
{
    public Task ShowErrorAsync(string message)
        => MessageDialog.ShowErrorAsync(owner, localization, message);

    public Task<bool> ConfirmAsync(string title, string message)
        => MessageDialog.ConfirmAsync(owner, localization, title, message);
}
