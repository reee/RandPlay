namespace RandPlay.Platform.SingleInstance;

/// <summary>把动作转发给已有实例的结果（功能规格 FR-9.2、FR-9.4）。</summary>
public enum ForwardResult
{
    /// <summary>已有实例已收到动作并应答。</summary>
    Forwarded,

    /// <summary>连不上已有实例，或连接后它没有在超时内应答。</summary>
    Unresponsive,
}
