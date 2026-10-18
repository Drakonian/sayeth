using System.Globalization;
using System.Windows.Data;

namespace HearMe.App.Converters;

/// <summary>
/// True when both bound values are equal. Lets one shared style compare a
/// view-model value against each element's own Tag, which a plain DataTrigger
/// cannot do because its Value is not bindable.
/// </summary>
public class EqualityConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        => values.Length == 2 && Equals(values[0], values[1]);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
