using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace RandPlay.App.Services;

/// <summary>系统级的文件夹选择。界面层用它，ViewModel 不直接接触界面框架。</summary>
public interface IFilePickers
{
    /// <param name="startDirectory">选择器的起始文件夹；为空或不存在时由系统决定。</param>
    /// <param name="title">选择器的标题。</param>
    /// <returns>所选文件夹的本地路径；用户取消时为 <c>null</c>。</returns>
    Task<string?> PickFolderAsync(string? startDirectory, string title);
}

/// <summary>基于界面框架 StorageProvider 的实现：Windows 为系统对话框，Linux 走桌面门户并回退内置选择器。</summary>
public sealed class StorageProviderPickers(TopLevel owner) : IFilePickers
{
    public async Task<string?> PickFolderAsync(string? startDirectory, string title)
    {
        IStorageFolder? startLocation = await FindFolderAsync(startDirectory);
        IReadOnlyList<IStorageFolder> folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = startLocation,
        });

        return folders.Count == 1 ? folders[0].TryGetLocalPath() : null;
    }

    private async Task<IStorageFolder?> FindFolderAsync(string? directory)
        => string.IsNullOrEmpty(directory) || !Directory.Exists(directory)
            ? null
            : await owner.StorageProvider.TryGetFolderFromPathAsync(directory);
}
