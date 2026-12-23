using System.Globalization;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Una de las tres soluciones de parpadeos (MPO) de la página Extras, con lo que se gana y lo que se pierde. Su botón
/// abre la vista previa en la ventana de operación: nada cambia sin que la persona lo confirme.
/// </summary>
public sealed class ExtrasOpcionMpo : Observable
{
    private bool _esLaPuesta;

    /// <param name="indice">0, 1 o 2: su posición en la lista del motor (en el submenú P de la consola son 1, 2 y 3).</param>
    /// <param name="aplicar">Abre la vista previa de esta opción.</param>
    /// <param name="puede">Si ahora se puede pulsar (hay datos del equipo y el motor no está ocupado).</param>
    internal ExtrasOpcionMpo(int indice, string titulo, string ganas, string pierdes, bool pideReinicio,
        Func<int, Task> aplicar, Func<bool> puede)
    {
        ArgumentNullException.ThrowIfNull(aplicar);
        Indice = indice;
        Titulo = titulo;
        Ganas = ganas;
        Pierdes = pierdes;
        PideReinicio = pideReinicio;
        Aplicar = new ComandoAsync(() => aplicar(indice), puede);
    }

    /// <summary>0, 1 o 2: su posición en la lista del motor.</summary>
    public int Indice { get; }

    /// <summary>El número que tiene en el submenú P de la consola: 1, 2 o 3.</summary>
    public string Numero => (Indice + 1).ToString(CultureInfo.InvariantCulture);

    public string Titulo { get; }

    public string Ganas { get; }

    public string Pierdes { get; }

    /// <summary>Hace falta reiniciar para que se note.</summary>
    public bool PideReinicio { get; }

    /// <summary>true si es la que está puesta ahora en el equipo.</summary>
    public bool EsLaPuesta { get => _esLaPuesta; internal set => Poner(ref _esLaPuesta, value); }

    /// <summary>Abre la vista previa de esta opción en la ventana de operación.</summary>
    public ComandoAsync Aplicar { get; }
}
