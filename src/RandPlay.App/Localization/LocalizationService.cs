using System.Globalization;
using System.Reflection;
using System.Text.Json;
using RandPlay.Core.Settings;

namespace RandPlay.App.Localization;

/// <summary>
/// 界面文案的读取与界面语言的切换（功能规格 §5.7）。
/// 文案来自内嵌的 JSON 文案表，文件名即语言代码（RandPlay.Locale.&lt;语言代码&gt;.json），
/// 按需加载并缓存；没有对应文案表的语言回退到默认语言。
/// 只应在界面线程上使用。
/// </summary>
public sealed class LocalizationService
{
    internal const string ResourcePrefix = "RandPlay.Locale.";
    internal const string ResourceSuffix = ".json";

    private static readonly Lazy<LocalizationService> LazyInstance = new(() => new LocalizationService());

    // 语言代码 → 文案表。已确认没有文案表的语言缓存为默认文案表。
    private readonly Dictionary<string, IReadOnlyDictionary<string, string>> _catalogs = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, string> _catalog;
    private CultureInfo _culture;

    private LocalizationService()
    {
        IReadOnlyDictionary<string, string> defaultCatalog = TryLoadCatalog(LanguageIds.DefaultCode)
            ?? throw new InvalidOperationException(
                $"The default locale resource '{ResourcePrefix}{LanguageIds.DefaultCode}{ResourceSuffix}' is missing.");
        _catalogs[LanguageIds.DefaultCode] = defaultCatalog;
        _catalog = defaultCatalog;
        _culture = LoadCulture(LanguageIds.DefaultCode);
        CurrentLanguage = LanguageIds.DefaultCode;

        // 启动时跟随系统语言，保证主窗口创建之前文案已经就绪。
        ApplySetting(LanguageId.Auto);
    }

    /// <summary>进程内唯一的实例。首次访问时加载默认文案表。</summary>
    public static LocalizationService Instance => LazyInstance.Value;

    /// <summary>当前生效的语言代码，例如 "en" 或 "zh-CN"。</summary>
    public string CurrentLanguage { get; private set; }

    /// <summary>数字与日期的显示所用的文化，随界面语言变化（FR-7.5）。</summary>
    public CultureInfo Culture => _culture;

    /// <summary>界面语言发生变化后触发。</summary>
    public event EventHandler? LanguageChanged;

    /// <summary>取指定键的文案模板（含未填充的占位符）。</summary>
    /// <exception cref="InvalidOperationException">Debug 构建下键不存在时抛出，让拼错的键在开发期就暴露。</exception>
    public string this[string key]
    {
        get
        {
            if (_catalog.TryGetValue(key, out string? template))
            {
                return template;
            }

#if DEBUG
            throw new InvalidOperationException($"Missing localized string '{key}' in '{CurrentLanguage}'.");
#else
            return key;
#endif
        }
    }

    /// <summary>取文案并用当前文化填充占位符。</summary>
    public string Format(string key, params object?[] arguments)
    {
        string template = this[key];
        return arguments.Length == 0 ? template : string.Format(_culture, template, arguments);
    }

    /// <summary>
    /// 取默认（英文）文案表里指定键的文本：命令行输出固定为英文，不随界面语言变化（FR-9.7）。
    /// 默认文案表已由构造器加载进缓存，这里只读缓存；缺少该文案表时按构造器的报错路径失败。
    /// </summary>
    public string EnglishText(string key) => _catalogs[LanguageIds.DefaultCode][key];

    /// <summary>按设置值切换语言；"跟随系统"在此时解析（FR-7.3）。</summary>
    public void ApplySetting(LanguageId setting)
        => ChangeLanguage(setting == LanguageId.Auto ? ResolveAutoLanguage() : setting.ToCode());

    /// <summary>切换到指定语言；没有这门语言的文案表时回退到默认语言。语言没有变化时不触发事件。</summary>
    public void ChangeLanguage(string language)
    {
        string code = IsAvailable(language) ? language : LanguageIds.DefaultCode;
        if (string.Equals(code, CurrentLanguage, StringComparison.Ordinal))
        {
            return;
        }

        _catalog = _catalogs[code];
        _culture = LoadCulture(code);
        CurrentLanguage = code;
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>返回一个在订阅时给出当前文案、并在语言变化时再次给出的可观察对象。</summary>
    public IObservable<string> Observe(string key) => new LocalizedValue(this, key);

    /// <summary>
    /// "跟随系统"的判定（FR-7.3）：依次看给定的文化，
    /// 第一个"主语言为 zh、且既非繁体也不属于台湾、香港、澳门"的文化决定使用简体中文；都不满足时使用默认语言。
    /// </summary>
    public static string ResolveAutoLanguage(params CultureInfo[] cultures)
    {
        foreach (CultureInfo culture in cultures)
        {
            if (IsSimplifiedChinese(culture))
            {
                return LanguageId.ChineseSimplified.ToCode();
            }
        }

        return LanguageIds.DefaultCode;
    }

    private static string ResolveAutoLanguage()
        => ResolveAutoLanguage(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);

    private static bool IsSimplifiedChinese(CultureInfo culture)
    {
        string name = culture.Name;
        if (!name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        bool traditional =
            name.Contains("Hant", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase);

        return !traditional;
    }

    private bool IsAvailable(string language)
    {
        if (_catalogs.ContainsKey(language))
        {
            return true;
        }

        IReadOnlyDictionary<string, string>? loaded = TryLoadCatalog(language);
        if (loaded is null)
        {
            return false;
        }

        _catalogs[language] = loaded;
        return true;
    }

    /// <summary>读取指定语言的文案表；没有这份文案文件时返回 <c>null</c>。</summary>
    internal static IReadOnlyDictionary<string, string>? TryLoadCatalog(string language)
    {
        string resourceName = ResourcePrefix + language + ResourceSuffix;
        using Stream? stream = typeof(LocalizationService).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            return null;
        }

        var options = new JsonSerializerOptions
        {
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream, options)
            ?? throw new InvalidOperationException($"The locale resource '{resourceName}' is empty.");
    }

    /// <summary>程序集里所有文案文件对应的语言代码，按字母排序。</summary>
    internal static IReadOnlyList<string> DiscoverLanguages()
        => typeof(LocalizationService).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)
                && name.EndsWith(ResourceSuffix, StringComparison.Ordinal))
            .Select(name => name[ResourcePrefix.Length..^ResourceSuffix.Length])
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

    /// <summary>系统缺少 ICU（不变区域性模式）时没有具名文化，退回不变文化，界面照常显示。</summary>
    private static CultureInfo LoadCulture(string language)
    {
        try
        {
            return CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    private sealed class LocalizedValue(LocalizationService owner, string key) : IObservable<string>
    {
        public IDisposable Subscribe(IObserver<string> observer)
        {
            ArgumentNullException.ThrowIfNull(observer);

            void OnLanguageChanged(object? sender, EventArgs eventArgs) => observer.OnNext(owner[key]);

            owner.LanguageChanged += OnLanguageChanged;
            observer.OnNext(owner[key]);
            return new Subscription(() => owner.LanguageChanged -= OnLanguageChanged);
        }
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        private Action? _unsubscribe = unsubscribe;

        public void Dispose() => Interlocked.Exchange(ref _unsubscribe, null)?.Invoke();
    }
}
