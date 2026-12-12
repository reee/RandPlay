namespace RandPlay.Platform.Launching;

/// <summary>把文件或文件夹交给系统处理（功能规格 FR-4.5、§5.10）。</summary>
public interface ILauncher
{
    /// <summary>用默认程序打开文件。</summary>
    LaunchResult OpenFile(string path);

    /// <summary>在文件管理器中显示文件（尽量选中它）；文件管理器不可用时退回到打开所在文件夹。</summary>
    LaunchResult OpenContainingFolder(string path);
}
