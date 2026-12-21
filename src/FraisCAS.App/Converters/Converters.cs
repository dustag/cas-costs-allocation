using System.Globalization;

namespace FraisCAS.Converters;

/// <summary>Converts a boolean to its negation (anything other than true gives true).</summary>
public sealed class InvertedBoolConverter : IValueConverter
{
    /// <summary>Negates the value.</summary>
    /// <param name="value">The bound value.</param>
    /// <param name="targetType">The target type (unused).</param>
    /// <param name="parameter">The converter parameter (unused).</param>
    /// <param name="culture">The culture (unused).</param>
    /// <returns>false if <paramref name="value"/> is true; otherwise true.</returns>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    /// <summary>Negates the value back (the conversion is symmetric).</summary>
    /// <param name="value">The value from the target.</param>
    /// <param name="targetType">The source type (unused).</param>
    /// <param name="parameter">The converter parameter (unused).</param>
    /// <param name="culture">The culture (unused).</param>
    /// <returns>false if <paramref name="value"/> is true; otherwise true.</returns>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>Returns true when a value is "not empty": non-blank string, non-empty collection, positive integer or any other non-null object.</summary>
public sealed class IsNotEmptyConverter : IValueConverter
{
    /// <summary>Tests whether the value is not empty.</summary>
    /// <param name="value">The bound value.</param>
    /// <param name="targetType">The target type (unused).</param>
    /// <param name="parameter">The converter parameter (unused).</param>
    /// <param name="culture">The culture (unused).</param>
    /// <returns>true if the value is considered not empty; otherwise false.</returns>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        null => false,
        string s => !string.IsNullOrWhiteSpace(s),
        System.Collections.ICollection c => c.Count > 0,
        int i => i > 0,
        _ => true,
    };

    /// <summary>Not supported: this converter is one-way.</summary>
    /// <param name="value">The value from the target.</param>
    /// <param name="targetType">The source type.</param>
    /// <param name="parameter">The converter parameter.</param>
    /// <param name="culture">The culture.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Opposite of <see cref="IsNotEmptyConverter"/>: returns true when a value is empty.</summary>
public sealed class IsEmptyConverter : IValueConverter
{
    /// <summary>Shared instance of the converter that is negated.</summary>
    private static readonly IsNotEmptyConverter Inner = new();

    /// <summary>Tests whether the value is empty.</summary>
    /// <param name="value">The bound value.</param>
    /// <param name="targetType">The target type.</param>
    /// <param name="parameter">The converter parameter.</param>
    /// <param name="culture">The culture.</param>
    /// <returns>true if the value is considered empty; otherwise false.</returns>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Inner.Convert(value, targetType, parameter, culture) is not true;

    /// <summary>Not supported: this converter is one-way.</summary>
    /// <param name="value">The value from the target.</param>
    /// <param name="targetType">The source type.</param>
    /// <param name="parameter">The converter parameter.</param>
    /// <param name="culture">The culture.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
