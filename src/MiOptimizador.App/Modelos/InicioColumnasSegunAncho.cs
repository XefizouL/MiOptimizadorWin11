using System.Globalization;
using System.Windows.Data;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Cuántas columnas de tarjetas caben en un ancho. Así las tarjetas se reparten solas: una columna en una ventana
/// estrecha y varias en una ancha. Se usa con el ancho del propio panel:
/// <c>Columns="{Binding ActualWidth, RelativeSource={RelativeSource Self}, Converter=...}"</c>.
/// </summary>
public sealed class InicioColumnasSegunAncho : IValueConverter
{
    /// <summary>Lo mínimo que necesita cada tarjeta para leerse bien, en píxeles.</summary>
    public double AnchoMinimo { get; set; } = 280;

    /// <summary>Nunca más columnas que estas, aunque la ventana sea muy ancha.</summary>
    public int MaximoDeColumnas { get; set; } = 3;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        int maximo = Math.Max(1, MaximoDeColumnas);
        // Antes de dibujarse el ancho es 0: entonces se empieza con todas las columnas.
        if (value is not double ancho || double.IsNaN(ancho) || double.IsInfinity(ancho) || ancho <= 0) return maximo;
        int columnas = (int)Math.Floor(ancho / Math.Max(1, AnchoMinimo));
        return Math.Clamp(columnas, 1, maximo);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
