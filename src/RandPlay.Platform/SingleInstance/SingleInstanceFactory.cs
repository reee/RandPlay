using System.Security.Cryptography;
using System.Text;
using RandPlay.Core;

namespace RandPlay.Platform.SingleInstance;

/// <summary>按当前操作系统创建实例锁与 IPC 服务（与 <see cref="Launching.LauncherFactory"/> 同一模式）。</summary>
public static class SingleInstanceFactory
{
    /// <summary>非 Windows 上放在设置目录里的锁文件名。</summary>
    public const string LockFileName = "instance.lock";

    public static ISingleInstanceLock CreateLock(AppPaths paths)
        => OperatingSystem.IsWindows()
            ? new WindowsInstanceLock("RandPlay." + IdentityKey(paths))
            : (ISingleInstanceLock)new UnixInstanceLock(Path.Combine(paths.SettingsDirectory, LockFileName));

    public static ISingleInstanceServer CreateServer(AppPaths paths)
        => new NamedPipeInstanceServer(PipeName(paths));

    /// <summary>转发用的命名管道名；新进程与已有实例从同一份数据目录推出同一个名字。</summary>
    public static string PipeName(AppPaths paths) => "RandPlay." + IdentityKey(paths);

    // 身份绑定在解析后的设置目录上：常规启动时同一用户的目录相同，因此全局单实例（FR-9.1）；
    // 用 --data-dir 指到不同位置的实例互不干扰（规格说明它主要用于测试与便携部署）。
    private static string IdentityKey(AppPaths paths)
    {
        string directory = OperatingSystem.IsWindows()
            ? paths.SettingsDirectory.ToLowerInvariant()
            : paths.SettingsDirectory;
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(directory));
        return Convert.ToHexString(hash[..6]).ToLowerInvariant();
    }
}
