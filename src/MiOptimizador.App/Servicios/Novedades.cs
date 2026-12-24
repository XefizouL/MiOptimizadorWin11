using System.Windows;

namespace MiOptimizadorWin11.Ventana.Servicios;

/// <summary>
/// Avisos entre páginas. Cuando una ventana de operación ha llegado a trabajar, el equipo puede haber cambiado: las
/// páginas que enseñan su estado (ajustes, respaldo, apps de inicio…) vuelven a leerlo.
/// </summary>
internal static class Novedades
{
    /// <summary>Llega siempre en el hilo de la ventana, después de cerrarse una ventana de operación que ha trabajado.</summary>
    internal static event EventHandler? EquipoCambiado;

    /// <summary>Lo llama la ventana de operación al cerrarse. Se puede llamar desde cualquier hilo.</summary>
    internal static void AvisarEquipoCambiado()
    {
        var ui = Application.Current?.Dispatcher;
        if (ui is null) return;
        if (ui.CheckAccess()) EquipoCambiado?.Invoke(null, EventArgs.Empty);
        else ui.InvokeAsync(() => EquipoCambiado?.Invoke(null, EventArgs.Empty));
    }
}
