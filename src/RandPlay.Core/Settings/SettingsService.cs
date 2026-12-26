using System.Text.Json;
using RandPlay.Core.IO;

namespace RandPlay.Core.Settings;

/// <summary>一次设置加载的结果。</summary>
public enum SettingsLoadOutcome
{
    /// <summary>文件不存在或无法读取，使用了默认值。</summary>
    Defaults,

    /// <summary>文件无法解析（不是合法的 JSON，或超过大小上限），已改名为 <c>.bad</c> 并使用了默认值。</summary>
    CorruptFileQuarantined,

    /// <summary>文件已读取（个别非法字段可能已回退默认值）。</summary>
    Loaded,
}

/// <summary>
/// 设置的加载、修改与保存。所有修改立即落盘（功能规格 DR-4）。
/// 当前值以不可变对象对外提供，可以安全地交给后台线程使用。
/// </summary>
public sealed class SettingsService
{
    private const string QuarantineSuffix = ".bad";

    // 与 index.json 的 DR-6 对齐：超过这个大小的 settings.json 视为"无法解析"，防止畸形超大文件拖慢冷启动（NFR-1）。
    private const long MaximumFileSize = 1024 * 1024;

    private readonly object _gate = new();
    private readonly string _filePath;
    private AppSettings _current = AppSettings.CreateDefault();

    public SettingsService(string filePath)
    {
        _filePath = filePath;
    }

    public string FilePath => _filePath;

    public AppSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>设置在内存中发生变化后触发（无论写盘是否成功）。参数为新的当前值。</summary>
    public event EventHandler<AppSettings>? Changed;

    public SettingsLoadOutcome Load()
    {
        string json;
        try
        {
            // 与 index 的 DR-6 对齐：超过大小上限的文件按"无法解析"处理（隔离为 .bad 并用默认值），
            // 不读内容，避免畸形超大文件阻塞启动。
            if (new FileInfo(_filePath).Length > MaximumFileSize)
            {
                Quarantine();
                return SetCurrent(AppSettings.CreateDefault(), SettingsLoadOutcome.CorruptFileQuarantined);
            }

            // SharedRead：读句柄允许 delete-sharing，不阻塞并发的原子替换（Windows）。
            json = SharedRead.ReadAllText(_filePath);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return SetCurrent(AppSettings.CreateDefault(), SettingsLoadOutcome.Defaults);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 无法读取（权限等）：按默认值继续，不改名。
            return SetCurrent(AppSettings.CreateDefault(), SettingsLoadOutcome.Defaults);
        }

        AppSettings settings;
        try
        {
            settings = SettingsCodec.Deserialize(json);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // InvalidOperationException：字符串字段里的非法 UTF-16 转义（孤立代理项，§6.1 DR-2）
            // 在 JsonElement.GetString() 处抛出，与解析失败同等对待：隔离并回退默认值。
            Quarantine();
            return SetCurrent(AppSettings.CreateDefault(), SettingsLoadOutcome.CorruptFileQuarantined);
        }

        return SetCurrent(settings, SettingsLoadOutcome.Loaded);
    }

    /// <summary>
    /// 修改并保存设置。写盘失败时不抛出：返回异常供调用方提示，内存中仍采用新值（DR-4）。
    /// </summary>
    /// <returns>写盘失败时的异常；成功时为 <c>null</c>。</returns>
    public Exception? Update(Func<AppSettings, AppSettings> mutate)
    {
        Exception? saveError;
        AppSettings updated;
        lock (_gate)
        {
            _current = updated = mutate(_current);
            saveError = TrySave(_current);
        }

        // 事件参数用锁内取下的快照：并发 Update 时不能取到别次修改的结果。
        Changed?.Invoke(this, updated);
        return saveError;
    }

    private Exception? TrySave(AppSettings settings)
    {
        try
        {
            AtomicFile.WriteAllText(_filePath, SettingsCodec.Serialize(settings));
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception;
        }
    }

    private SettingsLoadOutcome SetCurrent(AppSettings settings, SettingsLoadOutcome outcome)
    {
        lock (_gate)
        {
            _current = settings;
        }

        return outcome;
    }

    private void Quarantine()
    {
        try
        {
            File.Move(_filePath, _filePath + QuarantineSuffix, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 无法改名时保持原样，下次启动仍会走默认值。
        }
    }
}
