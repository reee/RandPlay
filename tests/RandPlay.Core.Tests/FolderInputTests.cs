using RandPlay.Core;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.Core.Tests;

public sealed class FolderInputTests : IDisposable
{
    private readonly TestDirectory _directory = TestDirectory.Create();

    public void Dispose() => _directory.Dispose();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_Blank_IsValidAndMeansNoFolder(string? text)
    {
        FolderInputResult result = FolderInputValidator.Validate(text);

        Assert.True(result.IsValid);
        Assert.Equal(string.Empty, result.Folder);
    }

    [Fact]
    public void Validate_ExistingFolder_IsValidAndTrimmed()
    {
        FolderInputResult result = FolderInputValidator.Validate($"  {_directory.Root}  ");

        Assert.True(result.IsValid);
        Assert.Equal(_directory.Root, result.Folder);
    }

    [Theory]
    [InlineData("videos")]
    [InlineData("C:videos")]
    public void Validate_RelativePath_IsNotAbsolute(string text)
    {
        FolderInputResult result = FolderInputValidator.Validate(text);

        Assert.Equal(FolderInputError.NotAbsolute, result.Error);
        Assert.Equal(text, result.Folder);
    }

    [Fact]
    public void Validate_MissingFolder_IsMissing()
    {
        string missing = Path.Combine(_directory.Root, "missing");

        FolderInputResult result = FolderInputValidator.Validate(missing);

        Assert.Equal(FolderInputError.Missing, result.Error);
    }

    [Fact]
    public void Validate_PathToAFile_IsMissing()
    {
        string file = _directory.File("file.txt");
        File.WriteAllText(file, string.Empty);

        FolderInputResult result = FolderInputValidator.Validate(file);

        Assert.Equal(FolderInputError.Missing, result.Error);
    }
}
