namespace RandPlay.App.Tests;

/// <summary>
/// 源码级检查的输入（XAML、规格）都在仓库里：从测试输出目录向上找到解决方案所在的目录。
/// </summary>
internal static class Repository
{
    private const string SolutionFileName = "RandPlay.sln";

    private static readonly Lazy<string> LazyRoot = new(FindRoot);

    public static string Resolve(params string[] parts) => Path.Combine([Root, .. parts]);

    private static string Root => LazyRoot.Value;

    private static string FindRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException(
            $"{SolutionFileName} was not found above '{AppContext.BaseDirectory}'. Source-level checks need the repository checkout.");
    }
}
