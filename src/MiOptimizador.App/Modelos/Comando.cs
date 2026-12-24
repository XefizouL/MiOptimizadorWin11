using System.Windows.Input;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>Lo que hace un botón. WPF lo vuelve a mirar solo para saber si el botón se puede pulsar.</summary>
public sealed class Comando : ICommand
{
    private readonly Action _accion;
    private readonly Func<bool>? _puede;

    /// <param name="puede">Si se puede pulsar ahora. Sin él, siempre se puede.</param>
    public Comando(Action accion, Func<bool>? puede = null)
    {
        _accion = accion ?? throw new ArgumentNullException(nameof(accion));
        _puede = puede;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _puede?.Invoke() ?? true;

    public void Execute(object? parameter)
    {
        if (CanExecute(parameter)) _accion();
    }

    /// <summary>Hace que todos los botones vuelvan a mirar si se pueden pulsar (por ejemplo, al terminar un trabajo).</summary>
    public static void Revisar() => CommandManager.InvalidateRequerySuggested();
}

/// <summary>
/// Lo que hace un botón que tarda (lee o cambia cosas). Mientras trabaja, el botón no se puede volver a pulsar.
/// </summary>
public sealed class ComandoAsync : ICommand
{
    private readonly Func<Task> _accion;
    private readonly Func<bool>? _puede;

    /// <param name="puede">Si se puede pulsar ahora (además de no estar ya en marcha). Sin él, siempre se puede.</param>
    public ComandoAsync(Func<Task> accion, Func<bool>? puede = null)
    {
        _accion = accion ?? throw new ArgumentNullException(nameof(accion));
        _puede = puede;
    }

    /// <summary>true mientras el trabajo está en marcha.</summary>
    public bool EnMarcha { get; private set; }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => !EnMarcha && (_puede?.Invoke() ?? true);

    /// <summary>Lo llama WPF al pulsar el botón. Los errores que se escapen llegan al aviso de errores del programa.</summary>
    public async void Execute(object? parameter) => await EjecutarAsync();

    /// <summary>Hace el trabajo si se puede, y espera a que termine.</summary>
    public async Task EjecutarAsync()
    {
        if (!CanExecute(null)) return;
        EnMarcha = true;
        Comando.Revisar();
        try
        {
            await _accion();
        }
        finally
        {
            EnMarcha = false;
            Comando.Revisar();
        }
    }
}
