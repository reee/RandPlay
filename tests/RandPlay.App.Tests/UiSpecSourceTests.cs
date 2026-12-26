using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// 界面规格里若干只能靠真实平台宿主验证的字面细节（窗口能力、Tab 顺序、窗口激活时的刷新），
/// 测试进程不启动 Avalonia 平台，因此退回到源码级核对（功能规格 UI-11、UI-12、FR-5.6）。
/// </summary>
public sealed class UiSpecSourceTests
{
    // UI-11：设置窗口固定尺寸，不可最大化；只读配置片段不参与 Tab 顺序。
    [Fact]
    public void SettingsWindow_HasTheSpecifiedWindowCapabilitiesAndSnippetTabStop()
    {
        XDocument document = XDocument.Load(Repository.Resolve("src", "RandPlay.App", "Views", "SettingsWindow.axaml"));
        XElement root = document.Root ?? throw new InvalidOperationException("SettingsWindow.axaml has no root element.");
        Assert.Equal("Window", root.Name.LocalName);
        Assert.Equal("False", (string?)root.Attribute("CanMaximize"));

        XElement snippetBox = Assert.Single(
            root.Descendants(),
            element => element.Name.LocalName == "TextBox" && HasClass(element, "snippet"));
        Assert.Equal("False", (string?)snippetBox.Attribute("IsTabStop"));
    }

    // 代码搭建的对话框同样不可最大化（功能规格 §7.4、UI-11）。
    [Fact]
    public void DialogWindow_DisablesMaximize()
    {
        string source = File.ReadAllText(Repository.Resolve("src", "RandPlay.App", "Views", "DialogWindow.cs"));

        Assert.Matches(new Regex(@"\bCanMaximize\s*=\s*false\b"), source);
    }

    // FR-5.6：主窗口重新激活时走异步存在性刷新，不在界面线程直接探测磁盘。
    [Fact]
    public void MainWindow_OnWindowActivated_RefreshesRecentFilesAsynchronously()
    {
        string source = File.ReadAllText(Repository.Resolve("src", "RandPlay.App", "Views", "MainWindow.axaml.cs"));

        Assert.Matches(
            new Regex(@"private\s+void\s+OnWindowActivated\([^)]*\)\s*=>\s*ViewModel\.RefreshRecentFilesAsync\(\)"),
            source);
    }

    private static bool HasClass(XElement element, string className)
        => ((string?)element.Attribute("Classes"))?
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Contains(className, StringComparer.Ordinal) == true;
}
