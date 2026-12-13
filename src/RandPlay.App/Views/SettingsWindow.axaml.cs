using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.App.Startup;
using RandPlay.Core.Settings;
using RandPlay.App.ViewModels;

namespace RandPlay.App.Views;

/// <summary>设置对话框（功能规格 §5.6、§7.3）：模态，在主窗口居中。</summary>
public partial class SettingsWindow : Window
{
    private const int CopyFeedbackMilliseconds = 1500;

    private readonly SettingsViewModel _viewModel;

    public SettingsWindow(AppServices services)
    {
        InitializeComponent();

        _viewModel = new SettingsViewModel(
            services.Settings,
            services.Localization,
            new StorageProviderPickers(this),
            services.Hotkey);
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
        // 录制态下接管所有按键：Esc 取消录制而不是关掉对话框、Backspace 清除而不是编辑文本框（FR-8.4）。
        if (_viewModel.IsRecording)
        {
            HandleRecordingKey(e);
            return;
        }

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

    // 进入录制态时把焦点移到一个稳定可见的输入框上：录制按钮随即隐藏会丢掉它自己的焦点，
    // 焦点留在文本框后，按键仍会在窗口隧道阶段被截获（FR-8.4）。
    private void OnRecordClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => FolderBox.Focus();

    // 把一次按键交给纯判定逻辑（HotkeyRecording），再把结局转成对草稿的改动（功能规格 §5.8.2）。
    private void HandleRecordingKey(KeyEventArgs e)
    {
        // 录制态吞掉全部按键：不让它们冒泡到文本框或触发默认按钮。
        e.Handled = true;

        HotkeyModifiers held = ToModifiers(e.KeyModifiers);
        string keyName = e.Key.ToString();

        switch (HotkeyRecording.Classify(keyName, held))
        {
            case HotkeyRecording.Outcome.Cancel:
                _viewModel.CancelRecording();
                break;
            case HotkeyRecording.Outcome.Clear:
                _viewModel.ClearRecording();
                break;
            case HotkeyRecording.Outcome.Complete:
                if (HotkeyRecording.ToCanonicalName(keyName) is { } canonical)
                {
                    _viewModel.CompleteRecording(held, canonical);
                }

                break;
            case HotkeyRecording.Outcome.Invalid:
                _viewModel.RejectRecordingInvalid();
                break;
        }
    }

    // 复制片段到剪贴板，只有写入成功才短暂显示"已复制"；剪贴板不可用或写入异常时不显示反馈，
    // 走对话框既有的错误横幅（FR-8.16）。async void 里的异常不会被外部观察，必须就地捕获。
    private async void OnCopySnippetClick(object? sender, RoutedEventArgs e)
    {
        IClipboard? clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            // 剪贴板不可用：直接走错误横幅，不必自抛异常再自捕。
            // reason 是给错误文案 {0} 填充的简短技术性说明，不是界面文案，不进附录 B。
            _viewModel.ReportCopySnippetFailed("clipboard unavailable");
            return;
        }

        try
        {
            await clipboard.SetTextAsync(_viewModel.ExternalSnippet);
        }
        catch (Exception exception)
        {
            _viewModel.ReportCopySnippetFailed(exception.Message);
            return;
        }

        _viewModel.BeginCopyFeedback();
        DispatcherTimer.RunOnce(
            () => _viewModel.EndCopyFeedback(),
            TimeSpan.FromMilliseconds(CopyFeedbackMilliseconds));
    }

    private static HotkeyModifiers ToModifiers(KeyModifiers keyModifiers)
    {
        HotkeyModifiers modifiers = HotkeyModifiers.None;
        if ((keyModifiers & KeyModifiers.Control) != 0)
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if ((keyModifiers & KeyModifiers.Shift) != 0)
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if ((keyModifiers & KeyModifiers.Alt) != 0)
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if ((keyModifiers & KeyModifiers.Meta) != 0)
        {
            modifiers |= HotkeyModifiers.Win;
        }

        return modifiers;
    }

    // UI-6：取消（点击或 Esc）关闭对话框；丢掉草稿统一在 OnClosed 里做（Cancel 幂等，不必在此重复）。
    private void OnCancelClick(object? sender, RoutedEventArgs e)
        => Close();

    protected override void OnClosed(EventArgs e)
    {
        // 取消或关闭都只是丢掉草稿；若此前保存失败过，先把设置恢复成打开前的样子（FR-6.3）。
        // “确定”成功时标志已清零，这里不会回滚。之后选项不再需要跟着语言变化，解除订阅。
        _viewModel.Cancel();
        _viewModel.Dispose();
        base.OnClosed(e);
    }
}
