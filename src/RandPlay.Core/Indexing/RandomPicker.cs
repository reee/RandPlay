namespace RandPlay.Core.Indexing;

/// <summary>从索引条目中等概率抽取（功能规格 FR-4.3、FR-4.4）。</summary>
public static class RandomPicker
{
    /// <summary>FR-4.4：存在性检查的尝试次数上限是 min(条目数, 20)。</summary>
    public const int MaximumAttempts = 20;

    /// <summary>
    /// 每次调用都独立地在全部条目里等概率抽取，调用之间不保留任何状态。
    /// 抽中的条目若不存在，就在尚未尝试过的条目里重新抽取，最多 <see cref="MaximumAttempts"/> 次。
    /// </summary>
    /// <param name="entries">全部条目。</param>
    /// <param name="exists">判断一个条目现在是否存在。</param>
    /// <param name="random">随机数来源；省略时使用 <see cref="Random.Shared"/>。</param>
    /// <returns>抽中的条目；尝试次数用尽仍未抽到存在的条目时为 <c>null</c>。</returns>
    public static string? Pick(IReadOnlyList<string> entries, Func<string, bool> exists, Random? random = null)
    {
        random ??= Random.Shared;

        int count = entries.Count;
        if (count == 0)
        {
            return null;
        }

        // 部分洗牌：每次在还没试过的条目里等概率取一个，取过的换到前面，不会重复尝试同一条。
        string[] pool = [.. entries];
        int attempts = Math.Min(count, MaximumAttempts);
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            int chosen = random.Next(attempt, count);
            (pool[attempt], pool[chosen]) = (pool[chosen], pool[attempt]);
            if (exists(pool[attempt]))
            {
                return pool[attempt];
            }
        }

        return null;
    }
}
