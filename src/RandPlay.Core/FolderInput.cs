namespace RandPlay.Core;

/// <summary>用户输入的文件夹路径不合法的原因（功能规格 FR-1.3）。</summary>
public enum FolderInputError
{
    None,

    /// <summary>不是完全限定的路径。</summary>
    NotAbsolute,

    /// <summary>不存在、不是文件夹或无法访问。</summary>
    Missing,
}

/// <summary>一次文件夹输入校验的结果。<see cref="Folder"/> 是去掉首尾空白后的用户输入。</summary>
public readonly record struct FolderInputResult(string Folder, FolderInputError Error)
{
    public bool IsValid => Error == FolderInputError.None;

    public static FolderInputResult Valid(string folder) => new(folder, FolderInputError.None);
}

/// <summary>
/// 校验用户输入的文件夹路径。不与 ViewModel 上的 <c>FolderInput</c> 属性同名，免得属性遮蔽类型。
/// </summary>
public static class FolderInputValidator
{
    /// <summary>
    /// 校验用户键入或粘贴的文件夹路径。空串合法，表示未选择文件夹。
    /// </summary>
    public static FolderInputResult Validate(string? text)
    {
        string folder = text?.Trim() ?? "";
        if (folder.Length == 0)
        {
            return FolderInputResult.Valid(folder);
        }

        if (!Path.IsPathFullyQualified(folder))
        {
            return new FolderInputResult(folder, FolderInputError.NotAbsolute);
        }

        return Directory.Exists(folder)
            ? FolderInputResult.Valid(folder)
            : new FolderInputResult(folder, FolderInputError.Missing);
    }
}
