using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using PakistanRouteOptimization.UI.Models;

namespace PakistanRouteOptimization.UI.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        if (parameter is string s && s.Equals("Invert", StringComparison.OrdinalIgnoreCase))
            flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Visibility.Visible;
}

public sealed class NullOrEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool isEmpty = value is null || (value is string s && string.IsNullOrWhiteSpace(s));
        bool invert = parameter is string p && p.Equals("Invert", StringComparison.OrdinalIgnoreCase);
        bool visible = invert ? isEmpty : !isEmpty;
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class IntZeroToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        int count = value is int i ? i : 0;
        bool showWhenZero = parameter is string p && p.Equals("Zero", StringComparison.OrdinalIgnoreCase);
        bool visible = showWhenZero ? count == 0 : count > 0;
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class CurrencyPkrConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            decimal d => $"PKR {d:N0}",
            double dbl => $"PKR {dbl:N0}",
            int i => $"PKR {i:N0}",
            _ => "PKR 0"
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class EnumEqualsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is null || parameter is null) return false;
        return value.ToString()?.Equals(parameter.ToString(), StringComparison.OrdinalIgnoreCase) ?? false;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b && b && parameter is not null && targetType.IsEnum)
            return Enum.Parse(targetType, parameter.ToString()!);
        return Binding.DoNothing;
    }
}

public sealed class StatusToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush SuccessFg = new((Color)ColorConverter.ConvertFromString("#047857"));
    private static readonly SolidColorBrush SuccessBg = new((Color)ColorConverter.ConvertFromString("#D1FAE5"));
    private static readonly SolidColorBrush WarningFg = new((Color)ColorConverter.ConvertFromString("#B45309"));
    private static readonly SolidColorBrush WarningBg = new((Color)ColorConverter.ConvertFromString("#FEF3C7"));
    private static readonly SolidColorBrush DangerFg = new((Color)ColorConverter.ConvertFromString("#B91C1C"));
    private static readonly SolidColorBrush DangerBg = new((Color)ColorConverter.ConvertFromString("#FEE2E2"));
    private static readonly SolidColorBrush InfoFg = new((Color)ColorConverter.ConvertFromString("#1D4ED8"));
    private static readonly SolidColorBrush InfoBg = new((Color)ColorConverter.ConvertFromString("#DBEAFE"));
    private static readonly SolidColorBrush NeutralFg = new((Color)ColorConverter.ConvertFromString("#475569"));
    private static readonly SolidColorBrush NeutralBg = new((Color)ColorConverter.ConvertFromString("#F1F5F9"));

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool isBackground = parameter is string p && p.Equals("Bg", StringComparison.OrdinalIgnoreCase);
        var text = value?.ToString()?.ToLowerInvariant() ?? string.Empty;

        return text switch
        {
            "active" or "available" or "delivered" or "completed" or "recommended" or "valid" or "ready" or "eligible" or "success" or "validated (demo)"
                => isBackground ? SuccessBg : SuccessFg,
            "pending" or "planned" or "high" or "urgent" or "saved" or "warning" or "awaiting import (mockup)" or "cross-partition"
                => isBackground ? WarningBg : WarningFg,
            "inactive" or "unavailable" or "deactivated" or "cancelled" or "ineligible" or "error"
                => isBackground ? DangerBg : DangerFg,
            "intransit" or "in transit" or "demo draft" or "info" or "branch" or "h.o." or "original" or "master dataset" or "diagonal block"
                => isBackground ? InfoBg : InfoFg,
            "synthetic" or "distance matrix" or "mock preview ready"
                => isBackground ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EDE9FE"))
                                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6D28D9")),
            _ => isBackground ? NeutralBg : NeutralFg
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class PercentageWidthConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length >= 2 &&
            values[0] is double pct &&
            values[1] is double containerWidth &&
            containerWidth > 0)
        {
            var clamped = Math.Clamp(pct, 0.0, 100.0);
            return containerWidth * (clamped / 100.0);
        }
        return 0.0;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
