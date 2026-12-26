using System.Reflection;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Markup.Xaml;
using RandPlay.App.Localization;
using RandPlay.Core.Settings;
using Xunit;

namespace RandPlay.App.Tests;

// 切换进程内唯一的 LocalizationService 的语言，并反射统计它的 LanguageChanged 处理器数量。
[Collection("Localization")]
public sealed class LocExtensionTests
{
    // AUD-05：作用域订阅源先给出初值与语言更新；Stop 后不再发射，且语言事件处理器随之全部脱钩——
    // 反复打开的窗口（设置对话框）不再逐次累积订阅。
    [Fact]
    public void LocalizedBindingSource_NotifiesUntilStopped_AndDetachesEveryHandlerOnStop()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            int baseline = CountLanguageChangedHandlers(localization);
            string english = localization[LocKeys.SettingsFileTypeVideo];

            var source = new LocExtension.LocalizedBindingSource(localization, LocKeys.SettingsFileTypeVideo);
            var observer = new RecordingObserver();
            source.Subscribe(observer);

            Assert.Equal(english, observer.Latest);
            Assert.Equal(baseline, CountLanguageChangedHandlers(localization));

            source.Activate();
            Assert.Equal(baseline + 1, CountLanguageChangedHandlers(localization));

            localization.ChangeLanguage(LanguageId.ChineseSimplified.ToCode());
            string chinese = localization[LocKeys.SettingsFileTypeVideo];
            Assert.NotEqual(english, chinese);
            Assert.Equal(chinese, observer.Latest);

            source.Stop();
            observer.Latest = null;
            localization.ChangeLanguage(LanguageIds.DefaultCode);

            Assert.Null(observer.Latest);
            Assert.Equal(baseline, CountLanguageChangedHandlers(localization));

            // Stop 之后的新订阅：拿到当前初值，但立刻结束，不再跟随语言变化。
            string lateEnglish = localization[LocKeys.SettingsFileTypeVideo];
            var lateObserver = new RecordingObserver();
            source.Subscribe(lateObserver);
            Assert.Equal(lateEnglish, lateObserver.Latest);

            localization.ChangeLanguage(LanguageId.ChineseSimplified.ToCode());

            Assert.Equal(lateEnglish, lateObserver.Latest);
            Assert.Equal(baseline, CountLanguageChangedHandlers(localization));
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // AUD-05：单独释放某一个订阅（绑定目标被换下时的正常路径）只摘掉它自己，其余观察者照常收到更新。
    [Fact]
    public void LocalizedBindingSource_DisposingOneSubscription_LeavesTheOthersAlive()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            int baseline = CountLanguageChangedHandlers(localization);

            var source = new LocExtension.LocalizedBindingSource(localization, LocKeys.SettingsFileTypeVideo);
            var first = new RecordingObserver();
            var second = new RecordingObserver();
            IDisposable firstSubscription = source.Subscribe(first);
            source.Subscribe(second);
            source.Activate();
            Assert.Equal(baseline + 2, CountLanguageChangedHandlers(localization));

            firstSubscription.Dispose();
            first.Latest = null;
            localization.ChangeLanguage(LanguageId.ChineseSimplified.ToCode());

            Assert.Null(first.Latest);
            Assert.Equal(localization[LocKeys.SettingsFileTypeVideo], second.Latest);
            Assert.Equal(baseline + 1, CountLanguageChangedHandlers(localization));

            source.Stop();
            Assert.Equal(baseline, CountLanguageChangedHandlers(localization));
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // AUD-05：订阅发生在 Activate 之前时只拿初值，不挂语言事件；Activate 后刷新为当前文案并跟随变化，
    // Stop 脱钩；Activate / Stop 都是幂等的。
    [Fact]
    public void LocalizedBindingSource_SubscribeBeforeActivate_DelaysLanguageSubscriptionUntilActivated()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            int baseline = CountLanguageChangedHandlers(localization);
            string english = localization[LocKeys.SettingsFileTypeVideo];

            var source = new LocExtension.LocalizedBindingSource(localization, LocKeys.SettingsFileTypeVideo);
            var observer = new RecordingObserver();
            source.Subscribe(observer);

            Assert.Equal(english, observer.Latest);
            Assert.Equal(baseline, CountLanguageChangedHandlers(localization));

            // 激活前语言变化：观察者不更新，也不增加处理器。
            localization.ChangeLanguage(LanguageId.ChineseSimplified.ToCode());
            string chinese = localization[LocKeys.SettingsFileTypeVideo];
            Assert.NotEqual(english, chinese);
            Assert.Equal(english, observer.Latest);
            Assert.Equal(baseline, CountLanguageChangedHandlers(localization));

            // Activate 刷新为当前文案并挂上语言订阅；重复调用不会重复挂钩。
            source.Activate();
            source.Activate();
            Assert.Equal(chinese, observer.Latest);
            Assert.Equal(baseline + 1, CountLanguageChangedHandlers(localization));

            localization.ChangeLanguage(LanguageIds.DefaultCode);
            Assert.Equal(english, observer.Latest);
            Assert.Equal(baseline + 1, CountLanguageChangedHandlers(localization));

            source.Stop();
            source.Stop();
            Assert.Equal(baseline, CountLanguageChangedHandlers(localization));
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // AUD-05 的兜底：加载器没提供 IProvideValueTarget 时不得抛异常——退化为原来的行为，照常返回绑定。
    [Fact]
    public void ProvideValue_WithoutTheTargetService_StillReturnsTheBinding()
    {
        var extension = new LocExtension { Key = LocKeys.SettingsFileTypeVideo };

        object value = extension.ProvideValue(new EmptyServiceProvider());

        Assert.IsAssignableFrom<BindingBase>(value);
    }

    // AUD-05：目标是有界面无归属控件的控件（脱离可视树）：就地解析归属窗口拿不到就退回附着监听，
    // 同样不得抛异常；在挂进可视树之前不激活语言订阅，LanguageChanged 处理器数量不变。
    // （"已挂到窗口上"与窗口 Closed 停止的路径要真实 Window / 可视树，无头宿主不在本工程的
    // 依赖里，故不测。）
    [Fact]
    public void ProvideValue_WithADetachedVisualTarget_StillReturnsTheBinding()
    {
        LocalizationService localization = LocalizationService.Instance;
        int baseline = CountLanguageChangedHandlers(localization);
        var extension = new LocExtension { Key = LocKeys.SettingsFileTypeVideo };

        object value = extension.ProvideValue(new TargetServiceProvider(new ContentControl()));

        Assert.IsAssignableFrom<BindingBase>(value);
        Assert.Equal(baseline, CountLanguageChangedHandlers(localization));
    }

    // 字段式事件的编译器后备字段与事件同名；借它间接统计当前挂在语言变化上的处理器数量。
    private static int CountLanguageChangedHandlers(LocalizationService service)
    {
        FieldInfo? field = typeof(LocalizationService)
            .GetField("LanguageChanged", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return (field!.GetValue(service) as Delegate)?.GetInvocationList().Length ?? 0;
    }

    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    // 只提供目标对象信息的加载器服务桩（TargetProperty 在生命周期挂钩里用不到）。
    private sealed class TargetServiceProvider(object target) : IServiceProvider
    {
        public object? GetService(Type serviceType)
            => serviceType == typeof(IProvideValueTarget) ? new TargetObjectProvider(target) : null;
    }

    private sealed class TargetObjectProvider(object target) : IProvideValueTarget
    {
        public object TargetObject { get; } = target;

        public object TargetProperty { get; } = new object();
    }

    private sealed class RecordingObserver : IObserver<string>
    {
        public string? Latest { get; set; }

        public void OnNext(string value) => Latest = value;

        public void OnError(Exception error)
        {
        }

        public void OnCompleted()
        {
        }
    }
}
