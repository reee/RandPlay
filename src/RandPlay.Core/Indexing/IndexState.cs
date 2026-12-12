namespace RandPlay.Core.Indexing;

/// <summary>索引当前所处的状态（功能规格 §4.1）。任一时刻只处于其中之一。</summary>
public enum IndexState
{
    /// <summary>数据目录中没有索引文件。</summary>
    None,

    /// <summary>索引记录的文件夹或扩展名集合与当前设置不一致，不能用于打开随机文件。</summary>
    Stale,

    /// <summary>索引文件无法解析或内容不合法。</summary>
    Corrupt,

    /// <summary>索引与当前设置一致，可以用于打开随机文件。</summary>
    Ready,
}
