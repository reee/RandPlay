using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace RandPlay.Tests;

/// <summary>
/// 在测试里制造"没有权限"的目录：Windows 上用访问控制列表拒绝当前用户，Linux 上改文件模式。
/// 返回的对象必须 Dispose，把权限改回去，否则临时目录删不掉。由各测试工程以链接方式共用。
/// </summary>
internal static class DirectoryPermissions
{
    /// <summary>
    /// 当前环境下能否制造"无权限"的目录：文件系统要支持访问控制，当前用户还不能是特权用户
    /// （root 不受文件模式限制）。首次使用时实际试一次。
    /// </summary>
    public static bool IsSupported { get; } = Probe();

    private static bool Probe()
    {
        try
        {
            using TestDirectory probe = TestDirectory.Create();
            using IDisposable deny = DenyListing(probe.Root);
            return !CanList(probe.Root);
        }
        catch (Exception)
        {
            // 做不到就算不支持：依赖它的测试不下结论，而不是在这里失败。
            return false;
        }
    }

    private static bool CanList(string directory)
    {
        try
        {
            _ = Directory.EnumerateFileSystemEntries(directory).FirstOrDefault();
            return true;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>禁止列出目录里的内容。</summary>
    public static IDisposable DenyListing(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            return DenyOnWindows(directory, FileSystemRights.ListDirectory);
        }

        return DenyOnUnix(directory, UnixFileMode.UserExecute);
    }

    /// <summary>禁止在目录里新建文件（已有的文件仍然可读可改）。</summary>
    public static IDisposable DenyCreatingFiles(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            return DenyOnWindows(directory, FileSystemRights.CreateFiles);
        }

        return DenyOnUnix(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }

    [SupportedOSPlatform("windows")]
    private static IDisposable DenyOnWindows(string directory, FileSystemRights deniedRight)
    {
        var info = new DirectoryInfo(directory);
        DirectorySecurity security = info.GetAccessControl();
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        var rule = new FileSystemAccessRule(identity.User!, deniedRight, AccessControlType.Deny);
        security.AddAccessRule(rule);
        info.SetAccessControl(security);
        return new OnDispose(() =>
        {
            security.RemoveAccessRule(rule);
            info.SetAccessControl(security);
        });
    }

    [UnsupportedOSPlatform("windows")]
    private static IDisposable DenyOnUnix(string directory, UnixFileMode mode)
    {
        UnixFileMode original = File.GetUnixFileMode(directory);
        File.SetUnixFileMode(directory, mode);
        return new OnDispose(() => File.SetUnixFileMode(directory, original));
    }
}
