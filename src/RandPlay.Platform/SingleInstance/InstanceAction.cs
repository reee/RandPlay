namespace RandPlay.Platform.SingleInstance;

/// <summary>第二个进程转交给已有实例的动作（功能规格 FR-9.3）。</summary>
public enum InstanceAction
{
    /// <summary>只把主窗口带到前台（无动作参数时）。</summary>
    Activate,

    /// <summary>执行“打开随机文件”（<c>--open-random</c>）。</summary>
    OpenRandom,
}
