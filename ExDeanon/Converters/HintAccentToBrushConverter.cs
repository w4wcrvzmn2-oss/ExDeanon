using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using ExDeanon.Models;

namespace ExDeanon.Converters;

public sealed class HintAccentToBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not HintAccent accent)
        {
            return Brushes.Gray;
        }

        // Светлая тема: используется как Foreground текста статусов (читаемый контраст).
        Color c = accent switch
        {
            HintAccent.Error => Color.Parse("#B71C1C"),
            HintAccent.Warning => Color.Parse("#E65100"),
            HintAccent.Ok => Color.Parse("#1B5E20"),
            _ => Color.Parse("#616161"),
        };

        return new SolidColorBrush(c);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
