namespace RandPlay.Platform.Hotkeys;

/// <summary>按当前操作系统创建全局快捷键实现（与 <c>LauncherFactory</c> 同一模式）。</summary>
public static class HotkeyFactory
{
    public static IGlobalHotkeyHandler Create()
        => OperatingSystem.IsWindows() ? new WindowsGlobalHotkeyHandler() : (IGlobalHotkeyHandler)new NoOpGlobalHotkeyHandler();
}
