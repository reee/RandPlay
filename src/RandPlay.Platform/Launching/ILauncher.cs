namespace RandPlay.Platform.Launching;

/// <summary>用系统的默认程序打开文件（功能规格 FR-4.5）。</summary>
public interface ILauncher
{
    LaunchResult OpenFile(string path);
}
