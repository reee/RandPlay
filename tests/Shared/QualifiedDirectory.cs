namespace RandPlay.Tests;

/// <summary>
/// 本平台上"完全限定"路径的样例：两个平台都用正斜杠形式，能原样写进 JSON 测试数据。
/// 由各测试工程以链接方式共用。
/// </summary>
internal static class QualifiedDirectory
{
    public static string For(string name)
        => OperatingSystem.IsWindows()
            ? $"{Path.GetPathRoot(AppContext.BaseDirectory)!.TrimEnd('\\', '/')}/{name}"
            : $"/{name}";
}
