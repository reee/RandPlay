namespace RandPlay.Platform.SingleInstance;

/// <summary>
/// 命令转发的握手协议（功能规格 §5.9）：每条连接发送一行动作，已有实例处理后应答一行 <c>ok</c>。
/// 动作名与命令行动作参数一致（FR-9.3）；两端都是本应用，一行文本足够，不做更复杂的编码。
/// </summary>
public static class InstanceProtocol
{
    public const string ActivateCommand = "activate";
    public const string OpenRandomCommand = "open-random";

    /// <summary>已有实例对收到并已处理动作的应答。</summary>
    public const string Acknowledgement = "ok";

    public static string Encode(InstanceAction action)
        => action == InstanceAction.OpenRandom ? OpenRandomCommand : ActivateCommand;

    /// <summary>解析一行握手消息；不是合法动作时返回 <c>false</c>。</summary>
    public static bool TryDecode(string? line, out InstanceAction action)
    {
        switch (line)
        {
            case ActivateCommand:
                action = InstanceAction.Activate;
                return true;
            case OpenRandomCommand:
                action = InstanceAction.OpenRandom;
                return true;
            default:
                action = default;
                return false;
        }
    }
}
