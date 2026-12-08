using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Converters;

internal static class Palette
{
    public static readonly Brush Green = Freeze("#4ADE80");
    public static readonly Brush GreenSoft = Freeze("#183225");
    public static readonly Brush Blue = Freeze("#60A5FA");
    public static readonly Brush BlueSoft = Freeze("#17293A");
    public static readonly Brush Amber = Freeze("#F5B544");
    public static readonly Brush AmberSoft = Freeze("#3A2E16");
    public static readonly Brush Orange = Freeze("#FB923C");
    public static readonly Brush OrangeSoft = Freeze("#3A2716");
    public static readonly Brush Red = Freeze("#F87171");
    public static readonly Brush RedSoft = Freeze("#3A1D21");
    public static readonly Brush Violet = Freeze("#A78BFA");
    public static readonly Brush VioletSoft = Freeze("#2A2140");
    public static readonly Brush Muted = Freeze("#70757E");
    public static readonly Brush Text = Freeze("#F1F2F4");

    private static Brush Freeze(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}

public sealed class SeverityToSoftBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is EventSeverity severity
            ? severity switch
            {
                EventSeverity.Critical => Palette.RedSoft,
                EventSeverity.Suspicious => Palette.OrangeSoft,
                EventSeverity.Warning => Palette.AmberSoft,
                _ => Palette.VioletSoft
            }
            : Palette.VioletSoft;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class SecurityLevelToSoftBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is SecurityLevel level
            ? level switch
            {
                SecurityLevel.Clean => Palette.VioletSoft,
                SecurityLevel.Info => Palette.BlueSoft,
                SecurityLevel.Warning => Palette.AmberSoft,
                SecurityLevel.Suspicious => Palette.OrangeSoft,
                SecurityLevel.Detected => Palette.RedSoft,
                _ => Palette.VioletSoft
            }
            : Palette.VioletSoft;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class BoolToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var parts = (parameter as string ?? "Sí|No").Split('|');
        return value is true ? parts[0] : parts.Length > 1 ? parts[1] : parts[0];
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class BoolToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Palette.Green : Palette.Muted;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class SecurityLevelToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is SecurityLevel level
            ? level switch
            {
                SecurityLevel.Clean => Palette.Violet,
                SecurityLevel.Info => Palette.Blue,
                SecurityLevel.Warning => Palette.Amber,
                SecurityLevel.Suspicious => Palette.Orange,
                SecurityLevel.Detected => Palette.Red,
                _ => Palette.Muted
            }
            : Palette.Muted;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class SeverityToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is EventSeverity severity
            ? severity switch
            {
                EventSeverity.Critical => Palette.Red,
                EventSeverity.Suspicious => Palette.Orange,
                EventSeverity.Warning => Palette.Amber,
                _ => Palette.Violet
            }
            : Palette.Muted;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class BackendStateToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is BackendState state
            ? state switch
            {
                BackendState.Online => Palette.Violet,
                BackendState.Local => Palette.Violet,
                BackendState.Connecting => Palette.Amber,
                BackendState.Error => Palette.Red,
                _ => Palette.Muted
            }
            : Palette.Muted;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class InjectionStateToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is InjectionState state
            ? state switch
            {
                InjectionState.Injected => Palette.Violet,
                InjectionState.ExternalOnly => Palette.Violet,
                InjectionState.WaitingForGame => Palette.Amber,
                InjectionState.Failed => Palette.Red,
                _ => Palette.Muted
            }
            : Palette.Muted;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class MonitorStateToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is MonitorState state
            ? state switch
            {
                MonitorState.Running => Palette.Violet,
                MonitorState.Starting => Palette.Amber,
                MonitorState.Faulted => Palette.Red,
                MonitorState.Paused => Palette.Amber,
                _ => Palette.Muted
            }
            : Palette.Muted;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class GameFoundToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Palette.Violet : Palette.Muted;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is not true;
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class NonEmptyStringToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string text && !string.IsNullOrWhiteSpace(text) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class CountToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var count = 0;
        if (value is int intValue) count = intValue;
        else if (value is System.Collections.ICollection collection) count = collection.Count;
        return count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class ZeroCountToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var count = 0;
        if (value is int intValue) count = intValue;
        else if (value is System.Collections.ICollection collection) count = collection.Count;
        return count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class ScoreToWidthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var score = value is int intValue ? Math.Clamp(intValue, 0, 100) : 0;
        var max = 200.0;
        if (parameter is string text && double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            max = parsed;
        return score / 100.0 * max;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
