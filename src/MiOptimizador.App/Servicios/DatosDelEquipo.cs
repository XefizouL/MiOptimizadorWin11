using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Ventana.Servicios;

/// <summary>
/// Cómo es el equipo (Windows, disco, batería, aislamiento del núcleo…). Leerlo tarda unos segundos, así que se lee una
/// sola vez, por <see cref="MotorUi"/>, y todas las páginas comparten esa lectura.
/// </summary>
internal static class DatosDelEquipo
{
    private static readonly object Cerrojo = new();
    private static Task<Equipo>? _lectura;

    /// <summary>
    /// El equipo, leído la primera vez que alguien lo pide. Si aquella lectura falló, o con <paramref name="releer"/>,
    /// se vuelve a leer. El error de una lectura fallida llega al <c>await</c>.
    /// </summary>
    internal static Task<Equipo> ObtenerAsync(bool releer = false)
    {
        lock (Cerrojo)
        {
            if (releer || _lectura is null || _lectura.IsFaulted || _lectura.IsCanceled)
            {
                _lectura = MotorUi.EnColaAsync(Leer);
            }
            return _lectura;
        }
    }

    /// <summary>En el hilo del motor: lee el equipo y lo apunta en el registro de actividad, como hace la consola.</summary>
    private static Equipo Leer()
    {
        Equipo equipo = Equipo.Analizar();
        Modulo1Diagnostico.AnotarAnalisis(equipo);
        return equipo;
    }
}
