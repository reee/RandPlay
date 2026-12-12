using System.Text.RegularExpressions;
using RandPlay.App.Localization;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// XAML 里的文案键是字符串字面量（<c>{loc:LocExtension Key=…}</c>），XAML 编译器不校验它们，
/// 所以在这里扫描全部 XAML 文件，逐个核对（功能规格 FR-7.6）。
/// </summary>
public sealed class XamlLocalizationKeyTests
{
    private static readonly Regex MarkupStartPattern = new(@"\{loc:", RegexOptions.Compiled);

    private static readonly Regex KeyPattern = new(
        @"\{loc:Loc(?:Extension)?\s+Key=(?<key>[^},\s]+)",
        RegexOptions.Compiled);

    [Fact]
    public void EveryKeyUsedInXaml_ExistsInEveryCatalog()
    {
        SortedSet<string> keys = CollectKeys();

        Assert.NotEmpty(keys);
        foreach ((string language, IReadOnlyDictionary<string, string> catalog) in LocalizationCatalogTests.LoadAll())
        {
            foreach (string key in keys)
            {
                Assert.True(catalog.ContainsKey(key), $"'{key}' is used in XAML but missing from '{language}'.");
            }
        }
    }

    private static SortedSet<string> CollectKeys()
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in EnumerateXamlFiles(Repository.Resolve("src", "RandPlay.App")))
        {
            string xaml = File.ReadAllText(file);
            MatchCollection keyMatches = KeyPattern.Matches(xaml);

            // 有写法是这里没识别的（比如带引号的 Key）：宁可直接失败，也不要漏检。
            Assert.True(
                keyMatches.Count == MarkupStartPattern.Matches(xaml).Count,
                $"'{file}' contains a LocExtension whose Key could not be read.");

            foreach (Match match in keyMatches)
            {
                keys.Add(match.Groups["key"].Value);
            }
        }

        return keys;
    }

    private static IEnumerable<string> EnumerateXamlFiles(string directory)
    {
        foreach (string file in Directory.EnumerateFiles(directory, "*.axaml"))
        {
            yield return file;
        }

        foreach (string child in Directory.EnumerateDirectories(directory))
        {
            if (Path.GetFileName(child) is "bin" or "obj")
            {
                continue;
            }

            foreach (string file in EnumerateXamlFiles(child))
            {
                yield return file;
            }
        }
    }
}
