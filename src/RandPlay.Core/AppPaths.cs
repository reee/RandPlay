namespace RandPlay.Core;

/// <summary>运行期数据存放位置的类型（功能规格 §6.5）。</summary>
public enum DataLocationKind
{
    Default,
    Portable,
    Overridden,
}

/// <summary>
/// 解析并保存运行期数据文件的位置。优先级：--data-dir &gt; 便携模式 &gt; 平台默认目录。
/// 本类不知道任何平台细节：数据目录下用什么名字，由调用方（平台层）告知。
/// </summary>
public sealed class AppPaths
{
    public const string PortableMarkerFileName = "portable";
    public const string SettingsFileName = "settings.json";
    public const string IndexFileName = "index.json";
    public const string CrashLogFileName = "crash.log";

    private AppPaths(string settingsDirectory, string indexDirectory, DataLocationKind kind)
    {
        SettingsDirectory = settingsDirectory;
        IndexDirectory = indexDirectory;
        Kind = kind;
        SettingsFilePath = Path.Combine(settingsDirectory, SettingsFileName);
        IndexPath = Path.Combine(indexDirectory, IndexFileName);
        CrashLogPath = Path.Combine(settingsDirectory, CrashLogFileName);
    }

    public string SettingsDirectory { get; }

    public string IndexDirectory { get; }

    public DataLocationKind Kind { get; }

    public bool IsPortable => Kind == DataLocationKind.Portable;

    public string SettingsFilePath { get; }

    public string IndexPath { get; }

    public string CrashLogPath { get; }

    /// <param name="applicationName">平台默认目录下以应用命名的子目录名。</param>
    /// <param name="dataDirectoryOverride"><c>--data-dir</c> 指定的目录；非空时设置与索引都放在这里。</param>
    /// <param name="executableDirectory">可执行文件所在目录；省略时取 <see cref="AppContext.BaseDirectory"/>。</param>
    public static AppPaths Resolve(
        string applicationName,
        string? dataDirectoryOverride = null,
        string? executableDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationName);

        if (!string.IsNullOrWhiteSpace(dataDirectoryOverride))
        {
            string overridden = Path.GetFullPath(dataDirectoryOverride);
            return new AppPaths(overridden, overridden, DataLocationKind.Overridden);
        }

        string exeDirectory = executableDirectory ?? AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(exeDirectory, PortableMarkerFileName)))
        {
            string data = Path.Combine(exeDirectory, "data");
            return new AppPaths(data, data, DataLocationKind.Portable);
        }

        string settingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), applicationName);
        string indexDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), applicationName);
        return new AppPaths(settingsDirectory, indexDirectory, DataLocationKind.Default);
    }
}
