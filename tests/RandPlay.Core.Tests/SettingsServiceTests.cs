using RandPlay.Core.Settings;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.Core.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private const string CorruptJson = "{ this is not json";

    private readonly TestDirectory _directory = TestDirectory.Create();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Load_MissingFile_UsesDefaults()
    {
        var service = new SettingsService(_directory.File("settings.json"));

        SettingsLoadOutcome outcome = service.Load();

        Assert.Equal(SettingsLoadOutcome.Defaults, outcome);
        Assert.Equal(AppSettings.CreateDefault(), service.Current);
    }

    [Fact]
    public void Load_CorruptFile_QuarantinesFileAndUsesDefaults()
    {
        string path = _directory.File("settings.json");
        File.WriteAllText(path, CorruptJson);
        var service = new SettingsService(path);

        SettingsLoadOutcome outcome = service.Load();

        Assert.Equal(SettingsLoadOutcome.CorruptFileQuarantined, outcome);
        Assert.Equal(AppSettings.CreateDefault(), service.Current);
        Assert.False(File.Exists(path));
        Assert.Equal(CorruptJson, File.ReadAllText(path + ".bad"));
    }

    [Fact]
    public void Load_PartiallyInvalidFile_KeepsValidFields()
    {
        File.WriteAllText(_directory.File("settings.json"), """{ "directory": "/videos", "fileTypeId": "?" }""");
        var service = new SettingsService(_directory.File("settings.json"));

        service.Load();

        Assert.Equal("/videos", service.Current.Directory);
        Assert.Equal(FileTypeId.Video, service.Current.FileTypeId);
    }

    [Fact]
    public void Update_SavesImmediately_AndRaisesChangedWithNewValue()
    {
        var service = new SettingsService(Path.Combine(_directory.Root, "nested", "settings.json"));
        service.Load();
        int raised = 0;
        AppSettings? lastRaised = null;
        service.Changed += (_, settings) =>
        {
            raised++;
            lastRaised = settings;
        };

        Exception? error = service.Update(settings => settings with { Directory = "/videos" });

        Assert.Null(error);
        Assert.Equal(1, raised);
        Assert.Equal("/videos", lastRaised?.Directory);
        Assert.Equal("/videos", service.Current.Directory);

        // 重新加载同一文件应得到相同内容，且没有临时文件残留。
        var reloaded = new SettingsService(service.FilePath);
        reloaded.Load();
        Assert.Equal("/videos", reloaded.Current.Directory);
        Assert.Equal(
            new[] { "settings.json" },
            Directory.GetFiles(Path.GetDirectoryName(service.FilePath)!).Select(Path.GetFileName));
    }

    [Fact]
    public void Update_WhenFileCannotBeWritten_ReportsErrorButKeepsNewValue()
    {
        // 用一个同名文件挡住目录的创建，使写入必然失败。
        string blocker = _directory.File("blocker");
        File.WriteAllText(blocker, "");
        var service = new SettingsService(Path.Combine(blocker, "settings.json"));

        Exception? error = service.Update(settings => settings with { CustomExtensions = ".mkv" });

        Assert.NotNull(error);
        Assert.Equal(".mkv", service.Current.CustomExtensions);
    }
}
