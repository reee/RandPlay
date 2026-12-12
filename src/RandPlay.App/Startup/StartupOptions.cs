namespace RandPlay.App.Startup;

/// <summary>
/// Main 解析好的命令行。设计器与无界面测试不经过 Main，此时为 <c>null</c>，
/// 由 App 自行解析——保证每条启动路径只解析一次。
/// </summary>
internal static class StartupOptions
{
    public static CommandLineOptions? Parsed { get; set; }
}
