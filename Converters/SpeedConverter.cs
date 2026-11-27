using System.Globalization;
using System.Windows.Data;
using NetDuck.ViewModels;

namespace NetDuck.Converters;

public sealed class SpeedConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return MainViewModel.FormatSpeed(System.Convert.ToInt64(value));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
