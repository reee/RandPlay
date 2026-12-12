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
}
