using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using RandPlay.App.Services;
using RandPlay.App.Startup;
using RandPlay.App.ViewModels;

namespace RandPlay.App.Views;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private ScrollBar? _recentFilesScrollBar;

    public MainWindow(AppServices services)
    {
        InitializeComponent();

        // 对话框需要窗口作宿主，所以在这里装配；其余依赖全部来自服务集合。
        _services = services;
        ViewModel = new MainViewModel(services, new WindowDialogs(this, services.Localization));
        DataContext = ViewModel;

        ViewModel.SettingsRequested += OnSettingsRequested;
        Activated += OnWindowActivated;
        RecentFilesList.LayoutUpdated += OnRecentFilesLayoutUpdated;
    }

    public MainViewModel ViewModel { get; }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // 启动序列第 8 步：带 --open-random 启动且本进程就是运行中的实例时，先把请求排队，
        // 由 InitializeAsync 在索引载入后执行一次“打开随机文件”（功能规格 FR-9.5）。
        // 必须在 InitializeAsync 之前排队：索引未载入时的后台触发只记标志，不打开。
        // 这是命令行后台触发，失败只进状态栏（FR-4.6）。
        if (StartupOptions.Parsed?.OpenRandom ?? false)
        {
            ViewModel.QueueBackgroundOpen();
        }

        // 启动序列第 6 步：载入索引并判定状态（功能规格 §8.2）。
        await ViewModel.InitializeAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        ViewModel.Dispose();
        base.OnClosed(e);
    }

    // 设置（功能规格 §7.2）：按钮行最左侧的齿轮是唯一入口。

    private async void OnOpenSettingsClick(object? sender, RoutedEventArgs e)
        => await OpenSettingsAsync();

    // 没有文件夹时由 ViewModel 请求打开设置对话框（FR-3.1）。
    private async void OnSettingsRequested(object? sender, EventArgs e)
        => await OpenSettingsAsync();

    private async Task OpenSettingsAsync()
    {
        var settings = new SettingsWindow(_services);
        await settings.ShowDialog(this);
    }

    // 最近打开列表（功能规格 FR-5.5、FR-5.6、UI-12）

    // 回到窗口时重新检查文件是否还在，失效的条目及时置灰。存在性检查在后台线程做，
    // 不在界面线程上逐条探测磁盘（异步失败进跟踪日志）。
    private void OnWindowActivated(object? sender, EventArgs e)
        => ViewModel.RefreshRecentFilesAsync().Observe();

    // 右键单击时先选中被点击的项，再显示菜单。
    private void OnRecentFilesPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(RecentFilesList).Properties.IsRightButtonPressed)
        {
            return;
        }

        if (ItemFrom(e.Source) is RecentFileItem item)
        {
            ViewModel.SelectedRecentFile = item;
        }
    }

    // 文件夹路径列上双击打开所在文件夹（§5.10）；文件名列上双击打开文件（FR-5.5）。
    // 两个处理器都标记已处理，所以事件不会再冒泡到列表上。
    private void OnRecentFileNameDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (ItemFrom(e.Source) is { } item)
        {
            e.Handled = true;
            if (ViewModel.OpenRecentFileCommand.CanExecute(item))
            {
                ViewModel.OpenRecentFileCommand.ExecuteAsync(item).Observe();
            }
        }
    }

    private void OnRecentFolderDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (ItemFrom(e.Source) is { } item)
        {
            e.Handled = true;
            if (ViewModel.OpenContainingFolderCommand.CanExecute(item))
            {
                ViewModel.OpenContainingFolderCommand.ExecuteAsync(item).Observe();
            }
        }
    }

    private void OnRecentFilesKeyDown(object? sender, KeyEventArgs e)
    {
        RecentFileItem? item = ViewModel.SelectedRecentFile;
        switch (e.Key)
        {
            case Key.Return when item is not null:
                e.Handled = true;
                if (ViewModel.OpenRecentFileCommand.CanExecute(item))
                {
                    ViewModel.OpenRecentFileCommand.ExecuteAsync(item).Observe();
                }
                break;
            case Key.Delete when item is not null:
                e.Handled = true;
                ViewModel.RemoveRecentFileCommand.Execute(item);
                break;
        }
    }

    // 事件源是被点中的文字，向上找到它所在的行，再取出这一行绑定的数据。
    private RecentFileItem? ItemFrom(object? source)
        => source is Visual visual
            && visual.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: RecentFileItem item }
            ? item
            : null;

    // 表头要与列表的每一行对齐。列表出现竖向滚动条时，它会占去列表内容的一部分宽度，
    // 所以表头右侧留出同样的宽度。滚动条要等模板套用之后才存在，宽度也随内容变化，
    // 因此在每次布局完成后查看；只在数值变化时才改动表头，不会引起来回布局。
    private void OnRecentFilesLayoutUpdated(object? sender, EventArgs e)
    {
        _recentFilesScrollBar ??= RecentFilesList
            .GetVisualDescendants()
            .OfType<ScrollBar>()
            .FirstOrDefault(bar => bar.Orientation == Orientation.Vertical);

        double scrollBarWidth = _recentFilesScrollBar is { IsVisible: true } scrollBar
            ? scrollBar.Bounds.Width
            : 0;
        if (RecentFilesHeader.Margin.Right != scrollBarWidth)
        {
            RecentFilesHeader.Margin = new Thickness(0, 0, scrollBarWidth, 0);
        }
    }
}
