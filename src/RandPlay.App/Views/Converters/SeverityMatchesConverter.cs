using System.Globalization;
using Avalonia.Data.Converters;
using RandPlay.App.ViewModels;

namespace RandPlay.App.Views.Converters;

/// <summary>
/// 判断提示级别是否与参数指定的级别相同（例如 <c>ConverterParameter=Warning</c>）。
/// 用来按级别给文本加上样式类，由样式决定颜色（功能规格 UI-1）。
/// </summary>
public sealed class SeverityMatchesConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is MessageSeverity severity
            && string.Equals(severity.ToString(), parameter as string, StringComparison.OrdinalIgnoreCase);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
