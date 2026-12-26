using System.Globalization;
using System.Windows.Data;

namespace Veylune.UI;

/// <summary>
/// Минимальная длина бегунка полосы прокрутки. Track в WPF игнорирует MinHeight бегунка, и в длинных списках
/// он становится крошечным. Конвертер увеличивает ViewportSize ровно настолько, чтобы бегунок был не короче MinPx.
/// Значения: ViewportSize, Maximum, Minimum, длина дорожки.
/// </summary>
public sealed class MinThumbConverter : IMultiValueConverter
{
    public double MinPx { get; set; } = 44;

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 4 || values[0] is not double vp || values[1] is not double max || values[2] is not double min || values[3] is not double len)
            return values.Length > 0 && values[0] is double v ? v : 0d;
        var range = max - min;
        if (range <= 0 || len <= MinPx * 1.5 || double.IsNaN(vp)) return vp;
        var need = MinPx * range / (len - MinPx);
        return Math.Max(vp, need);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
