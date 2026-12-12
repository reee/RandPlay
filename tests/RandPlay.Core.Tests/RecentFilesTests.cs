using RandPlay.Tests;
using Xunit;

namespace RandPlay.Core.Tests;

/// <summary>最近文件的规则（功能规格 FR-5.2、FR-5.6）。</summary>
public sealed class RecentFilesTests : IDisposable
{
    private readonly TestDirectory _directory = TestDirectory.Create();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Add_KeepsNewestFirst()
    {
        var recent = new RecentFiles();
        recent.Add("c");
        recent.Add("a");
        recent.Add("b");

        Assert.Equal(new[] { "b", "a", "c" }, Paths(recent));
    }

    [Fact]
    public void Add_SamePathAgain_MovesItToTop_WithoutDuplicating()
    {
        var recent = new RecentFiles();
        recent.Add("a");
        recent.Add("b");
        recent.Add("a");

        Assert.Equal(new[] { "a", "b" }, Paths(recent));
    }

    // "同一"指完整路径按序精确相等，不忽略大小写。
    [Fact]
    public void Add_PathsDifferingOnlyInCase_AreSeparateEntries()
    {
        var recent = new RecentFiles();
        recent.Add("A.mp4");
        recent.Add("a.mp4");

        Assert.Equal(new[] { "a.mp4", "A.mp4" }, Paths(recent));
    }

    [Fact]
    public void Add_BeyondTheLimit_DropsTheOldest()
    {
        var recent = new RecentFiles();

        // 依次加入 1 到 105：留下最新的 100 项，即 105 到 6。
        for (int number = 1; number <= RecentFiles.MaximumCount + 5; number++)
        {
            recent.Add($"file{number}");
        }

        string[] expected = [.. Enumerable.Range(6, RecentFiles.MaximumCount).Select(number => $"file{number}").Reverse()];
        Assert.Equal(expected, Paths(recent));
    }

    [Fact]
    public void Remove_TakesTheEntryOut_AndReportsWhetherItWasThere()
    {
        var recent = new RecentFiles();
        recent.Add("a");

        Assert.True(recent.Remove("a"));
        Assert.False(recent.Remove("a"));
        Assert.Empty(recent.Items);
    }

    // FR-5.6：已不存在的文件只标记，不移除。
    [Fact]
    public void RefreshExistence_MarksMissingFiles_WithoutRemovingThem()
    {
        string existing = Path.Combine(_directory.Root, "a.mp4");
        File.WriteAllText(existing, string.Empty);
        string missing = Path.Combine(_directory.Root, "gone.mp4");
        var recent = new RecentFiles();
        recent.Add(existing);
        recent.Add(missing);

        recent.RefreshExistence();

        Assert.Equal(new[] { missing, existing }, Paths(recent));
        Assert.True(recent.Items[0].IsMissing);
        Assert.False(recent.Items[1].IsMissing);
    }

    private static string[] Paths(RecentFiles recent)
        => [.. recent.Items.Select(item => item.Path)];
}
