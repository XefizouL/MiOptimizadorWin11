using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;

namespace MiOptimizadorWin11.Ventana;

/// <summary>
/// El programa con ventana. Al abrirse comprueba que no haya otro abierto, prepara la carpeta de datos y enseña la ventana
/// principal. Con «--autoprueba carpeta» recorre él solo todas las páginas, guarda una captura de cada una y se cierra: es
/// para las pruebas automáticas, y entonces nunca enseña avisos ni aplica nada.
/// </summary>
public partial class App : Application
{
    /// <summary>El mismo que usa la consola: así nunca hay dos copias del programa cambiando cosas a la vez.</summary>
    private const string NombreDelCandado = @"Global\MiOptimizadorWin11";

    /// <summary>Se guarda mientras el programa está abierto. Si se soltara antes, podría abrirse otra copia.</summary>
    private static Mutex? _candado;

    private static bool _ventanaAbierta;
    private int _erroresDeVentana;

    /// <summary>true con «--autoprueba»: no se enseña ningún aviso y nunca se aplica nada.</summary>
    public static bool EnAutoprueba { get; private set; }

    /// <summary>Dónde deja la autoprueba las capturas y el informe.</summary>
    internal static string? CarpetaAutoprueba { get; private set; }

    /// <summary>Por qué no se puede usar la carpeta de datos (sin ella no hay respaldo ni cambios), o null si está bien.</summary>
    public static string? ProblemaCarpeta { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Los textos del motor que hablan de teclas de la consola dicen qué hacer en la ventana.
        Consola.EnVentana = true;

        if (!LeerArgumentos(e.Args) || !CogerElCandado()) return;

        // Antes de escribir nada en la carpeta de datos se comprueba que es de fiar: que la ha creado un administrador y
        // que no es un enlace a otro sitio. Hasta entonces, nada escribe en el registro de actividad.
        CarpetaDatos.Preparar();
        Bitacora.Escribir("===== Ventana abierta =====");
        _ventanaAbierta = true;

        DispatcherUnhandledException += AlFallarLaVentana;
        AppDomain.CurrentDomain.UnhandledException += AlFallarElPrograma;
        TaskScheduler.UnobservedTaskException += AlPerderseUnError;

        if (EnAutoprueba && !PrepararAutoprueba()) return;
        Bitacora.Escribir("Versión " + VentanaPrincipalModelo.VersionDelPrograma + (EnAutoprueba ? " (autoprueba)" : ""));
        ProblemaCarpeta = CarpetaDatos.Problema;

        try
        {
            // El tema va antes que la ventana, para que se abra ya con sus colores: el que eligió la persona la última vez.
            // La autoprueba usa siempre el oscuro y no lee ni guarda preferencias.
            Tema.Aplicar(EnAutoprueba ? ModoTema.Oscuro : Tema.Guardado());
            var principal = new VentanaPrincipal();
            if (EnAutoprueba)
            {
                principal.WindowStartupLocation = WindowStartupLocation.Manual;
                principal.Left = 0;
                principal.Top = 0;
                principal.Width = 1280;
                principal.Height = 860;
            }
            MainWindow = principal;
            principal.Show();
            if (EnAutoprueba) Autoprueba.Iniciar(principal, CarpetaAutoprueba!);
        }
        catch (Exception error)
        {
            // Sin ventana no hay programa: se explica (o se apunta en el informe) y se cierra.
            Bitacora.Escribir("ERROR INESPERADO al abrir la ventana: " + error);
            if (EnAutoprueba) Autoprueba.FalloGrave(error);
            else Mensaje(TextoDeError(error), System.Windows.MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // En la autoprueba, un error que llega cuando el programa ya se estaba cerrando con 0 también cuenta: WPF no deja
        // cambiar el código con un segundo Shutdown, así que se corrige aquí, para que el código diga lo mismo que el informe.
        if (EnAutoprueba && e.ApplicationExitCode == 0 && Autoprueba.HayErrores) e.ApplicationExitCode = 1;
        if (_ventanaAbierta) Bitacora.Escribir("Ventana cerrada.");
        if (_candado is not null)
        {
            try
            {
                _candado.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // No lo tenía este hilo: no hay nada que soltar.
            }
            _candado.Dispose();
            _candado = null;
        }
        base.OnExit(e);
        // El Main que genera WPF no devuelve nada: el código con el que termina el programa es este.
        Environment.ExitCode = e.ApplicationExitCode;
    }

    /// <summary>La ventana solo entiende «--autoprueba carpeta». Las demás órdenes son de la consola.</summary>
    /// <returns>false si el programa se tiene que cerrar.</returns>
    private bool LeerArgumentos(string[] argumentos)
    {
        if (argumentos.Length == 0) return true;

        if (string.Equals(argumentos[0], "--autoprueba", StringComparison.OrdinalIgnoreCase))
        {
            if (argumentos.Length != 2 || string.IsNullOrWhiteSpace(argumentos[1]))
            {
                Shutdown(2); // Sin aviso: la autoprueba la lanza un guion, no una persona.
                return false;
            }
            EnAutoprueba = true;
            CarpetaAutoprueba = argumentos[1];
            return true;
        }

        if (argumentos.Any(argumento => argumento.StartsWith('-') || argumento.StartsWith('/')))
        {
            Mensaje("Las órdenes de consola están en MiOptimizadorWin11-CLI.exe", System.Windows.MessageBoxImage.Information);
            Shutdown(2);
            return false;
        }
        return true;
    }

    /// <returns>false si ya hay otra copia del programa abierta, en esta cuenta o en otra.</returns>
    private bool CogerElCandado()
    {
        bool esElPrimero;
        try
        {
            _candado = new Mutex(true, NombreDelCandado, out esElPrimero);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            // Lo tiene otra cuenta y Windows no deja ni mirarlo: también cuenta como abierto.
            esElPrimero = false;
        }
        if (esElPrimero) return true;

        _candado?.Dispose();
        _candado = null;
        if (!EnAutoprueba)
        {
            Mensaje("El programa ya está abierto en otra ventana o en otra cuenta de este equipo.",
                System.Windows.MessageBoxImage.Information);
        }
        Shutdown(1);
        return false;
    }

    /// <returns>false si no se puede usar la carpeta de las capturas.</returns>
    private bool PrepararAutoprueba()
    {
        try
        {
            CarpetaAutoprueba = Path.GetFullPath(CarpetaAutoprueba!);
            Directory.CreateDirectory(CarpetaAutoprueba);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Bitacora.Escribir("Autoprueba: no se puede usar la carpeta de las capturas: " + error.Message);
            Shutdown(1);
            return false;
        }
        // Las máquinas de pruebas no tienen tarjeta gráfica de verdad, y el fondo Mica no sale en las capturas.
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        Tema.UsarFondoSolido();
        return true;
    }

    /// <summary>Un error de la ventana que nadie ha recogido: se apunta, se explica y, si se repite, se cierra.</summary>
    private void AlFallarLaVentana(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        Bitacora.Escribir("ERROR INESPERADO: " + e.Exception);
        if (EnAutoprueba)
        {
            Autoprueba.FalloGrave(e.Exception);
            Shutdown(1);
            return;
        }
        _erroresDeVentana++;
        Mensaje(TextoDeError(e.Exception), System.Windows.MessageBoxImage.Error);
        if (_erroresDeVentana >= 3 || MainWindow is not { IsVisible: true }) Shutdown(1);
    }

    /// <summary>Un error que cierra el programa sí o sí: al menos queda apuntado y explicado.</summary>
    private static void AlFallarElPrograma(object sender, UnhandledExceptionEventArgs e)
    {
        var error = e.ExceptionObject as Exception;
        Bitacora.Escribir("ERROR INESPERADO (el programa se cierra): " + (error?.ToString() ?? e.ExceptionObject?.ToString()));
        if (EnAutoprueba)
        {
            Autoprueba.FalloGrave(error);
            Environment.Exit(1);
            return;
        }
        try
        {
            Mensaje(TextoDeError(error), System.Windows.MessageBoxImage.Error);
        }
        catch (Exception)
        {
            // El programa ya se está cerrando: no se puede enseñar nada más.
        }
    }

    /// <summary>Un error en segundo plano que nadie ha mirado. No cierra el programa, pero se apunta y se avisa.</summary>
    private void AlPerderseUnError(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        Bitacora.Escribir("ERROR INESPERADO en segundo plano: " + e.Exception);
        if (EnAutoprueba)
        {
            Autoprueba.FalloGrave(e.Exception);
            Dispatcher.InvokeAsync(() => Shutdown(1));
            return;
        }
        Dispatcher.InvokeAsync(() => Mensaje(TextoDeError(e.Exception), System.Windows.MessageBoxImage.Warning));
    }

    /// <summary>Lo que se le cuenta a la persona cuando algo falla sin que el programa lo esperara.</summary>
    private static string TextoDeError(Exception? error)
    {
        Exception? real = (error is AggregateException { InnerException: { } interna }) ? interna : error;
        string parrafo = Environment.NewLine + Environment.NewLine;
        string texto = "Ha ocurrido un error que no esperaba: " + (real?.Message ?? "no se sabe cuál.");
        if (CarpetaDatos.Problema is null) texto += parrafo + $"Los detalles están en {Rutas.ArchivoBitacora}.";
        return texto + parrafo + "Si ya se había aplicado algo, puedes volver a como estaba desde «Medir y revisar».";
    }

    private static void Mensaje(string texto, System.Windows.MessageBoxImage icono) =>
        System.Windows.MessageBox.Show(texto, "MiOptimizadorWin11", System.Windows.MessageBoxButton.OK, icono);
}
