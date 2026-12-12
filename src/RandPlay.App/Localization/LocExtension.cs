using Avalonia;

namespace RandPlay.App.Localization;

/// <summary>
/// XAML 中的文案标记扩展，例如 <c>{loc:LocExtension Key=Main.Folder}</c>。
/// 返回一个绑定，界面语言切换时目标属性自动更新（功能规格 FR-7.4）。
/// </summary>
public sealed class LocExtension
{
    public string Key { get; set; } = "";

    /// <summary>在 XAML 加载时被调用。返回 <see cref="Avalonia.Data.BindingBase"/> 以支持动态更新。</summary>
    public object ProvideValue(IServiceProvider serviceProvider)
        => LocalizationService.Instance.Observe(Key).ToBinding();
}
