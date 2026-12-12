using Avalonia.Controls;
using Avalonia.Interactivity;
using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.App.ViewModels;
using RandPlay.Core.Settings;

namespace RandPlay.App.Views;

/// <summary>设置对话框（功能规格 §5.6、§7.3）：模态，在主窗口居中。</summary>
public partial class SettingsWindow : Window
{
    public SettingsWindow(SettingsService settings, LocalizationService localization)
    {
        InitializeComponent();

        var viewModel = new SettingsViewModel(settings, localization, new StorageProviderPickers(this));
        viewModel.Applied += (_, _) => Close();
        DataContext = viewModel;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // FR-3.1：没有文件夹时主窗口会把用户带到这里，焦点直接落在文件夹输入框。
        FolderBox.Focus();
    }

    // UI-6：取消（点击或 Esc）丢掉草稿并关闭对话框。
    private void OnCancelClick(object? sender, RoutedEventArgs e)
        => Close();

    protected override void OnClosed(EventArgs e)
    {
        // 取消或关闭都只是丢掉草稿；选项不再需要跟着语言变化，解除订阅。
        (DataContext as SettingsViewModel)?.Dispose();
        base.OnClosed(e);
    }
}
