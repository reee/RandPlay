using RandPlay.Core.Settings;
using Xunit;

namespace RandPlay.Core.Tests;

public sealed class LanguageIdsTests
{
    [Fact]
    public void ToCode_CoversEveryConcreteLanguage_AndRoundTrips()
    {
        foreach (LanguageId language in Enum.GetValues<LanguageId>())
        {
            if (language == LanguageId.Auto)
            {
                Assert.Equal(LanguageIds.AutoCode, language.ToCode());
                continue;
            }

            string code = language.ToCode();

            Assert.NotEqual(LanguageIds.AutoCode, code);
            Assert.Equal(language, LanguageIds.FromCode(code));
        }
    }

    [Fact]
    public void FromCode_IgnoresCase()
    {
        Assert.Equal(LanguageId.ChineseSimplified, LanguageIds.FromCode("ZH-cn"));
        Assert.Equal(LanguageId.English, LanguageIds.FromCode("EN"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("auto")]
    [InlineData("xx")]
    public void FromCode_AutoOrUnregisteredCode_IsNull(string? code)
    {
        Assert.Null(LanguageIds.FromCode(code));
    }
}
