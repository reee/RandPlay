using System.Diagnostics;
using System.Text;

namespace RandPlay.Platform.Launching;

/// <summary>Linux：交给 freedesktop.org 规定的 <c>xdg-open</c>。</summary>
internal sealed class XdgOpenLauncher : ILauncher
{
    private const string XdgOpen = "xdg-open";

    // FR-10.2 的首选通道：文件管理器的 D-Bus 接口。busctl 随 systemd 提供，
    // 直接调用它就不必为一次 ShowItems 引入托管 D-Bus 依赖。
    private const string Busctl = "busctl";
    private const string FileManagerService = "org.freedesktop.FileManager1";
    private const string FileManagerPath = "/org/freedesktop/FileManager1";
    private const string FileManagerInterface = "org.freedesktop.FileManager1";

    // xdg-open 找不到处理程序时会很快以非零码退出；它也可能阻塞到被启动的程序退出，所以只等这么久。
    private static readonly TimeSpan QuickExitWindow = TimeSpan.FromSeconds(2);

    // ShowItems 失败时 busctl 会很快以非零码退出；文件管理器启动较慢时多给一点时间。
    private static readonly TimeSpan ShowItemsWindow = TimeSpan.FromSeconds(3);

    public LaunchResult OpenFile(string path)
    {
        LaunchResult? missing = ProcessLauncher.ValidateTarget(path);
        if (missing is not null)
        {
            return missing.Value;
        }

        var startInfo = new ProcessStartInfo(XdgOpen)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add(path);

        // Linux 上启动失败（含 xdg-open 本身缺失的 Win32 错误码 2、3）一律按未知错误上报：
        // NoAssociation 是 Windows 专用文案，Linux 下会把"启动器缺失"误导成"没有关联程序"。
        return ProcessLauncher.Start(startInfo, _ => LaunchFailure.Unknown, QuickExitWindow);
    }

    /// <summary>
    /// 打开文件所在目录并尽量选中文件（功能规格 §5.10、FR-10.2）：优先调用文件管理器的
    /// D-Bus 接口 <c>org.freedesktop.FileManager1.ShowItems</c>；接口不可用或调用失败时，
    /// 回退为打开所在文件夹。
    /// </summary>
    public LaunchResult OpenContainingFolder(string path)
    {
        LaunchResult? missing = ProcessLauncher.ValidateTarget(path);
        if (missing is not null)
        {
            return missing.Value;
        }

        LaunchResult shown = ShowInFileManager(path);
        if (shown.Success)
        {
            return shown;
        }

        string? folder = Path.GetDirectoryName(path);
        if (folder is null || !Directory.Exists(folder))
        {
            return LaunchResult.Fail(LaunchFailure.TargetMissing, folder ?? path);
        }

        var startInfo = new ProcessStartInfo(XdgOpen)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add(folder);

        return ProcessLauncher.Start(startInfo, _ => LaunchFailure.Unknown, QuickExitWindow);
    }

    private static LaunchResult ShowInFileManager(string path)
    {
        string itemUri;
        try
        {
            itemUri = ToFileUri(path);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException)
        {
            return LaunchResult.Fail(LaunchFailure.Unknown, exception.Message);
        }

        var startInfo = new ProcessStartInfo(Busctl)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("--user");
        startInfo.ArgumentList.Add("call");
        startInfo.ArgumentList.Add(FileManagerService);
        startInfo.ArgumentList.Add(FileManagerPath);
        startInfo.ArgumentList.Add(FileManagerInterface);
        startInfo.ArgumentList.Add("ShowItems");
        // 签名 as s：一个 URI 数组（先给元素个数）与一个启动上下文 id。
        startInfo.ArgumentList.Add("as");
        startInfo.ArgumentList.Add("1");
        startInfo.ArgumentList.Add(itemUri);
        startInfo.ArgumentList.Add("s");
        startInfo.ArgumentList.Add(string.Empty);

        return ProcessLauncher.Start(startInfo, _ => LaunchFailure.Unknown, ShowItemsWindow);
    }

    /// <summary>
    /// 把路径转成 FileManager1 需要的 file:// URI。不能用 <c>new Uri(path)</c>：它会把
    /// <c>#</c>、<c>?</c> 当成 fragment/query，把 <c>%</c> 当成转义起点。这里按路径段逐段
    /// <c>Uri.EscapeDataString</c> 再拼接，空格、<c>#</c>、<c>?</c>、<c>%</c> 与非 ASCII 都正确转义。
    /// internal 供单元测试直接断言转义结果。
    /// </summary>
    internal static string ToFileUri(string path)
    {
        var builder = new StringBuilder("file://");
        foreach (string segment in Path.GetFullPath(path).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            builder.Append('/').Append(Uri.EscapeDataString(segment));
        }

        return builder.ToString();
    }
}
