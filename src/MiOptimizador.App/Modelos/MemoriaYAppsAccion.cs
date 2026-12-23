using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Uno de los cuatro botones para vaciar a mano una lista de la memoria RAM. El título y la explicación son los del motor
/// (<see cref="LimpiadorMemoria"/>), los mismos en todas partes.
/// </summary>
public sealed class MemoriaYAppsAccion : Observable
{
    private bool _enMarcha;

    /// <param name="ejecutar">Lo que hace el modelo de la página al pulsar el botón (pregunta si hace falta y vacía).</param>
    /// <param name="puede">Si se puede pulsar ahora: mientras se vacía una lista, ninguno de los cuatro.</param>
    internal MemoriaYAppsAccion(OrdenMemoria orden, WpfUi.SymbolRegular icono, string textoBoton,
        Func<MemoriaYAppsAccion, Task> ejecutar, Func<bool> puede)
    {
        ArgumentNullException.ThrowIfNull(ejecutar);
        Orden = orden;
        Titulo = LimpiadorMemoria.Titulo(orden);
        Explicacion = LimpiadorMemoria.Explicacion(orden);
        PideConfirmacion = LimpiadorMemoria.PideConfirmacion(orden);
        Icono = icono;
        TextoBoton = textoBoton;
        Ejecutar = new ComandoAsync(() => ejecutar(this), puede);
    }

    /// <summary>Qué lista vacía este botón.</summary>
    internal OrdenMemoria Orden { get; }

    /// <summary>Lo que hace, en pocas palabras (del motor).</summary>
    public string Titulo { get; }

    /// <summary>Qué hace y qué se pierde (del motor).</summary>
    public string Explicacion { get; }

    /// <summary>true si se pregunta antes de hacerlo, porque puede dar tirones.</summary>
    public bool PideConfirmacion { get; }

    public WpfUi.SymbolRegular Icono { get; }

    /// <summary>El texto corto del botón: «Vaciar», «Guardar»…</summary>
    public string TextoBoton { get; }

    /// <summary>Lo que pasa al pulsar el botón.</summary>
    public ComandoAsync Ejecutar { get; }

    /// <summary>true mientras este botón está trabajando: se ve un círculo girando a su lado.</summary>
    public bool EnMarcha { get => _enMarcha; internal set => Poner(ref _enMarcha, value); }
}
