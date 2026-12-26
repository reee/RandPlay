using System.Text.RegularExpressions;
using RandPlay.Core;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// 打包脚本与仓库内容的一致性（AUD-08、AUD-21）：PKGBUILD 声明的运行时依赖、desktop 入口字段、
/// 打包脚本随包携带的文件、第三方声明覆盖的组件与图标资源——这些都是"改了一处忘了另一处"
/// 编译器和运行测试都发现不了的漂移，只能在源码层面互相钉死。
/// </summary>
public sealed class PackagingConsistencyTests
{
    // Avalonia 在 Arch 上实际加载的原生库（AUD-08）：运行时/图标/xdg-open、Wayland、
    // Skia 文字栈（fontconfig、freetype2）、GL 分发（libglvnd、mesa）、X11 回退全套。
    private static readonly string[] RequiredDepends =
    [
        "dotnet-runtime", "hicolor-icon-theme", "xdg-utils", "wayland", "libxkbcommon", "mesa",
        "fontconfig", "freetype2", "libglvnd",
        "libx11", "libxext", "libxrandr", "libxi", "libxcursor", "libxfixes",
    ];

    private static readonly string[] NotifiedComponents =
    [
        "Avalonia", "CommunityToolkit.Mvvm", "SkiaSharp", "HarfBuzzSharp",
        "MicroCom.Runtime", "NWayland", "Tmds.DBus.Protocol", "Avalonia.Angle.Windows.Natives",
    ];

    [Fact]
    public void PkgBuildIn_DeclaresAllRuntimeDependencies()
    {
        string pkgbuild = File.ReadAllText(Repository.Resolve("packaging", "arch", "PKGBUILD.in"));

        // depends=(...) 可能跨行、元素带引号：截到第一个右括号，再逐个取单引号内的包名。
        Match depends = Regex.Match(pkgbuild, @"^depends=\((?<items>[^)]*)\)", RegexOptions.Multiline);
        Assert.True(depends.Success, "PKGBUILD.in 里没有 depends=(...) 声明。");

        var declared = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match token in Regex.Matches(depends.Groups["items"].Value, @"'(?<name>[^']+)'"))
        {
            declared.Add(token.Groups["name"].Value);
        }

        Assert.NotEmpty(declared);
        foreach (string package in RequiredDepends)
        {
            Assert.True(declared.Contains(package), $"PKGBUILD.in 的 depends 缺少 {package}。");
        }
    }

    // desktop 入口必须与代码里的应用标识一致：Exec/Icon/StartupWMClass 任何一处漂移都会
    // 让 Wayland 的 AppId 匹配、图标解析或窗口归类失效。
    [Fact]
    public void DesktopEntry_MatchesTheAppIdentity()
    {
        string desktop = File.ReadAllText(Repository.Resolve("packaging", "arch", "randplay.desktop"));

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in desktop.Split('\n'))
        {
            int separator = line.IndexOf('=');
            if (separator > 0)
            {
                fields[line[..separator].Trim()] = line[(separator + 1)..].Trim();
            }
        }

        Assert.Equal("Application", fields.GetValueOrDefault("Type"));
        Assert.Equal("RandPlay", fields.GetValueOrDefault("Name"));
        Assert.Equal(AppInfo.DesktopAppId, fields.GetValueOrDefault("Exec"));
        Assert.Equal(AppInfo.DesktopAppId, fields.GetValueOrDefault("Icon"));
        Assert.Equal(AppInfo.DesktopAppId, fields.GetValueOrDefault("StartupWMClass"));
    }

    // 两个平台的打包脚本都必须随包携带许可与第三方声明；Arch 还要装 desktop 入口和图标。
    [Fact]
    public void PackagingScripts_ShipTheRequiredFiles()
    {
        string pack = File.ReadAllText(Repository.Resolve("packaging", "windows", "pack.ps1"));
        foreach (string file in new[] { "LICENSE", "README.md", "THIRD-PARTY-NOTICES.md" })
        {
            Assert.True(pack.Contains(file, StringComparison.Ordinal), $"pack.ps1 没有打包 {file}。");
        }

        string pkgbuild = File.ReadAllText(Repository.Resolve("packaging", "arch", "PKGBUILD.in"));
        foreach (string file in new[] { "LICENSE", "THIRD-PARTY-NOTICES.md", "randplay.desktop", "randplay.png" })
        {
            Assert.True(pkgbuild.Contains(file, StringComparison.Ordinal), $"PKGBUILD.in 的 package() 没有安装 {file}。");
        }
    }

    [Fact]
    public void ThirdPartyNotices_MentionTheShippedComponents()
    {
        string notices = File.ReadAllText(Repository.Resolve("THIRD-PARTY-NOTICES.md"));
        foreach (string component in NotifiedComponents)
        {
            Assert.True(
                notices.Contains(component, StringComparison.OrdinalIgnoreCase),
                $"THIRD-PARTY-NOTICES.md 没有提及 {component}。");
        }
    }

    [Fact]
    public void PackagedIconAssets_ExistAndAreNotEmpty()
    {
        foreach (string path in new[]
        {
            Repository.Resolve("packaging", "arch", "randplay.png"),
            Repository.Resolve("src", "RandPlay.App", "Assets", "RandPlay.ico"),
        })
        {
            var info = new FileInfo(path);
            Assert.True(info.Exists, $"打包图标不存在：{path}");
            Assert.True(info.Length > 0, $"打包图标是空文件：{path}");
        }
    }
}
