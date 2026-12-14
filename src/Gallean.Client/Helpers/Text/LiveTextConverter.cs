using System.Globalization;
using Avalonia.Data.Converters;

namespace Gallean.Client;

// Gallean Upgrade (live language refresh): passes the value through. Avalonia compiles a plain {Binding Property}
// into a typed binding that GameView can't re-read after a language switch; a binding with a converter stays a
// regular one, which it re-reads. Use it for Tr() texts computed by records (rows that can't raise PropertyChanged)
// on screens that stay open while the language is switched.
internal sealed class LiveTextConverter : IValueConverter
{
    public static LiveTextConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
