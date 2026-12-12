using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RandPlay.Platform;

/// <summary>不依赖界面框架的原生对话框，只用于界面还没建立时的错误报告。</summary>
public static class NativeMessageBox
{
    /// <summary>显示系统错误消息框。不支持的平台不做任何事并返回 <c>false</c>。</summary>
    public static bool TryShowError(string title, string message)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        return NativeMethods.MessageBox(IntPtr.Zero, message, title, NativeMethods.MbOk | NativeMethods.MbIconError) != 0;
    }

    [SupportedOSPlatform("windows")]
    private static class NativeMethods
    {
        public const uint MbOk = 0x0000_0000;
        public const uint MbIconError = 0x0000_0010;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, EntryPoint = "MessageBoxW")]
        public static extern int MessageBox(IntPtr window, string text, string caption, uint type);
    }
}
