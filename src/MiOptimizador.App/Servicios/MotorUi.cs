using System.Windows;
using System.Windows.Threading;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Ventana.Servicios;

/// <summary>
/// La única puerta de la ventana al motor. El motor lee Windows (Registro, PowerShell…) y puede tardar, así que cada
/// trabajo va en su propio hilo de fondo (un camino de trabajo aparte) y la ventana nunca se queda congelada. Los trabajos
/// van por turnos, de uno en uno, como en la consola.
/// </summary>
public static class MotorUi
{
    private static readonly SemaphoreSlim Turno = new(1, 1);
    private static int _pendientes;

    /// <summary>true mientras hay un trabajo del motor en marcha o esperando su turno.</summary>
    public static bool Ocupado => Volatile.Read(ref _pendientes) > 0;

    /// <summary>Avisa cuando <see cref="Ocupado"/> cambia. Siempre llega en el hilo de la ventana.</summary>
    public static event EventHandler? OcupadoCambiado;

    /// <summary>
    /// Hace un trabajo del motor en un hilo de fondo, cuando le toque. Lo que el motor escriba no se enseña (va a una
    /// pantalla silenciosa) y a sus preguntas se contesta que no. Si el trabajo falla, el error llega al <c>await</c>.
    /// </summary>
    public static Task<T> EnColaAsync<T>(Func<T> trabajo) => EnColaAsync(trabajo, null);

    /// <summary>Igual, pero lo que el motor escribe y pregunta va a esa pantalla (por ejemplo, la ventana de operación).</summary>
    internal static async Task<T> EnColaAsync<T>(Func<T> trabajo, IPantalla? pantalla)
    {
        ArgumentNullException.ThrowIfNull(trabajo);
        if (Interlocked.Increment(ref _pendientes) == 1) AvisarCambio();
        try
        {
            await Turno.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Factory.StartNew(
                    () =>
                    {
                        // La pantalla solo vale para este trabajo: otro trabajo nunca escribe en ella.
                        using (Consola.Usar(pantalla ?? new PantallaSilenciosa()))
                        {
                            return trabajo();
                        }
                    },
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default).ConfigureAwait(false);
            }
            finally
            {
                Turno.Release();
            }
        }
        finally
        {
            if (Interlocked.Decrement(ref _pendientes) == 0) AvisarCambio();
        }
    }

    private static void AvisarCambio()
    {
        Dispatcher? ui = Application.Current?.Dispatcher;
        if (ui is null) return;
        if (ui.CheckAccess()) OcupadoCambiado?.Invoke(null, EventArgs.Empty);
        else ui.InvokeAsync(() => OcupadoCambiado?.Invoke(null, EventArgs.Empty));
    }
}
