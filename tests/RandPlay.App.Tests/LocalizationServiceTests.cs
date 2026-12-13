using System.Globalization;
using RandPlay.App.Localization;
using RandPlay.App.Startup;
using RandPlay.Core.Settings;
using Xunit;

namespace RandPlay.App.Tests;

// 进程内只有一个 LocalizationService：下面的测试会切换它的语言，不能与其他读取它的测试并行。
[Collection("Localization")]
public sealed class LocalizationServiceTests
{
    // FR-7.3：主语言为 zh，且既非繁体也不属于台湾、香港、澳门。
    [Theory]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("zh-Hans-CN", "zh-CN")]
    [InlineData("zh", "zh-CN")]
    [InlineData("zh-SG", "zh-CN")]
    [InlineData("zh-TW", "en")]
    [InlineData("zh-HK", "en")]
    [InlineData("zh-MO", "en")]
    [InlineData("zh-Hant", "en")]
    [InlineData("zh-Hant-TW", "en")]
    [InlineData("en-US", "en")]
    [InlineData("ja-JP", "en")]
    [InlineData("", "en")]
    public void ResolveAutoLanguage_UsesSimplifiedChineseOnlyForSimplifiedChineseCultures(
        string cultureName,
        string expected)
    {
        Assert.Equal(expected, LocalizationService.ResolveAutoLanguage(new CultureInfo(cultureName)));
    }

    [Fact]
    public void ResolveAutoLanguage_RegionalFormatDecidesBeforeUiLanguage()
    {
        string Resolve(string regionalFormat, string uiLanguage)
            => LocalizationService.ResolveAutoLanguage(new CultureInfo(regionalFormat), new CultureInfo(uiLanguage));

        Assert.Equal("zh-CN", Resolve("zh-CN", "en-US"));
        Assert.Equal("zh-CN", Resolve("en-US", "zh-CN"));
        Assert.Equal("zh-CN", Resolve("zh-TW", "zh-CN"));
        Assert.Equal("en", Resolve("zh-TW", "en-US"));
    }

    [Fact]
    public void ChangeLanguage_SwitchesTextAndCulture_AndNotifiesSubscribersUntilTheyDispose()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            var observer = new RecordingObserver();
            IDisposable subscription = localization.Observe(LocKeys.SettingsFileTypeVideo).Subscribe(observer);
            Assert.Equal(localization[LocKeys.SettingsFileTypeVideo], observer.Latest);

            localization.ChangeLanguage(LanguageId.ChineseSimplified.ToCode());

            Assert.Equal(LanguageId.ChineseSimplified.ToCode(), localization.CurrentLanguage);
            Assert.Equal(localization.CurrentLanguage, localization.Culture.Name);
            Assert.Equal(localization[LocKeys.SettingsFileTypeVideo], observer.Latest);

            subscription.Dispose();
            observer.Latest = null;
            localization.ChangeLanguage(LanguageIds.DefaultCode);

            Assert.Null(observer.Latest);
            Assert.Null(observer.Error);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    [Fact]
    public void ChangeLanguage_UnavailableLanguage_FallsBackToTheDefault()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);

            localization.ChangeLanguage("xx-YY");

            Assert.Equal(LanguageIds.DefaultCode, localization.CurrentLanguage);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    [Fact]
    public void ChangeLanguage_SameLanguage_DoesNotNotify()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        int raised = 0;
        void OnLanguageChanged(object? sender, EventArgs args) => raised++;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            localization.LanguageChanged += OnLanguageChanged;

            localization.ChangeLanguage(LanguageIds.DefaultCode);

            Assert.Equal(0, raised);
        }
        finally
        {
            localization.LanguageChanged -= OnLanguageChanged;
            localization.ChangeLanguage(original);
        }
    }

    [Fact]
    public void ApplySetting_UsesTheLanguageOfTheSetting()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ApplySetting(LanguageId.ChineseSimplified);
            Assert.Equal(LanguageId.ChineseSimplified.ToCode(), localization.CurrentLanguage);

            localization.ApplySetting(LanguageId.English);
            Assert.Equal(LanguageIds.DefaultCode, localization.CurrentLanguage);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // FR-9.7：命令行输出固定为英文。EnglishText 始终返回附录 B 的英文文本，不随界面语言变化；
    // 对照断言证明界面文案确实切走了，不是恰好停在英文。
    [Fact]
    public void EnglishText_ReturnsAppendixBEnglish_NotAffectedByUiLanguage()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        const string Expected = "RandPlay is already running but is not responding.";
        try
        {
            localization.ChangeLanguage(LanguageId.ChineseSimplified.ToCode());

            Assert.Equal(Expected, localization.EnglishText(LocKeys.ErrorInstanceUnresponsive));
            Assert.NotEqual(Expected, localization[LocKeys.ErrorInstanceUnresponsive]);
            // FR-9.4 的命令行提示走的就是这条路径。
            Assert.Equal(Expected, InstanceHandoff.UnresponsiveMessage);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // .NET 基础库没有 Subscribe(Action) 这类便捷扩展，观察者要自己写。
    private sealed class RecordingObserver : IObserver<string>
    {
        public string? Latest { get; set; }

        public Exception? Error { get; private set; }

        public void OnNext(string value) => Latest = value;

        public void OnError(Exception error) => Error = error;

        public void OnCompleted()
        {
        }
    }
}
