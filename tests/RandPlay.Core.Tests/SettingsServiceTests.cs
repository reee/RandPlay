using System.Collections.Concurrent;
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

    // 与 index 的 DR-6 对齐：超过 1 MB 的 settings.json 按"无法解析"处理——隔离为 .bad 并用默认值。
    // 内容是合法 JSON，超限只可能来自大小上限这条规则。
    [Fact]
    public void Load_OversizedFile_QuarantinesFileAndUsesDefaults()
    {
        string path = _directory.File("settings.json");
        const string Prefix = "{ \"directory\": \"";
        const string Suffix = "\" }";
        string json = Prefix + new string('x', 1024 * 1024) + Suffix;
        File.WriteAllText(path, json);
        Assert.True(new FileInfo(path).Length > 1024 * 1024);
        var service = new SettingsService(path);

        SettingsLoadOutcome outcome = service.Load();

        Assert.Equal(SettingsLoadOutcome.CorruptFileQuarantined, outcome);
        Assert.Equal(AppSettings.CreateDefault(), service.Current);
        Assert.False(File.Exists(path));
        Assert.Equal(json, File.ReadAllText(path + ".bad"));
    }

    // 上限边界是"大于 1 MB"：恰好 1 MB 的文件正常读取，不隔离。
    [Fact]
    public void Load_FileExactlyAtSizeLimit_LoadsNormally()
    {
        string path = _directory.File("settings.json");
        const string Prefix = "{ \"directory\": \"";
        const string Suffix = "\" }";
        string padding = new string('x', 1024 * 1024 - Prefix.Length - Suffix.Length);
        File.WriteAllText(path, Prefix + padding + Suffix);
        Assert.Equal(1024L * 1024, new FileInfo(path).Length);
        var service = new SettingsService(path);

        SettingsLoadOutcome outcome = service.Load();

        Assert.Equal(SettingsLoadOutcome.Loaded, outcome);
        Assert.Equal(padding, service.Current.Directory);
        Assert.False(File.Exists(path + ".bad"));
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

    // 并发 Update：Changed 的事件参数必须是各自那次修改的结果，不能取到竞态后看到的最新值。
    [Fact]
    public async Task Update_Concurrently_ChangedArgsMatchEachUpdate()
    {
        var service = new SettingsService(_directory.File("settings.json"));
        service.Load();
        var raised = new ConcurrentQueue<AppSettings>();
        service.Changed += (_, settings) => raised.Enqueue(settings);

        for (int round = 0; round < 20; round++)
        {
            var start = new ManualResetEventSlim();
            Task taskA = Task.Run(() =>
            {
                start.Wait(TestContext.Current.CancellationToken);
                service.Update(settings => settings with { Directory = "a" });
            }, TestContext.Current.CancellationToken);
            Task taskB = Task.Run(() =>
            {
                start.Wait(TestContext.Current.CancellationToken);
                service.Update(settings => settings with { Directory = "b" });
            }, TestContext.Current.CancellationToken);
            start.Set();
            await Task.WhenAll(taskA, taskB);

            Assert.Equal(
                new[] { "a", "b" },
                raised.Select(settings => settings.Directory).OrderBy(directory => directory, StringComparer.Ordinal));
            raised.Clear();
        }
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
