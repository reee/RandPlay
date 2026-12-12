using System.Text.Json;
using RandPlay.Core.Indexing;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.Core.Tests;

/// <summary>索引文件的读写、状态判定与抽取，全部落在真实的临时目录上（功能规格 §4.1、§6.2）。</summary>
public sealed class IndexServiceTests : IDisposable
{
    private readonly TestDirectory _directory = TestDirectory.Create();

    public void Dispose() => _directory.Dispose();

    private string IndexPath => Path.Combine(_directory.Root, "index.json");

    // 载入

    [Fact]
    public void Load_WithoutIndexFile_ReportsMissing_AndStateIsNone()
    {
        var service = new IndexService(IndexPath);

        IndexLoadResult result = service.Load();

        Assert.Equal(IndexLoadResult.Missing, result);
        Assert.Null(service.Current);
        Assert.Equal(IndexState.None, service.GetState(_directory.CreateFolder("videos"), [".mp4"]));
    }

    [Fact]
    public void Load_WithUnreadableContent_ReportsCorrupt_AndStateIsCorrupt()
    {
        File.WriteAllText(IndexPath, "{ this is not json");
        var service = new IndexService(IndexPath);

        IndexLoadResult result = service.Load();

        Assert.Equal(IndexLoadResult.Corrupt, result);
        Assert.Null(service.Current);
        Assert.Equal(IndexState.Corrupt, service.GetState(_directory.CreateFolder("videos"), [".mp4"]));
    }

    [Fact]
    public void Read_WithoutFile_IsNull()
    {
        Assert.Null(IndexCodec.Read(IndexPath));
    }

    [Fact]
    public void Read_WithValidContent_ReturnsIndex()
    {
        File.WriteAllText(IndexPath, Document("1", Json(_directory.CreateFolder("videos")), """["a/b.mp4", "c.mp4"]"""));

        FileIndex index = IndexCodec.Read(IndexPath)
            ?? throw new InvalidOperationException("The index was not read.");

        Assert.Equal(_directory.CreateFolder("videos"), index.Directory);
        Assert.Equal(new[] { ".mp4" }, index.Extensions);
        Assert.Equal(new DateTime(2026, 12, 12, 2, 20, 0, DateTimeKind.Utc), index.BuiltAtUtc);
        Assert.Equal(new[] { "a/b.mp4", "c.mp4" }, index.Files);
        Assert.Equal(Path.Combine(_directory.CreateFolder("videos"), "a", "b.mp4"), index.GetFullPath("a/b.mp4"));
    }

    // DR-5：这些情况都算"已损坏"，以 InvalidDataException 报告，而不是抛出解析异常或悄悄接受。
    [Fact]
    public void Read_WithInvalidContent_ThrowsInvalidData()
    {
        string directory = Json(_directory.CreateFolder("videos"));
        (string Description, string Json)[] invalid =
        [
            ("schemaVersion 不等于 1", Document("2", directory, """["a.mp4"]""")),
            ("schemaVersion 不是数字", Document("\"1\"", directory, """["a.mp4"]""")),
            ("directory 为空", Document("1", "\"\"", """["a.mp4"]""")),
            ("directory 不是完全限定的路径", Document("1", "\"relative\"", """["a.mp4"]""")),
            ("路径为空串", Document("1", directory, """[""]""")),
            ("路径以斜杠开头", Document("1", directory, """["/abs.mp4"]""")),
            ("路径以反斜杠开头", Document("1", directory, """["\\abs.mp4"]""")),
            ("路径含 .. 段", Document("1", directory, """["a/../b.mp4"]""")),
            ("路径用反斜杠写出 .. 段", Document("1", directory, """["..\\b.mp4"]""")),
            ("路径含空字符", Document("1", directory, """["a\u0000b.mp4"]""")),
            ("路径为 null", Document("1", directory, """[null]""")),
        ];

        foreach ((string description, string json) in invalid)
        {
            File.WriteAllText(IndexPath, json);

            try
            {
                IndexCodec.Read(IndexPath);
            }
            catch (InvalidDataException)
            {
                continue;
            }

            Assert.Fail($"'{description}' was not treated as a corrupt index.");
        }

        File.WriteAllText(IndexPath, "not json");
        Assert.Throws<InvalidDataException>(() => IndexCodec.Read(IndexPath));
    }

    // 保存

    [Fact]
    public void Save_ThenLoad_RoundTripsEveryField()
    {
        var expected = new FileIndex(
            _directory.CreateFolder("videos"),
            [".avi", ".mp4"],
            new DateTime(2026, 12, 12, 2, 20, 0, DateTimeKind.Utc),
            ["a/b.mp4", "c.mp4"]);

        IndexService reloaded = SaveAndReload(expected);

        FileIndex actual = reloaded.Current
            ?? throw new InvalidOperationException("The index was not loaded.");

        Assert.Equal(expected.Directory, actual.Directory);
        Assert.Equal(expected.Extensions, actual.Extensions);
        Assert.Equal(expected.BuiltAtUtc, actual.BuiltAtUtc);
        Assert.Equal(expected.Files, actual.Files);
    }

    // DR-1：UTF-8 无 BOM、小驼峰字段名。
    [Fact]
    public void Save_WritesCamelCaseJson_WithoutBom()
    {
        SaveAndReload(FileIndex.Create(_directory.CreateFolder("videos"), [".mp4"], ["a.mp4"]));

        byte[] bytes = File.ReadAllBytes(IndexPath);
        string json = System.Text.Encoding.UTF8.GetString(bytes);

        Assert.Equal((byte)'{', bytes[0]);
        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"builtAtUtc\": \"", json);
        Assert.Contains("\"extensions\": [", json);
        Assert.Contains("\"files\": [", json);
        Assert.DoesNotContain("SchemaVersion", json);
    }

    // DR-7：写入失败不得改变原有索引。
    [Fact]
    public void Save_WhenWritingFails_KeepsThePreviousIndexOnDiskAndInMemory()
    {
        if (!DirectoryPermissions.IsSupported)
        {
            return;
        }

        string folder = _directory.CreateFolder("videos");
        IndexService service = SaveAndReload(FileIndex.Create(folder, [".mp4"], ["a.mp4"]));
        FileIndex before = service.Current
            ?? throw new InvalidOperationException("The index was not loaded.");
        string contentBefore = File.ReadAllText(IndexPath);
        using IDisposable unlock = DirectoryPermissions.DenyCreatingFiles(_directory.Root);

        Exception? failure = Record.Exception(() => service.Save(FileIndex.Create(folder, [".mp4"], ["b.mp4"])));

        Assert.True(failure is IOException or UnauthorizedAccessException, failure?.ToString());
        Assert.Equal(contentBefore, File.ReadAllText(IndexPath));
        Assert.Same(before, service.Current);
        Assert.Equal(IndexState.Ready, service.GetState(folder, [".mp4"]));
    }

    // 状态判定（功能规格 §4.1）

    [Fact]
    public void GetState_IsReadyOnlyWhenFolderAndExtensionsBothMatch()
    {
        string folder = _directory.CreateFolder("videos");
        IndexService service = SaveAndReload(FileIndex.Create(folder, [".mp4"], ["a.mp4"]));

        Assert.Equal(IndexState.Ready, service.GetState(folder, [".mp4"]));
        Assert.Equal(IndexState.Stale, service.GetState(folder, [".mkv"]));
        Assert.Equal(IndexState.Stale, service.GetState(folder, [".mp4", ".mkv"]));
        Assert.Equal(IndexState.Stale, service.GetState(Path.Combine(_directory.Root, "elsewhere"), [".mp4"]));
        Assert.Equal(IndexState.Stale, service.GetState(string.Empty, [".mp4"]));
    }

    [Fact]
    public void GetState_IgnoresTrailingDirectorySeparator()
    {
        string folder = _directory.CreateFolder("videos");
        IndexService service = SaveAndReload(FileIndex.Create(folder, [".mp4"], ["a.mp4"]));

        Assert.Equal(IndexState.Ready, service.GetState(folder + Path.DirectorySeparatorChar, [".mp4"]));
    }

    // 比较文件夹时按序精确比较，不忽略大小写。
    [Fact]
    public void GetState_ComparesFolderCaseSensitively()
    {
        string folder = _directory.CreateFolder("videos");
        IndexService service = SaveAndReload(FileIndex.Create(folder, [".mp4"], ["a.mp4"]));

        Assert.Equal(IndexState.Stale, service.GetState(folder.ToUpperInvariant(), [".mp4"]));
    }

    [Fact]
    public void GetState_AfterIndexFileIsDeleted_IsNone()
    {
        string folder = _directory.CreateFolder("videos");
        IndexService service = SaveAndReload(FileIndex.Create(folder, [".mp4"], ["a.mp4"]));

        File.Delete(IndexPath);

        Assert.Equal(IndexState.None, service.GetState(folder, [".mp4"]));
        Assert.Null(service.Current);
    }

    [Fact]
    public void GetState_BeforeLoad_IsNone()
    {
        var service = new IndexService(IndexPath);

        Assert.Equal(IndexState.None, service.GetState(_directory.CreateFolder("videos"), [".mp4"]));
    }

    // 抽取（FR-4.4）

    [Fact]
    public void PickExistingFile_ReturnsOnlyFilesThatStillExist()
    {
        string folder = _directory.CreateFolder("videos");
        _directory.CreateFile("videos/a.mp4");
        _directory.CreateFile("videos/c.mp4");
        IndexService service = SaveAndReload(
            FileIndex.Create(folder, [".mp4"], ["a.mp4", "b.mp4", "c.mp4"]));

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int draw = 0; draw < 100; draw++)
        {
            string picked = service.PickExistingFile()
                ?? throw new InvalidOperationException("No file was picked.");
            seen.Add(picked);
        }

        Assert.Equal(
            new[] { Path.Combine(folder, "a.mp4"), Path.Combine(folder, "c.mp4") },
            seen.OrderBy(path => path, StringComparer.Ordinal));
    }

    [Fact]
    public void PickExistingFile_WhenNoFileExistsAnymore_IsNull()
    {
        IndexService service = SaveAndReload(FileIndex.Create(_directory.CreateFolder("videos"), [".mp4"], ["gone.mp4"]));

        Assert.Null(service.PickExistingFile());
    }

    [Fact]
    public void PickExistingFile_WithoutIndex_IsNull()
    {
        Assert.Null(new IndexService(IndexPath).PickExistingFile());
    }

    private IndexService SaveAndReload(FileIndex index)
    {
        new IndexService(IndexPath).Save(index);

        var service = new IndexService(IndexPath);
        service.Load();
        return service;
    }

    private static string Json(string value) => JsonSerializer.Serialize(value);

    // 一份索引文件的内容；三个参数都已经是 JSON 文本。
    private static string Document(string schemaVersion, string directoryJson, string filesJson)
        => $$"""{ "schemaVersion": {{schemaVersion}}, "directory": {{directoryJson}}, "extensions": [".mp4"], "builtAtUtc": "2026-12-12T02:20:00Z", "files": {{filesJson}} }""";
}
