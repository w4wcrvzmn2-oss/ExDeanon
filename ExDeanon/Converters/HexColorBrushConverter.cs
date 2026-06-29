using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace ExDeanon.Converters;

public sealed class HexColorBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string? hex = value as string;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return Brushes.Transparent;
        }

        try
        {
            return new SolidColorBrush(Color.Parse(hex.Trim()));
        }
        catch (FormatException)
        {
            return Brushes.Transparent;
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return null;
    }
}
