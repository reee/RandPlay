using System.Reflection;

namespace RandPlay.Core;

/// <summary>应用的只读身份信息。</summary>
public static class AppInfo
{
    public const string ProductName = "RandPlay";

    /// <summary>桌面入口与 Wayland app_id 使用的名称，与 Linux 上的命令名一致。</summary>
    public const string DesktopAppId = "randplay";

    /// <summary>版本号。唯一来源是 Directory.Build.props 中的 &lt;Version&gt;。</summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        Assembly assembly = typeof(AppInfo).Assembly;

        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            int metadataStart = informational.IndexOf('+');
            return metadataStart >= 0 ? informational[..metadataStart] : informational;
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
