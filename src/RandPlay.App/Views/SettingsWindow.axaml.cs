using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.App.ViewModels;
using RandPlay.Core.Settings;

namespace RandPlay.App.Views;

/// <summary>设置对话框（功能规格 §5.6、§7.3）：模态，在主窗口居中。</summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;

    public SettingsWindow(SettingsService settings, LocalizationService localization)
    {
        InitializeComponent();

        _viewModel = new SettingsViewModel(settings, localization, new StorageProviderPickers(this));
        _viewModel.Applied += (_, _) => Close();
        DataContext = _viewModel;

        // UI-6：在文本输入框里按回车也要触发"确定"。Avalonia 的默认按钮只在它自己获得焦点时响应回车，
        // 所以在隧道阶段截住文本框里的回车；下拉框展开时回车用于选中，不在此列。
        // 注意：中文输入法在组合状态下会把回车报成 Key.ImeProcessed，那种情况这里同样收不到。
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // FR-3.1：没有文件夹时主窗口会把用户带到这里，焦点直接落在文件夹输入框。
        FolderBox.Focus();
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.Handled || e.Source is not TextBox)
        {
            return;
        }

        if (_viewModel.ApplyCommand.CanExecute(null))
        {
            e.Handled = true;
            _viewModel.ApplyCommand.Execute(null);
        }
    }

    // UI-6：取消（点击或 Esc）丢掉草稿并关闭对话框。
    private void OnCancelClick(object? sender, RoutedEventArgs e)
        => Close();

    protected override void OnClosed(EventArgs e)
    {
        // 取消或关闭都只是丢掉草稿；选项不再需要跟着语言变化，解除订阅。
        _viewModel.Dispose();
        base.OnClosed(e);
    }
}
