using System.Reflection;
using System.Text.RegularExpressions;
using RandPlay.App.Localization;
using RandPlay.Core.Settings;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>功能规格 FR-7.6、FR-7.7 的自动化保证。</summary>
public sealed class LocalizationCatalogTests
{
    private static readonly Regex PlaceholderPattern = new(@"\{\d+\}", RegexOptions.Compiled);

    private static readonly IReadOnlyDictionary<string, string> DefaultCatalog = LoadCatalog(LanguageIds.DefaultCode);

    [Fact]
    public void EveryConcreteLanguageHasACatalog()
    {
        IReadOnlyList<string> languages = LocalizationService.DiscoverLanguages();

        foreach (LanguageId language in Enum.GetValues<LanguageId>())
        {
            if (language != LanguageId.Auto)
            {
                Assert.Contains(language.ToCode(), languages);
            }
        }
    }

    [Fact]
    public void Catalogs_ShareTheSameKeys()
    {
        IEnumerable<string> expected = DefaultCatalog.Keys.OrderBy(key => key, StringComparer.Ordinal);

        foreach ((string language, IReadOnlyDictionary<string, string> catalog) in LoadAll())
        {
            Assert.True(expected.SequenceEqual(catalog.Keys.OrderBy(key => key, StringComparer.Ordinal)),
                $"'{language}' does not have the same keys as '{LanguageIds.DefaultCode}'.");
        }
    }

    [Fact]
    public void Catalogs_ShareTheSamePlaceholders()
    {
        foreach ((string language, IReadOnlyDictionary<string, string> catalog) in LoadAll())
        {
            foreach ((string key, string template) in catalog)
            {
                Assert.True(Placeholders(template).SequenceEqual(Placeholders(DefaultCatalog[key])),
                    $"'{key}' in '{language}' does not use the same placeholders as in '{LanguageIds.DefaultCode}'.");
            }
        }
    }

    [Fact]
    public void Catalogs_ContainEveryKeyReferencedByCode()
    {
        foreach ((string language, IReadOnlyDictionary<string, string> catalog) in LoadAll())
        {
            foreach (string key in ReferencedKeys())
            {
                Assert.True(catalog.ContainsKey(key), $"'{key}' is missing from '{language}'.");
            }
        }
    }

    [Fact]
    public void Catalogs_HaveNoBlankTemplates()
    {
        foreach ((string language, IReadOnlyDictionary<string, string> catalog) in LoadAll())
        {
            foreach ((string key, string template) in catalog)
            {
                Assert.False(string.IsNullOrWhiteSpace(template), $"'{key}' in '{language}' is blank.");
            }
        }
    }

    internal static IReadOnlyList<(string Language, IReadOnlyDictionary<string, string> Catalog)> LoadAll()
        => LocalizationService.DiscoverLanguages()
            .Select(language => (language, Catalog: LoadCatalog(language)))
            .ToArray();

    internal static IReadOnlyDictionary<string, string> LoadCatalog(string language)
        => LocalizationService.TryLoadCatalog(language)
            ?? throw new InvalidOperationException($"The locale resource for '{language}' is missing.");

    private static IEnumerable<string> ReferencedKeys()
        => typeof(LocKeys).GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!);

    private static IEnumerable<string> Placeholders(string template)
        => PlaceholderPattern.Matches(template)
            .Select(match => match.Value)
            .OrderBy(placeholder => placeholder, StringComparer.Ordinal);
}
