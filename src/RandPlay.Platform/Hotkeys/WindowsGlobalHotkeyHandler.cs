using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using RandPlay.Core.Settings;

namespace RandPlay.Platform.Hotkeys;

/// <summary>
/// Windows 全局快捷键（功能规格 §5.8.3）。一个专用后台线程创建 message-only 窗口
/// （<c>HWND_MESSAGE</c>）并在同一线程上 <c>RegisterHotKey</c> —— 文档要求注册线程必须就是
/// 创建窗口的线程，所以注册与注销都以同步消息（<c>SendMessageTimeout</c>）投递到该线程执行，
/// 由它的 <c>GetMessage</c> 循环把 <c>WM_HOTKEY</c> 派发成 <see cref="Triggered"/>。
/// <see cref="Dispose"/> 在消息线程上注销热键、销毁窗口并 <c>PostQuitMessage</c> 结束消息循环（FR-8.14）。
/// 参见 docs/research/global-shortcuts.md「Windows」一节。
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsGlobalHotkeyHandler : IGlobalHotkeyHandler
{
    // 应用可用的热键 id 范围是 0x0000–0xBFFF；本实例同一时刻只持有一条热键，固定用 1。
    private const int HotkeyId = 1;
    private const string ClassName = "RandPlay.HotkeyListener";

    // WM_APP 起是应用自定义消息段。注册 / 注销 / 收尾都在消息线程里执行（线程亲和要求）。
    private const uint WmAppRegister = 0x8000;
    private const uint WmAppUnregister = 0x8001;
    private const uint WmAppShutdown = 0x8002;

    private const int ErrorHotkeyAlreadyRegistered = 1409;
    private const int ErrorClassAlreadyExists = 1410;

    // 请求消息线程执行注册 / 注销的等待上限；超时按失败处理，绝不无限期挂住调用线程。
    private const uint RequestTimeoutMs = 5000;

    // TryRegister / Unregister / Dispose 由这把锁串行化；SendMessageTimeout（阻塞模式）是同步的，
    // 返回时消息线程已经写完下面的结果字段，可以直接读取。
    private readonly object _gate = new();

    // 窗口类持有它的原生函数指针，委托必须活到窗口销毁为止。
    private readonly WndProcDelegate _wndProc;

    private Thread? _thread;

    // 消息线程“窗口创建结束”握手标志：volatile 写的 release 语义保证线程写好 _hwnd 之后
    // 调用方才可能观察到 true。
    private volatile bool _threadStarted;

    private IntPtr _hwnd;
    private bool _hasRegistration;
    private bool _disposed;

    // 只在消息线程的 WndProc 里写、在 SendRequest 送达返回后读（上面的串行化保证顺序）。
    private bool _lastRegisterSucceeded;
    private int _lastWin32Error;

    public event EventHandler? Triggered;

    public WindowsGlobalHotkeyHandler() => _wndProc = WndProc;

    public HotkeyRegisterResult TryRegister(HotkeySettings hotkey)
    {
        if (!HotkeyKeyMap.TryResolve(hotkey, out ushort virtualKey, out uint modifierMask))
        {
            return HotkeyRegisterResult.Failed;
        }

        lock (_gate)
        {
            if (_disposed || !EnsureMessageThread())
            {
                return HotkeyRegisterResult.Failed;
            }

            // 同一 hWnd + id 的旧热键不会自动替换，必须先显式注销再注册。
            // _hwnd 可能同时被消息线程清零，统一读进局部变量再投递。
            IntPtr hwnd = Volatile.Read(ref _hwnd);
            if (_hasRegistration)
            {
                SendRequest(hwnd, WmAppUnregister, IntPtr.Zero, IntPtr.Zero);
                _hasRegistration = false;
            }

            // wParam = MOD_* 位（含 MOD_NOREPEAT，FR-8.11），lParam = 虚拟键码。
            bool sent = SendRequest(hwnd, WmAppRegister, (IntPtr)modifierMask, (IntPtr)(int)virtualKey);
            if (sent && _lastRegisterSucceeded)
            {
                _hasRegistration = true;
                return HotkeyRegisterResult.Success;
            }

            return sent && _lastWin32Error == ErrorHotkeyAlreadyRegistered
                ? HotkeyRegisterResult.Conflict
                : HotkeyRegisterResult.Failed;
        }
    }

    public void Unregister()
    {
        lock (_gate)
        {
            IntPtr hwnd = Volatile.Read(ref _hwnd);
            if (_hasRegistration && hwnd != IntPtr.Zero)
            {
                SendRequest(hwnd, WmAppUnregister, IntPtr.Zero, IntPtr.Zero);
            }

            _hasRegistration = false;
        }
    }

    // 同步投递到消息线程（SMTO_ABORTIFHUNG：目标线程停摆就放弃）。返回 false = 没送达 / 超时；
    // 送达时 _last* 字段已由 WndProc 写好。hwnd 由调用方从 _hwnd 原子读出后传入。
    private bool SendRequest(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam)
        => NativeMethods.SendMessageTimeout(
            hWnd, message, wParam, lParam,
            NativeMethods.SmtoAbortIfHung | NativeMethods.SmtoBlock,
            RequestTimeoutMs, out UIntPtr _) != IntPtr.Zero;

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_thread is null)
            {
                return;
            }

            IntPtr hwnd = Volatile.Read(ref _hwnd);
            if (hwnd != IntPtr.Zero)
            {
                // 收尾必须在消息线程上做：注销热键 → DestroyWindow → PostQuitMessage，
                // 消息循环退出后线程再注销窗口类。用 PostMessage 而非 SendMessage，
                // 消息循环若已停摆也不会把退出流程卡死。
                NativeMethods.PostMessage(hwnd, WmAppShutdown, IntPtr.Zero, IntPtr.Zero);
            }

            // 后台线程；等不到就算了，进程退出时系统会注销本进程的全部热键。
            _thread.Join(TimeSpan.FromSeconds(5));
        }
    }

    /// <summary>首次使用时启动消息线程，并等窗口创建握手完成。</summary>
    private bool EnsureMessageThread()
    {
        if (_thread is null)
        {
            var thread = new Thread(RunMessageLoop) { IsBackground = true, Name = "RandPlay hotkey" };
            try
            {
                thread.Start();
            }
            catch (Exception)
            {
                // 系统给不起线程等资源失败：按注册失败处理，绝不升级为启动失败（FR-8.8）。
                // 不记下死线程，下次调用还能重试。
                return false;
            }

            _thread = thread;

            // 握手：窗口创建（或失败）后线程置位标志。这一步通常在亚毫秒内完成，
            // 用自旋等待而不是需要释放的同步对象，退出路径上也不会碰到已释放异常。
            long deadline = Environment.TickCount64 + RequestTimeoutMs;
            while (!_threadStarted && Environment.TickCount64 < deadline)
            {
                Thread.Yield();
            }
        }

        // 窗口创建失败过就一直是 0：注册只会继续报告失败，不再重开线程。
        return _threadStarted && Volatile.Read(ref _hwnd) != IntPtr.Zero;
    }

    private void RunMessageLoop()
    {
        IntPtr hInstance = NativeMethods.GetModuleHandle(null);
        try
        {
            var windowClass = new NativeMethods.WindowClassEx
            {
                cbSize = (uint)Marshal.SizeOf<NativeMethods.WindowClassEx>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = hInstance,
                lpszClassName = ClassName,
            };
            if (NativeMethods.RegisterClassEx(in windowClass) != 0
                || Marshal.GetLastWin32Error() == ErrorClassAlreadyExists)
            {
                _hwnd = NativeMethods.CreateWindowEx(
                    0, ClassName, ClassName, 0, 0, 0, 0, 0,
                    NativeMethods.HwndMessage, IntPtr.Zero, hInstance, IntPtr.Zero);
            }
        }
        finally
        {
            // volatile 写：见到 true 的调用方必然能看到前面写好的 _hwnd。
            _threadStarted = true;
        }

        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        // WM_HOTKEY 是按“窗口所属线程”投递的，hWnd 传 0 收本线程的全部消息。
        while (NativeMethods.GetMessage(out NativeMethods.Message message, IntPtr.Zero, 0, 0) > 0)
        {
            NativeMethods.TranslateMessage(in message);
            NativeMethods.DispatchMessage(in message);
        }

        // WmAppShutdown 处理器已注销热键并销毁窗口；类也归创建它的线程注销。
        // 清零走 Interlocked，与 _gate 一侧的 Volatile.Read 配对，读侧不会看到半更新句柄。
        NativeMethods.UnregisterClass(ClassName, hInstance);
        Interlocked.Exchange(ref _hwnd, IntPtr.Zero);
    }

    private IntPtr WndProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        switch (message)
        {
            case NativeMethods.WmHotkey:
                // wParam 是热键 id。触发在消息线程上发出，订阅方自己切回界面线程。
                if (wParam.ToInt32() == HotkeyId)
                {
                    Triggered?.Invoke(this, EventArgs.Empty);
                }

                return IntPtr.Zero;

            case WmAppRegister:
                _lastRegisterSucceeded = NativeMethods.RegisterHotKey(
                    hWnd, HotkeyId, (uint)wParam.ToInt64(), (uint)lParam.ToInt64());
                _lastWin32Error = _lastRegisterSucceeded ? 0 : Marshal.GetLastWin32Error();
                return IntPtr.Zero;

            case WmAppUnregister:
                _lastRegisterSucceeded = NativeMethods.UnregisterHotKey(hWnd, HotkeyId);
                _lastWin32Error = _lastRegisterSucceeded ? 0 : Marshal.GetLastWin32Error();
                return IntPtr.Zero;

            case WmAppShutdown:
                NativeMethods.UnregisterHotKey(hWnd, HotkeyId);
                NativeMethods.DestroyWindow(hWnd);
                NativeMethods.PostQuitMessage(0);
                return IntPtr.Zero;

            default:
                return NativeMethods.DefWindowProc(hWnd, message, wParam, lParam);
        }
    }

    /// <summary>WndProc 的托管委托；实例字段持有它，防止窗口存续期间被回收。</summary>
    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    /// <summary>user32 的 P/Invoke 叶：只做调用，不做任何决策（决策在 <see cref="HotkeyKeyMap"/>）。</summary>
    [SupportedOSPlatform("windows")]
    private static class NativeMethods
    {
        public const uint WmHotkey = 0x0312;

        // SendMessageTimeout 的等待标志：目标线程停摆就放弃，命中消息则阻塞到处理完（拿结果）。
        public const uint SmtoBlock = 0x0001;
        public const uint SmtoAbortIfHung = 0x0002;

        // HWND_MESSAGE = (HWND)-3：message-only 窗口的伪父句柄。
        public static readonly IntPtr HwndMessage = new(-3);

        [StructLayout(LayoutKind.Sequential)]
        public struct Message
        {
            public IntPtr hWnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WindowClassEx
        {
            public uint cbSize;
            public uint style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string? lpszMenuName;
            public string? lpszClassName;
            public IntPtr hIconSm;
        }

        [DllImport("user32.dll", ExactSpelling = true, EntryPoint = "GetMessageW")]
        public static extern int GetMessage(out Message message, IntPtr hWnd, uint filterMin, uint filterMax);

        [DllImport("user32.dll", ExactSpelling = true)]
        public static extern bool TranslateMessage(in Message message);

        [DllImport("user32.dll", ExactSpelling = true, EntryPoint = "DispatchMessageW")]
        public static extern IntPtr DispatchMessage(in Message message);

        [DllImport("user32.dll", ExactSpelling = true, EntryPoint = "SendMessageTimeoutW", SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam,
            uint flags, uint timeoutMs, out UIntPtr result);

        [DllImport("user32.dll", ExactSpelling = true, EntryPoint = "PostMessageW")]
        public static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "RegisterClassExW")]
        public static extern ushort RegisterClassEx(in WindowClassEx windowClass);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")]
        public static extern IntPtr CreateWindowEx(
            uint exStyle, string className, string windowName, uint style,
            int x, int y, int width, int height,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("user32.dll", ExactSpelling = true)]
        public static extern void PostQuitMessage(int exitCode);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "UnregisterClassW")]
        public static extern bool UnregisterClass(string className, IntPtr instance);

        // GetModuleHandleW 在 kernel32.dll，不在 user32.dll：放错库会 EntryPointNotFoundException。
        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, EntryPoint = "GetModuleHandleW")]
        public static extern IntPtr GetModuleHandle(string? moduleName);

        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, EntryPoint = "DefWindowProcW")]
        public static extern IntPtr DefWindowProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);
    }
}
