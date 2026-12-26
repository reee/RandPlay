using System.Text.Encodings.Web;
using System.Text.Json;

namespace RandPlay.Core.Settings;

/// <summary>
/// <c>settings.json</c> 的读写（功能规格 §6.1）。
/// 读取时逐字段容错：单个字段非法只让该字段回退默认值，不影响其余字段（DR-2）。
/// </summary>
public static class SettingsCodec
{
    private const string Video = "video";
    private const string VideoAll = "videoAll";
    private const string Image = "image";
    private const string ImageAll = "imageAll";
    private const string Custom = "custom";

    // 文件字符串 → 枚举。读取时大小写不敏感（DR-2）；旧值 "video" / "image" 即常见视频 / 常见图像（§6.1）。
    private static readonly Dictionary<string, FileTypeId> FileTypeValues = new(StringComparer.OrdinalIgnoreCase)
    {
        [Video] = FileTypeId.Video,
        [VideoAll] = FileTypeId.VideoAll,
        [Image] = FileTypeId.Image,
        [ImageAll] = FileTypeId.ImageAll,
        [Custom] = FileTypeId.Custom,
    };

    // 写入与解析共用的顺序：Ctrl、Shift、Alt、Win。
    private static readonly (string Name, HotkeyModifiers Flag)[] ModifierNames =
    [
        ("control", HotkeyModifiers.Control),
        ("shift", HotkeyModifiers.Shift),
        ("alt", HotkeyModifiers.Alt),
        ("win", HotkeyModifiers.Win),
    ];

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // 路径等字段含反斜杠与中文，保持原样可读。
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(AppSettings settings)
        => JsonSerializer.Serialize(SettingsFile.From(settings), WriteOptions);

    /// <summary>
    /// 解析设置文件的内容。只有 JSON 结构本身不合法时才抛出 <see cref="JsonException"/>；
    /// 字段缺失或取值非法一律回退默认值。
    /// </summary>
    public static AppSettings Deserialize(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The settings document must be a JSON object.");
        }

        AppSettings defaults = AppSettings.CreateDefault();
        return new AppSettings
        {
            Directory = ReadDirectory(root),
            FileTypeId = ParseFileTypeId(ReadString(root, "fileTypeId")) ?? defaults.FileTypeId,
            CustomExtensions = ReadString(root, "customExtensions") ?? defaults.CustomExtensions,
            Language = LanguageIds.FromCode(ReadString(root, "language")) ?? defaults.Language,
            Hotkey = ReadHotkey(root, defaults.Hotkey),
        };
    }

    /// <summary>
    /// 把按键名称规范为 §6.3 清单中的拼写；清单外的值退回"首字母大写"的宽松形式；空白视为未设置。
    /// 仅作宽松兼容辅助，不用于序列化：写入时只接受清单拼写，清单外的值写默认按键。
    /// </summary>
    public static string NormalizeKey(string? key)
    {
        string trimmed = (key ?? "").Trim();
        if (trimmed.Length == 0)
        {
            return "";
        }

        return HotkeyKeyNames.TryNormalize(trimmed, out string canonical)
            ? canonical
            : char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
    }

    private static HotkeySettings ReadHotkey(JsonElement root, HotkeySettings defaults)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("hotkey", out JsonElement hotkey)
            || hotkey.ValueKind != JsonValueKind.Object)
        {
            return defaults;
        }

        return new HotkeySettings
        {
            Enabled = ReadBoolean(hotkey, "enabled") ?? defaults.Enabled,
            // 一个有效修饰键都没有时整体回退默认值。
            Modifiers = ReadModifiers(hotkey) ?? defaults.Modifiers,
            Key = ReadKey(hotkey, defaults.Key),
        };
    }

    // §6.1 DR-2 澄清：key 缺失时用默认值；非空且不在 §6.3 清单内时仅该字段回退默认；
    // 空串（含全空白）仍表示未设置，不回退。
    private static string ReadKey(JsonElement hotkey, string fallback)
    {
        if (ReadString(hotkey, "key") is not string key)
        {
            return fallback;
        }

        return HotkeyKeyNames.TryNormalize(key, out string normalized) ? normalized : fallback;
    }

    /// <summary>修饰键列表里的未知项被忽略，重复的项合并为一项。</summary>
    private static HotkeyModifiers? ReadModifiers(JsonElement hotkey)
    {
        if (!hotkey.TryGetProperty("modifiers", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        HotkeyModifiers result = HotkeyModifiers.None;
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not string name)
            {
                continue;
            }

            foreach ((string candidate, HotkeyModifiers flag) in ModifierNames)
            {
                if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
                {
                    result |= flag;
                    break;
                }
            }
        }

        return result == HotkeyModifiers.None ? null : result;
    }

    private static FileTypeId? ParseFileTypeId(string? value)
        => value is not null && FileTypeValues.TryGetValue(value, out FileTypeId id) ? id : null;

    // §6.1 DR-2 澄清：directory 只接受空串或本平台完全限定的路径（与 FolderInputValidator 同一语义）；
    // 缺失或其余取值仅该字段回退 ""，其余字段照常读取。
    private static string ReadDirectory(JsonElement root)
        => ReadString(root, "directory") is { } value && (value.Length == 0 || Path.IsPathFullyQualified(value))
            ? value
            : "";

    private static string? ReadString(JsonElement parent, string name)
        => parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool? ReadBoolean(JsonElement parent, string name)
        => parent.TryGetProperty(name, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    // 枚举与文件字符串的映射放在外层类：嵌套的 DTO 里有同名属性，会遮蔽枚举类型名。

    // 未命名值抛异常，不静默落入某一类型；新增枚举成员时这里只是普通分支，记得同步。
    private static string ToFileTypeIdString(FileTypeId id) => id switch
    {
        FileTypeId.Video => Video,
        FileTypeId.VideoAll => VideoAll,
        FileTypeId.Image => Image,
        FileTypeId.ImageAll => ImageAll,
        FileTypeId.Custom => Custom,
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, "未知的文件类型。"),
    };

    // 与文件格式一一对应的可序列化形状；枚举以小写字符串表示。
    private sealed record SettingsFile
    {
        public int SchemaVersion { get; init; } = AppSettings.CurrentSchemaVersion;

        public string Directory { get; init; } = "";

        public string FileTypeId { get; init; } = Video;

        public string CustomExtensions { get; init; } = "";

        public string Language { get; init; } = LanguageIds.AutoCode;

        public HotkeyFile Hotkey { get; init; } = new();

        public static SettingsFile From(AppSettings settings) => new()
        {
            Directory = settings.Directory,
            FileTypeId = ToFileTypeIdString(settings.FileTypeId),
            CustomExtensions = settings.CustomExtensions,
            Language = settings.Language.ToCode(),
            Hotkey = HotkeyFile.From(settings.Hotkey),
        };
    }

    private sealed record HotkeyFile
    {
        public bool Enabled { get; init; } = true;

        public IReadOnlyList<string> Modifiers { get; init; } = [];

        public string Key { get; init; } = HotkeySettings.DefaultKey;

        public static HotkeyFile From(HotkeySettings hotkey) => new()
        {
            Enabled = hotkey.Enabled,
            Modifiers = ModifierNames
                .Where(entry => hotkey.Modifiers.HasFlag(entry.Flag))
                .Select(entry => entry.Name)
                .ToArray(),
            // §6.3：写出的按键名一律是清单中的规范拼写；清单外的值写默认按键，空串仍表示未设置。
            Key = HotkeyKeyNames.TryNormalize(hotkey.Key, out string normalized)
                ? normalized
                : HotkeySettings.DefaultKey,
        };
    }
}
