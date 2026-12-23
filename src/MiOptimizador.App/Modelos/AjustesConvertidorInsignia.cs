using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Convierte la clave de una insignia («InsigniaYaAplicado», «InsigniaPendiente»…) en su estilo de Recursos/Estilos.xaml.
/// Así cada tarjeta enseña el color de su estado sin copiar aquí los estilos.
/// </summary>
public sealed class AjustesConvertidorInsignia : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string clave && Application.Current?.TryFindResource(clave) is Style estilo
            ? estilo
            : DependencyProperty.UnsetValue;

    /// <summary>Solo va en un sentido: de la clave al estilo.</summary>
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;
}
