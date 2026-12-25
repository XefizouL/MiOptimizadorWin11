using System.Windows;
using MiOptimizadorWin11.Modulos;

namespace MiOptimizadorWin11.Ventana.Servicios;

/// <summary>
/// La auditoría de seguridad, que solo lee y tarda unos segundos. Inicio enseña su puntuación y la página Seguridad
/// el informe entero: las dos usan la misma revisión.
/// </summary>
internal static class UltimaAuditoria
{
    private static readonly object Cerrojo = new();
    private static Task<InformeSeguridad>? _revision;

    /// <summary>Llega en el hilo de la ventana cada vez que termina una revisión nueva.</summary>
    internal static event EventHandler? Actualizada;

    /// <summary>
    /// Las tres respuestas que acaba de dar la persona en esta sesión. Se usan aunque no se hayan podido guardar en
    /// preferencias.json; null hasta que conteste (entonces vale lo guardado o lo propuesto).
    /// </summary>
    internal static PerfilEquipo? PerfilElegido { get; set; }

    /// <summary>
    /// La última revisión, o una nueva si no hay ninguna o con <paramref name="repetir"/>. Va en segundo plano y no
    /// pasa por <see cref="MotorUi"/>: no cambia nada y no tiene que esperar a los trabajos del motor.
    /// </summary>
    internal static Task<InformeSeguridad> ObtenerAsync(bool repetir = false)
    {
        lock (Cerrojo)
        {
            if (repetir || _revision is null || _revision.IsFaulted || _revision.IsCanceled)
            {
                PerfilEquipo? elegido = PerfilElegido;
                Task<InformeSeguridad> revision = Task.Run(() => elegido is null ? Auditoria.Revisar() : Auditoria.Revisar(elegido));
                _revision = revision;
                revision.ContinueWith(
                    tarea => AvisarActualizada(),
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnRanToCompletion,
                    TaskScheduler.Default);
            }
            return _revision;
        }
    }

    private static void AvisarActualizada()
    {
        var ui = Application.Current?.Dispatcher;
        if (ui is null) return;
        ui.InvokeAsync(() => Actualizada?.Invoke(null, EventArgs.Empty));
    }
}
