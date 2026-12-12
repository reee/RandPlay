using CommunityToolkit.Mvvm.ComponentModel;
using RandPlay.App.Localization;
using RandPlay.Core.Settings;

namespace RandPlay.App.ViewModels;

/// <summary>
/// 下拉框里的一项：固定不变的值，加上随界面语言变化的显示名称（功能规格 FR-7.4）。
/// 用完要 <see cref="Dispose"/>，否则会一直挂在语言服务的通知上。
/// </summary>
public abstract class LocalizedOption : ObservableObject, IDisposable
{
    private readonly LocalizationService _localization;
    private readonly string _nameKey;
    private string _name;

    protected LocalizedOption(string nameKey, LocalizationService localization)
    {
        _localization = localization;
        _nameKey = nameKey;
        _name = localization[nameKey];

        _localization.LanguageChanged += OnLanguageChanged;
    }

    /// <summary>显示名称。</summary>
    public string Name
    {
        get => _name;
        private set => SetProperty(ref _name, value);
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
        => Name = _localization[_nameKey];

    public void Dispose()
        => _localization.LanguageChanged -= OnLanguageChanged;
}

/// <summary>文件类型选项（功能规格 FR-2.1）。</summary>
public sealed class FileTypeOption : LocalizedOption
{
    public FileTypeOption(FileTypeId id, string nameKey, LocalizationService localization)
        : base(nameKey, localization)
    {
        Id = id;
    }

    public FileTypeId Id { get; }
}

/// <summary>语言选项（功能规格 FR-7.2）。</summary>
public sealed class LanguageOption : LocalizedOption
{
    public LanguageOption(LanguageId value, string nameKey, LocalizationService localization)
        : base(nameKey, localization)
    {
        Value = value;
    }

    public LanguageId Value { get; }
}
