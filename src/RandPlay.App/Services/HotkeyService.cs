using RandPlay.Core.Settings;
using RandPlay.Platform.Hotkeys;

namespace RandPlay.App.Services;

/// <summary>全局快捷键的当前注册状态。状态栏文案（FR-8.8/8.9/8.10）由界面层按此状态选取。</summary>
public enum HotkeyStatus
{
    /// <summary>未启用（FR-8.10）。</summary>
    Disabled,

    /// <summary>已启用但没有设置快捷键（FR-8.8 只要求“已启用且已设置”时注册）。</summary>
    NotSet,

    /// <summary>已注册，处于生效状态。</summary>
    Active,

    /// <summary>注册失败（FR-8.8：启动时失败只进状态栏，不弹窗）。</summary>
    Failed,
}

/// <summary>一次“应用快捷键设置”的结果。FR-8.9 要求区分被占用与其它失败。</summary>
public enum HotkeyApplyOutcome
{
    /// <summary>已按新设置完成注册 / 注销。</summary>
    Applied,

    /// <summary>注册失败：这组按键已被占用（对话框据此显示 <c>Error.HotkeyConflict</c>）。</summary>
    Conflict,

    /// <summary>注册失败，原因无法确定（<c>Error.HotkeyFailed</c>）。</summary>
    Failed,
}

/// <summary>
/// 全局快捷键的服务侧状态机（功能规格 §5.8.3）。启动时注册（FR-8.8）、设置确定时重新注册并在
/// 失败时恢复之前的快捷键及其注册状态（FR-8.9，对话框 UI 属于 §5.8 的界面部分）、禁用时注销
/// （FR-8.10）、退出时注销（FR-8.14）。注册机制本身交给平台层的 <see cref="IGlobalHotkeyHandler"/>。
/// 只在界面线程上使用。
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private readonly IGlobalHotkeyHandler _handler;

    // 上一次成功应用（Applied）的快捷键；注册失败时回滚到它（FR-8.9）。null = 从未成功应用过。
    private HotkeySettings? _applied;

    public HotkeyService(IGlobalHotkeyHandler handler)
    {
        _handler = handler;
        _handler.Triggered += OnHandlerTriggered;
    }

    public HotkeyStatus Status { get; private set; } = HotkeyStatus.Disabled;

    /// <summary>
    /// 最后一次成功应用到处理器上的快捷键（<see cref="TryApply"/> 返回 Applied 的那个值）；
    /// 从未成功应用过时为 <c>null</c>。调用方据此判断"当前实际生效的注册"，而不是凭内存设置猜测：
    /// 保存失败的回滚重试也要以它为准（FR-8.9）。
    /// </summary>
    public HotkeySettings? Applied => _applied;

    /// <summary>状态变化后触发；状态栏的快捷键区与测试订阅它。</summary>
    public event EventHandler? StatusChanged;

    /// <summary>热键被按下（来自平台层监听线程）。订阅方负责切回界面线程（FR-8.12）。</summary>
    public event EventHandler? Triggered;

    /// <summary>
    /// 按新设置重新注册或注销（FR-8.9 / FR-8.10）。失败时不改变“已应用”的记录：
    /// 已注册过的旧快捷键会被重新注册回去，调用方不得保存新值。
    /// </summary>
    public HotkeyApplyOutcome TryApply(HotkeySettings hotkey)
    {
        // 禁用，或启用但未设置快捷键：注销现有的即可。
        if (!hotkey.Enabled || hotkey.Key.Length == 0)
        {
            _handler.Unregister();
            _applied = hotkey;
            SetStatus(hotkey.Enabled ? HotkeyStatus.NotSet : HotkeyStatus.Disabled);
            return HotkeyApplyOutcome.Applied;
        }

        return _handler.TryRegister(hotkey) switch
        {
            HotkeyRegisterResult.Success => Registered(hotkey),
            HotkeyRegisterResult.Conflict => Rejected(HotkeyApplyOutcome.Conflict),
            _ => Rejected(HotkeyApplyOutcome.Failed),
        };
    }

    public void Dispose()
    {
        _handler.Triggered -= OnHandlerTriggered;

        // FR-8.14：退出时注销快捷键。
        _handler.Dispose();
    }

    private HotkeyApplyOutcome Registered(HotkeySettings hotkey)
    {
        _applied = hotkey;
        SetStatus(HotkeyStatus.Active);
        return HotkeyApplyOutcome.Applied;
    }

    /// <summary>注册失败：恢复之前的快捷键及其注册状态（FR-8.9），新值不记入。</summary>
    private HotkeyApplyOutcome Rejected(HotkeyApplyOutcome outcome)
    {
        if (_applied is { Enabled: true } previous && previous.Key.Length > 0)
        {
            // 注册新值时旧的一条已被释放，把它注册回去。回滚也失败（按键刚被别的程序抢走等）
            // 则如实报告失败状态。
            HotkeyRegisterResult rollback = _handler.TryRegister(previous);
            SetStatus(rollback == HotkeyRegisterResult.Success ? HotkeyStatus.Active : HotkeyStatus.Failed);
        }
        else if (_applied is { } lastApplied)
        {
            // 之前没有注册任何东西：恢复到“未注册”，状态跟着旧设置走。
            _handler.Unregister();
            SetStatus(lastApplied.Enabled ? HotkeyStatus.NotSet : HotkeyStatus.Disabled);
        }
        else
        {
            // 首次注册就失败（FR-8.8 的启动路径）：没有旧状态可恢复。
            SetStatus(HotkeyStatus.Failed);
        }

        return outcome;
    }

    private void SetStatus(HotkeyStatus status)
    {
        if (Status == status)
        {
            return;
        }

        Status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnHandlerTriggered(object? sender, EventArgs e) => Triggered?.Invoke(this, EventArgs.Empty);
}
