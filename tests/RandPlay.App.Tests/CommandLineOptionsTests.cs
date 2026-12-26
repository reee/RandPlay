using RandPlay.App.Startup;
using Xunit;

namespace RandPlay.App.Tests;

public sealed class CommandLineOptionsTests
{
    [Fact]
    public void Parse_WithoutArguments_UsesDefaults()
    {
        CommandLineOptions options = CommandLineOptions.Parse([]);

        Assert.Null(options.Error);
        Assert.Null(options.DataDirectory);
        Assert.False(options.OpenRandom);
        Assert.False(options.ShowVersion);
        Assert.False(options.ShowHelp);
    }

    [Theory]
    [InlineData("--data-dir", "/tmp/data")]
    [InlineData("--data-dir=/tmp/data")]
    public void Parse_DataDirectory_AcceptsBothValueForms(params string[] args)
    {
        CommandLineOptions options = CommandLineOptions.Parse(args);

        Assert.Null(options.Error);
        Assert.Equal("/tmp/data", options.DataDirectory);
    }

    [Fact]
    public void Parse_ActionAndInformationFlags()
    {
        CommandLineOptions options = CommandLineOptions.Parse(["--open-random", "--version", "--help"]);

        Assert.Null(options.Error);
        Assert.True(options.OpenRandom);
        Assert.True(options.ShowVersion);
        Assert.True(options.ShowHelp);
    }

    // 第二项是空白：xUnit 会把参数两端的空白裁掉，裁成空串同样是"缺少值"。
    [Theory]
    [InlineData("--data-dir")]
    [InlineData("--data-dir", "   ")]
    [InlineData("--unknown")]
    public void Parse_InvalidArguments_ReportAnError(params string[] args)
    {
        CommandLineOptions options = CommandLineOptions.Parse(args);

        Assert.False(string.IsNullOrEmpty(options.Error));
    }

    // 开关类参数不接受值：内联写法一律报错（内联值可以为空串，照样是"带了值"）。
    [Theory]
    [InlineData("--open-random=x")]
    [InlineData("--open-random=")]
    [InlineData("--version=x")]
    [InlineData("--help=x")]
    public void Parse_FlagsWithInlineValues_ReportAnError(string argument)
    {
        CommandLineOptions options = CommandLineOptions.Parse([argument]);

        Assert.False(string.IsNullOrEmpty(options.Error));
    }

    // 下一个参数长得像选项（以 "-" 开头且不是单独的 "-"）时不算 --data-dir 的值，按缺少值报错。
    [Theory]
    [InlineData("--data-dir", "-h")]
    [InlineData("--data-dir", "--open-random")]
    public void Parse_DataDirectoryFollowedByAnOption_ReportsAnError(params string[] args)
    {
        CommandLineOptions options = CommandLineOptions.Parse(args);

        Assert.False(string.IsNullOrEmpty(options.Error));
        Assert.Null(options.DataDirectory);
    }

    // 单独的 "-" 是合法的值：以 "-" 开头但整项就是 "-"，不按选项处理。
    [Fact]
    public void Parse_DataDirectory_TakesASingleDashAsTheValue()
    {
        CommandLineOptions options = CommandLineOptions.Parse(["--data-dir", "-"]);

        Assert.Null(options.Error);
        Assert.Equal("-", options.DataDirectory);
    }
}
