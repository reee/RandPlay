using System.Text.Json;
using RandPlay.Core.Settings;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.Core.Tests;

public sealed class SettingsCodecTests
{
    [Fact]
    public void RoundTrip_PreservesEveryField()
    {
        var original = new AppSettings
        {
            Directory = QualifiedDirectory.For(@"Videos\中文 目录"),
            FileTypeId = FileTypeId.Custom,
            CustomExtensions = "*.mkv; MP4",
            Language = LanguageId.ChineseSimplified,
            Hotkey = new HotkeySettings
            {
                Enabled = false,
                Modifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt,
                Key = "F5",
            },
        };

        AppSettings restored = SettingsCodec.Deserialize(SettingsCodec.Serialize(original));

        // AppSettings 是记录类型：逐个字段比较，快捷键这个嵌套记录也包括在内。
        Assert.Equal(original, restored);
    }

    [Fact]
    public void Serialize_UsesLowercaseEnumStringsAndKeepsTextReadable()
    {
        var settings = new AppSettings
        {
            Directory = @"D:\视频",
            FileTypeId = FileTypeId.Image,
            Language = LanguageId.English,
            Hotkey = new HotkeySettings { Modifiers = HotkeyModifiers.Win | HotkeyModifiers.Control, Key = "R" },
        };

        string json = SettingsCodec.Serialize(settings);

        // DR-3：写出去的永远是当前版本。
        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"directory\": \"D:\\\\视频\"", json);
        Assert.Contains("\"fileTypeId\": \"image\"", json);
        Assert.Contains("\"language\": \"en\"", json);
        Assert.Contains("\"modifiers\": [\n      \"control\",\n      \"win\"\n    ]", json);
    }

    [Fact]
    public void Deserialize_EmptyObject_UsesDefaults()
    {
        AppSettings settings = SettingsCodec.Deserialize("{}");

        // FR-8.7：默认快捷键字面固定为启用的 Ctrl+Shift+R，不依赖 CreateDefault 的实现。
        Assert.True(settings.Hotkey.Enabled);
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Shift, settings.Hotkey.Modifiers);
        Assert.Equal("R", settings.Hotkey.Key);
    }

    // FR-2.1、§6.1：五种类型的文件字符串固定，且各自往返一致。
    [Theory]
    [InlineData(FileTypeId.Video, "video")]
    [InlineData(FileTypeId.VideoAll, "videoAll")]
    [InlineData(FileTypeId.Image, "image")]
    [InlineData(FileTypeId.ImageAll, "imageAll")]
    [InlineData(FileTypeId.Custom, "custom")]
    public void FileTypeId_RoundTrips_WithFixedStrings(FileTypeId id, string code)
    {
        string json = SettingsCodec.Serialize(new AppSettings { FileTypeId = id });

        Assert.Contains($"\"fileTypeId\": \"{code}\"", json);
        Assert.Equal(id, SettingsCodec.Deserialize(json).FileTypeId);
    }

    // §6.1：旧设置文件的 "video" / "image" 不作迁移，直接对应常见视频 / 常见图像（即现在的 Video / Image）；
    // 新值与旧值一样按大小写不敏感解析（DR-2）。
    [Theory]
    [InlineData("video", FileTypeId.Video)]
    [InlineData("image", FileTypeId.Image)]
    [InlineData("VIDEOALL", FileTypeId.VideoAll)]
    [InlineData("ImageAll", FileTypeId.ImageAll)]
    [InlineData("Custom", FileTypeId.Custom)]
    public void Deserialize_FileTypeValues_MapCaseInsensitively(string code, FileTypeId expected)
    {
        Assert.Equal(expected, SettingsCodec.Deserialize($$"""{ "fileTypeId": "{{code}}" }""").FileTypeId);
    }

    // §6.1 + FR-2.2 兼容链路：旧设置文件里的 "video" / "image" 经解析后落到常见视频 / 常见图像，
    // 再由 ExtensionSet.Resolve 得到扩充后的预设清单（17 项与 14 项，内容在 ExtensionSetTests 里逐项钉死）。
    [Theory]
    [InlineData("video", 17)]
    [InlineData("image", 14)]
    public void LegacyFileType_ResolvesToTheExpandedCommonPreset(string code, int expectedCount)
    {
        AppSettings settings = SettingsCodec.Deserialize($$"""{ "fileTypeId": "{{code}}", "customExtensions": "mkv" }""");

        IReadOnlyList<string> extensions = ExtensionSet.Resolve(settings.FileTypeId, settings.CustomExtensions);

        Assert.Equal(expectedCount, extensions.Count);
        Assert.Equal(ExtensionSet.BuiltIn(settings.FileTypeId), extensions);
    }

    [Fact]
    public void Deserialize_UnknownEnumValue_FallsBackForThatFieldOnly()
    {
        string directory = QualifiedDirectory.For("media/video");
        string json = $$"""{ "directory": "{{directory}}", "fileTypeId": "bogus", "language": "xx" }""";

        AppSettings settings = SettingsCodec.Deserialize(json);

        Assert.Equal(directory, settings.Directory);
        Assert.Equal(FileTypeId.Video, settings.FileTypeId);
        Assert.Equal(LanguageId.Auto, settings.Language);
    }

    [Fact]
    public void Deserialize_WrongFieldType_FallsBackForThatFieldOnly()
    {
        const string json = """{ "directory": 42, "schemaVersion": "1", "customExtensions": "mkv" }""";

        AppSettings settings = SettingsCodec.Deserialize(json);

        Assert.Equal("", settings.Directory);
        Assert.Equal("mkv", settings.CustomExtensions);
    }

    // §6.1 DR-2 澄清：directory 非空但不是完全限定路径 → 仅该字段回退 ""，其余字段照常读取。
    [Theory]
    [InlineData("media")]
    [InlineData("a/b")]
    [InlineData("./videos")]
    public void Deserialize_RelativeDirectory_FallsBackToEmpty(string directory)
    {
        string json = $$"""{ "directory": "{{directory}}", "fileTypeId": "custom", "language": "en" }""";

        AppSettings settings = SettingsCodec.Deserialize(json);

        Assert.Equal("", settings.Directory);
        Assert.Equal(FileTypeId.Custom, settings.FileTypeId);
        Assert.Equal(LanguageId.English, settings.Language);
    }

    [Fact]
    public void Deserialize_FullyQualifiedDirectory_IsPreserved()
    {
        string directory = QualifiedDirectory.For("media");
        string json = $$"""{ "directory": "{{directory}}" }""";

        Assert.Equal(directory, SettingsCodec.Deserialize(json).Directory);
    }

    // 空串表示"尚未选择文件夹"，原样保留（默认目录也是 ""，所以再看一个字段确认文件被读到了）。
    [Fact]
    public void Deserialize_EmptyDirectory_IsPreservedAsEmpty()
    {
        const string json = """{ "directory": "", "fileTypeId": "custom" }""";

        AppSettings settings = SettingsCodec.Deserialize(json);

        Assert.Equal("", settings.Directory);
        Assert.Equal(FileTypeId.Custom, settings.FileTypeId);
    }

    [Fact]
    public void Deserialize_EnumStrings_IgnoreCase()
    {
        const string json = """{ "fileTypeId": "CUSTOM", "language": "ZH-cn" }""";

        AppSettings settings = SettingsCodec.Deserialize(json);

        Assert.Equal(FileTypeId.Custom, settings.FileTypeId);
        Assert.Equal(LanguageId.ChineseSimplified, settings.Language);
    }

    [Fact]
    public void Deserialize_Hotkey_FallsBackPiecewise()
    {
        const string json = """
            { "hotkey": { "enabled": "yes", "modifiers": ["hyper", "ALT"], "key": " pageup " } }
            """;

        HotkeySettings hotkey = SettingsCodec.Deserialize(json).Hotkey;

        Assert.True(hotkey.Enabled);
        Assert.Equal(HotkeyModifiers.Alt, hotkey.Modifiers);
        // §6.3：清单内的名称规范为精确拼写（" pageup " → "PageUp"）。
        Assert.Equal("PageUp", hotkey.Key);
    }

    [Fact]
    public void Deserialize_HotkeyWithoutAnyKnownModifier_UsesDefaultModifiers()
    {
        const string json = """{ "hotkey": { "modifiers": ["hyper"] } }""";

        HotkeySettings hotkey = SettingsCodec.Deserialize(json).Hotkey;

        Assert.Equal(HotkeySettings.DefaultModifiers, hotkey.Modifiers);
    }

    [Fact]
    public void Deserialize_HotkeyOfWrongShape_UsesDefaultHotkey()
    {
        const string json = """{ "hotkey": "Ctrl+R" }""";

        Assert.Equal(new HotkeySettings(), SettingsCodec.Deserialize(json).Hotkey);
    }

    [Fact]
    public void Deserialize_UnknownProperty_IsIgnored()
    {
        string directory = QualifiedDirectory.For("tmp");
        string json = $$"""{ "futureField": { "a": 1 }, "directory": "{{directory}}" }""";

        Assert.Equal(directory, SettingsCodec.Deserialize(json).Directory);
    }

    [Theory]
    [InlineData("auto", LanguageId.Auto)]
    [InlineData("AUTO", LanguageId.Auto)]
    [InlineData("en", LanguageId.English)]
    [InlineData("zh-cn", LanguageId.ChineseSimplified)]
    public void Deserialize_LanguageCodes_MapToSettings(string code, LanguageId expected)
    {
        Assert.Equal(expected, SettingsCodec.Deserialize($$"""{ "language": "{{code}}" }""").Language);
    }

    // DR-3：读取时不看版本号，字段照常读取。
    [Fact]
    public void Deserialize_OtherSchemaVersion_StillReadsRecognizedFields()
    {
        string directory = QualifiedDirectory.For("videos");
        string json = $$"""{ "schemaVersion": 99, "directory": "{{directory}}", "customExtensions": ".mkv" }""";

        AppSettings settings = SettingsCodec.Deserialize(json);

        Assert.Equal(directory, settings.Directory);
        Assert.Equal(".mkv", settings.CustomExtensions);
    }

    // DR-2：修饰键列表里重复的项合并为一项。
    [Fact]
    public void Deserialize_DuplicateModifiers_AreMerged()
    {
        const string json = """{ "hotkey": { "modifiers": ["control", "CONTROL", "shift", "ctrl"] } }""";

        HotkeySettings hotkey = SettingsCodec.Deserialize(json).Hotkey;

        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Shift, hotkey.Modifiers);
    }

    // §6.1 DR-2 澄清：空数组（以及只含未知项的数组，见另一测试）都回退默认修饰键。
    [Fact]
    public void Deserialize_EmptyModifierList_UsesDefaultModifiers()
    {
        const string json = """{ "hotkey": { "modifiers": [] } }""";

        HotkeySettings hotkey = SettingsCodec.Deserialize(json).Hotkey;

        Assert.Equal(HotkeySettings.DefaultModifiers, hotkey.Modifiers);
    }

    // §6.1 DR-2 澄清 + §6.3：清单内的键名规范为精确拼写；非空且不在清单内的键仅该字段回退默认按键；
    // 空串（含全空白）仍表示未设置，不回退。
    [Theory]
    [InlineData("pageup", "PageUp")]
    [InlineData("PAGEDOWN", "PageDown")]
    [InlineData("f12", "F12")]
    [InlineData("d3", "D3")]
    [InlineData("Bogus", "R")]
    [InlineData("page up", "R")]
    [InlineData("ctrl", "R")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void Deserialize_HotkeyKey_CanonicalizesOrFallsBack(string key, string expected)
    {
        string json = $$"""{ "hotkey": { "key": "{{key}}" } }""";

        Assert.Equal(expected, SettingsCodec.Deserialize(json).Hotkey.Key);
    }

    // §6.3：写出的按键名一律是清单中的规范拼写，读回后保持稳定。
    [Fact]
    public void Serialize_WritesCanonicalKeySpelling()
    {
        var settings = new AppSettings { Hotkey = new HotkeySettings { Key = " pageup " } };

        string json = SettingsCodec.Serialize(settings);

        Assert.Contains("\"key\": \"PageUp\"", json);
        Assert.Equal("PageUp", SettingsCodec.Deserialize(json).Hotkey.Key);
    }

    // §6.3：序列化只写出清单拼写；清单外的内存值回退默认按键，空串仍表示未设置。
    [Theory]
    [InlineData("Bogus", "R")]
    [InlineData(" pageup ", "PageUp")]
    [InlineData("", "")]
    public void Serialize_HotkeyKey_IsCanonicalOrDefault(string key, string expected)
    {
        var settings = new AppSettings { Hotkey = new HotkeySettings { Key = key } };

        string json = SettingsCodec.Serialize(settings);

        Assert.Contains($"\"key\": \"{expected}\"", json);
    }

    // JsonDocument.Parse 抛出的是 JsonException 的派生类（如 JsonReaderException），这里只要求是它的子类。
    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1, 2]")]
    [InlineData("\"text\"")]
    public void Deserialize_MalformedDocument_ThrowsJsonException(string json)
    {
        Assert.ThrowsAny<JsonException>(() => SettingsCodec.Deserialize(json));
    }

    [Theory]
    [InlineData("R", "R")]
    [InlineData(" r ", "R")]
    [InlineData("d1", "D1")]
    [InlineData("pageUp", "PageUp")]
    [InlineData("PAGEUP", "PageUp")]
    [InlineData("f24", "F24")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    // 清单外的值保持旧的宽松行为：仅去空白并把首字母大写。
    [InlineData("bogus", "Bogus")]
    [InlineData("F1x", "F1x")]
    public void NormalizeKey_TrimsAndCapitalizesFirstLetter(string? input, string expected)
    {
        Assert.Equal(expected, SettingsCodec.NormalizeKey(input));
    }
}
