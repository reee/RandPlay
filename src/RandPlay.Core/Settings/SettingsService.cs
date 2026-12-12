using System.Text.Json;
using RandPlay.Core.IO;

namespace RandPlay.Core.Settings;

/// <summary>一次设置加载的结果。</summary>
public enum SettingsLoadOutcome
{
    /// <summary>文件不存在或无法读取，使用了默认值。</summary>
    Defaults,

    /// <summary>文件不是合法的 JSON，已改名为 <c>.bad</c> 并使用了默认值。</summary>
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
            json = File.ReadAllText(_filePath);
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
        catch (JsonException)
        {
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
        lock (_gate)
        {
            _current = mutate(_current);
            saveError = TrySave(_current);
        }

        Changed?.Invoke(this, Current);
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
