using RandPlay.Core;
using RandPlay.Core.Settings;
using Xunit;

namespace RandPlay.Core.Tests;

public sealed class ExtensionSetTests
{
    [Fact]
    public void Presets_AreLowercaseDistinctAndSorted()
    {
        Assert.Equal(new[] { ".avi", ".mkv", ".mov", ".mp4", ".wmv" }, ExtensionSet.Video);
        Assert.Equal(new[] { ".bmp", ".gif", ".jpeg", ".jpg", ".png" }, ExtensionSet.Image);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" , ;")]
    [InlineData("*")]
    [InlineData(".")]
    public void ParseCustom_NothingUsable_IsEmpty(string? input)
    {
        Assert.Empty(ExtensionSet.ParseCustom(input));
    }

    [Theory]
    // FR-2.4：三种分隔符、前导 *、缺少的点、大小写。
    [InlineData("*.mkv; MP4", ".mkv|.mp4")]
    [InlineData("mkv, .mp4 mp3", ".mkv|.mp3|.mp4")]
    [InlineData(".MKV\t.mp4\n.AVI", ".avi|.mkv|.mp4")]
    // FR-2.5：去重、排序。
    [InlineData("mp4 .MP4 *.mp4", ".mp4")]
    [InlineData("wmv,avi", ".avi|.wmv")]
    // FR-2.4：不合法的标记被丢弃，合法的照常保留。
    [InlineData("a/b c\\d *.mkv* .?tar . x", ".x")]
    [InlineData("tar.gz", ".tar.gz")]
    [InlineData("视频", ".视频")]
    public void ParseCustom_ParsesTokens_AndDropsInvalidOnes(string input, string expected)
    {
        Assert.Equal(expected.Split('|'), ExtensionSet.ParseCustom(input));
    }

    [Fact]
    public void Resolve_ForPresetTypes_IgnoresCustomInput()
    {
        Assert.Equal(new[] { ".avi", ".mkv", ".mov", ".mp4", ".wmv" }, ExtensionSet.Resolve(FileTypeId.Video, "xyz"));
        Assert.Equal(new[] { ".bmp", ".gif", ".jpeg", ".jpg", ".png" }, ExtensionSet.Resolve(FileTypeId.Image, "xyz"));
    }

    [Fact]
    public void Resolve_ForCustom_UsesParsedInput()
    {
        Assert.Equal(new[] { ".mkv" }, ExtensionSet.Resolve(FileTypeId.Custom, "*.MKV"));

        Assert.Empty(ExtensionSet.Resolve(FileTypeId.Custom, null));
    }
}
