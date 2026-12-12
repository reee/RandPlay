using System.Text.RegularExpressions;
using RandPlay.App.Localization;
using RandPlay.Core.Settings;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// 规格附录 B 是文案的唯一来源，实现里的文案表必须与它逐键逐字一致，否则改了规格忘了改实现
/// （或反过来）不会有任何人发现。
/// </summary>
public sealed class SpecStringTableTests
{
    private const string AppendixHeading = "## 附录 B";

    private static readonly Regex RowPattern = new(
        @"^\| `(?<key>[A-Za-z]+\.[A-Za-z.]+)` \| (?<chinese>.*?) \| (?<english>.*?) \|\r?$",
        RegexOptions.Multiline | RegexOptions.Compiled);

    [Fact]
    public void LocaleFiles_MatchTheStringTableInTheSpec()
    {
        string spec = File.ReadAllText(Repository.Resolve("docs", "spec", "functional-spec.md"));
        int appendix = spec.IndexOf(AppendixHeading, StringComparison.Ordinal);
        Assert.True(appendix >= 0, $"{AppendixHeading} was not found in the spec.");

        var expected = new Dictionary<string, (string Chinese, string English)>(StringComparer.Ordinal);
        foreach (Match row in RowPattern.Matches(spec, appendix))
        {
            string key = row.Groups["key"].Value;
            var texts = (Unescape(row.Groups["chinese"].Value), Unescape(row.Groups["english"].Value));
            Assert.True(expected.TryAdd(key, texts), $"'{key}' is listed twice in the spec.");
        }

        Assert.NotEmpty(expected);
        AssertCatalog(LanguageId.ChineseSimplified.ToCode(), expected.Keys, key => expected[key].Chinese);
        AssertCatalog(LanguageIds.DefaultCode, expected.Keys, key => expected[key].English);
    }

    private static void AssertCatalog(
        string language,
        IEnumerable<string> expectedKeys,
        Func<string, string> textOf)
    {
        IReadOnlyDictionary<string, string> catalog = LocalizationCatalogTests.LoadCatalog(language);

        Assert.True(
            expectedKeys.OrderBy(key => key, StringComparer.Ordinal)
                .SequenceEqual(catalog.Keys.OrderBy(key => key, StringComparer.Ordinal)),
            $"'{language}' does not have exactly the keys of the spec's string table.");

        foreach (string key in expectedKeys)
        {
            Assert.True(
                string.Equals(catalog[key], textOf(key), StringComparison.Ordinal),
                $"'{key}' in '{language}' differs from the spec:\n  spec: {textOf(key)}\n  file: {catalog[key]}");
        }
    }

    // Markdown 表格里竖线要转义。
    private static string Unescape(string cell) => cell.Replace(@"\|", "|");
}
