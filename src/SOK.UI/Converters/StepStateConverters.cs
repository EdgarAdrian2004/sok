using System.Globalization;
using System.Windows.Data;

namespace SOK.UI.Converters;

/// <summary>
/// Convierte (orden del paso, índice actual) en un estado semántico del
/// stepper: <c>Completed</c>, <c>Current</c> o <c>Pending</c>. Los estilos del
/// tutorial usan ese estado en sus desencadenadores, de modo que los colores se
/// resuelven con los recursos del tema activo y se actualizan al cambiarlo.
/// </summary>
public sealed class StepStateConverter : IMultiValueConverter
{
    /// <summary>Valor que identifica un paso ya completado.</summary>
    public const string Completed = "Completed";

    /// <summary>Valor que identifica el paso que se está mostrando.</summary>
    public const string Current = "Current";

    /// <summary>Valor que identifica un paso todavía pendiente.</summary>
    public const string Pending = "Pending";

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not int order || values[1] is not int current)
        {
            return Pending;
        }

        var index = order - 1;

        if (index < current)
        {
            return Completed;
        }

        return index == current ? Current : Pending;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>
/// Convierte (orden del paso, índice actual) en el texto del indicador: marca
/// de verificación si el paso está completado y número de dos dígitos en caso
/// contrario.
/// </summary>
public sealed class StepStateToTextConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not int order || values[1] is not int current)
        {
            return string.Empty;
        }

        return order - 1 < current
            ? "\u2713"
            : order.ToString("00", culture);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
