using RandPlay.Core.Indexing;
using Xunit;

namespace RandPlay.Core.Tests;

public sealed class RandomPickerTests
{
    private static readonly string[] Entries = ["a", "b", "c", "d"];

    [Fact]
    public void Pick_WithoutEntries_IsNull()
    {
        Assert.Null(RandomPicker.Pick([], _ => true));
    }

    // FR-4.4：抽中的条目不存在时重新抽取，最终只会返回仍然存在的条目。
    [Fact]
    public void Pick_ReturnsOnlyEntriesThatExist()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int seed = 0; seed < 200; seed++)
        {
            string picked = RandomPicker.Pick(Entries, entry => entry is "b" or "d", new Random(seed))
                ?? throw new InvalidOperationException("Nothing was picked.");
            seen.Add(picked);
        }

        Assert.Equal(new[] { "b", "d" }, seen.OrderBy(entry => entry, StringComparer.Ordinal));
    }

    // FR-4.4：尝试次数上限为 min(条目数, 20)。
    [Fact]
    public void Pick_StopsAfterTwentyAttempts()
    {
        string[] entries = [.. Enumerable.Range(0, 30).Select(number => number.ToString())];
        var tried = new List<string>();

        string? picked = RandomPicker.Pick(entries, entry => NeverExists(entry, tried), new Random(1));

        Assert.Null(picked);
        Assert.InRange(tried.Count, RandomPicker.MaximumAttempts, RandomPicker.MaximumAttempts);
    }

    // 条目数不足上限时，每个条目恰好尝试一次，不会重复。
    [Fact]
    public void Pick_WithFewerEntriesThanTheLimit_TriesEachEntryExactlyOnce()
    {
        string[] entries = ["x", "y", "z"];
        var tried = new List<string>();

        string? picked = RandomPicker.Pick(entries, entry => NeverExists(entry, tried), new Random(1));

        Assert.Null(picked);
        Assert.Equal(entries, tried.OrderBy(entry => entry, StringComparer.Ordinal));
    }

    // FR-4.3：每个条目等概率。用固定的种子，结果可以复现。
    [Fact]
    public void Pick_IsUniformAcrossEntries()
    {
        var random = new Random(20261212);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        const int draws = 100_000;

        for (int draw = 0; draw < draws; draw++)
        {
            string picked = RandomPicker.Pick(Entries, _ => true, random)
                ?? throw new InvalidOperationException("Nothing was picked.");
            counts[picked] = counts.GetValueOrDefault(picked) + 1;
        }

        // 期望各占四分之一；留出远大于统计波动的余量（25000 ± 2000）。
        foreach (string entry in Entries)
        {
            Assert.InRange(counts[entry], 23_000, 27_000);
        }
    }

    private static bool NeverExists(string entry, List<string> tried)
    {
        tried.Add(entry);
        return false;
    }
}
