using RandPlay.Core;
using RandPlay.Core.Settings;
using Xunit;

namespace RandPlay.Core.Tests;

public sealed class ExtensionSetTests
{
    // FR-2.2：四组内置清单逐项与规格一致（小写、带点、Ordinal 升序、无重复）。
    [Fact]
    public void BuiltInPresets_MatchTheSpec()
    {
        Assert.Equal(new[] { ".3gp", ".avi", ".flv", ".m2ts", ".m4v", ".mkv", ".mov", ".mp4", ".mpeg", ".mpg", ".mts", ".ogv", ".rmvb", ".ts", ".vob", ".webm", ".wmv" }, ExtensionSet.CommonVideo);
        Assert.Equal(new[] { ".3g2", ".3gp", ".3gpp", ".3gpp2", ".amv", ".asf", ".avi", ".avm", ".avs", ".bik", ".bk2", ".divx", ".dv", ".dvb", ".f4v", ".fli", ".flv", ".fvt", ".fxm", ".gvi", ".gxf", ".h264", ".h265", ".hevc", ".ivf", ".m1v", ".m2p", ".m2t", ".m2ts", ".m2v", ".m4s", ".m4u", ".m4v", ".mj2", ".mjp2", ".mk3d", ".mkv", ".mov", ".movie", ".mp4", ".mpe", ".mpeg", ".mpg", ".mpg4", ".mpv", ".mts", ".mxf", ".mxu", ".nut", ".ogm", ".ogv", ".ogx", ".qt", ".rm", ".rmvb", ".roq", ".smk", ".smov", ".smpg", ".tod", ".ts", ".vob", ".webm", ".wmv", ".wtv", ".xvid", ".y4m" }, ExtensionSet.AllVideo);
        Assert.Equal(new[] { ".avif", ".bmp", ".gif", ".heic", ".heif", ".ico", ".jfif", ".jpeg", ".jpg", ".png", ".svg", ".tif", ".tiff", ".webp" }, ExtensionSet.CommonImage);
        Assert.Equal(new[] { ".3fr", ".ai", ".apng", ".arw", ".avif", ".bmp", ".cr2", ".cr3", ".cur", ".dds", ".dib", ".dng", ".dpx", ".emf", ".eps", ".erf", ".exr", ".fits", ".gif", ".hdr", ".heic", ".heif", ".ico", ".j2k", ".jfif", ".jp2", ".jpe", ".jpeg", ".jpg", ".jxl", ".jxr", ".kdc", ".ktx", ".ktx2", ".mrw", ".nef", ".nrw", ".orf", ".pbm", ".pcx", ".pef", ".pgm", ".png", ".pnm", ".ppm", ".psd", ".qoi", ".raf", ".ras", ".raw", ".rw2", ".sgi", ".srw", ".svg", ".tga", ".tif", ".tiff", ".wbmp", ".webp", ".wmf", ".x3f", ".xbm", ".xpm" }, ExtensionSet.AllImage);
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
    public void BuiltIn_MapsEachTypeToItsPreset()
    {
        Assert.Equal(ExtensionSet.CommonVideo, ExtensionSet.BuiltIn(FileTypeId.Video));
        Assert.Equal(ExtensionSet.AllVideo, ExtensionSet.BuiltIn(FileTypeId.VideoAll));
        Assert.Equal(ExtensionSet.CommonImage, ExtensionSet.BuiltIn(FileTypeId.Image));
        Assert.Equal(ExtensionSet.AllImage, ExtensionSet.BuiltIn(FileTypeId.ImageAll));
        Assert.Empty(ExtensionSet.BuiltIn(FileTypeId.Custom));
    }

    [Fact]
    public void Resolve_ForPresetTypes_IgnoresCustomInput()
    {
        Assert.Equal(ExtensionSet.CommonVideo, ExtensionSet.Resolve(FileTypeId.Video, "xyz"));
        Assert.Equal(ExtensionSet.AllVideo, ExtensionSet.Resolve(FileTypeId.VideoAll, "xyz"));
        Assert.Equal(ExtensionSet.CommonImage, ExtensionSet.Resolve(FileTypeId.Image, "xyz"));
        Assert.Equal(ExtensionSet.AllImage, ExtensionSet.Resolve(FileTypeId.ImageAll, "xyz"));
    }

    [Fact]
    public void Resolve_ForCustom_UsesParsedInput()
    {
        Assert.Equal(new[] { ".mkv" }, ExtensionSet.Resolve(FileTypeId.Custom, "*.MKV"));

        Assert.Empty(ExtensionSet.Resolve(FileTypeId.Custom, null));
    }
}
