using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Los colores del semáforo de la página Seguridad. Lo informativo y lo que no se ha podido comprobar van en gris: no
/// cuentan en la puntuación.
/// </summary>
public enum SeguridadColor
{
    /// <summary>Información o sin datos.</summary>
    Gris,

    /// <summary>Bien: no hace falta hacer nada.</summary>
    Verde,

    /// <summary>Conviene mirarlo, pero no es un peligro inmediato.</summary>
    Amarillo,

    /// <summary>Riesgo: conviene arreglarlo.</summary>
    Rojo,
}

/// <summary>
/// Da el pincel del semáforo (Recursos/Estilos.xaml) para un <see cref="SeguridadColor"/>. Con el parámetro «Fondo» da
/// el mismo color muy suave, para el fondo de las insignias.
/// </summary>
public sealed class SeguridadPincel : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string clave = (value is SeguridadColor color ? color : SeguridadColor.Gris) switch
        {
            SeguridadColor.Verde => "PincelSemaforoVerde",
            SeguridadColor.Amarillo => "PincelSemaforoAmarillo",
            SeguridadColor.Rojo => "PincelSemaforoRojo",
            _ => "PincelSemaforoSinDatos",
        };
        if (string.Equals(parameter as string, "Fondo", StringComparison.Ordinal)) clave += "Fondo";
        return Application.Current?.TryFindResource(clave) ?? DependencyProperty.UnsetValue;
    }

    /// <summary>Solo va del dato a la pantalla.</summary>
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
