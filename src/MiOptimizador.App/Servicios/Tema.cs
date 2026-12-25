using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using MiOptimizadorWin11.Nucleo;
using Wpf.Ui.Appearance;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Servicios;

/// <summary>Cómo se elige el tema de la ventana.</summary>
public enum ModoTema
{
    /// <summary>Automático: el mismo que tiene Windows para las apps, y cambia cuando Windows cambia.</summary>
    Sistema,
    Claro,
    Oscuro,
}

/// <summary>
/// El tema claro u oscuro y el fondo de las ventanas. El modo automático lee el tema de Windows de la persona que usa el
/// equipo (no el de la cuenta que ha dado el permiso de administrador) y lo vuelve a leer cuando Windows avisa de un cambio.
/// </summary>
public static class Tema
{
    /// <summary>Mensaje con el que Windows avisa a las ventanas de que ha cambiado algún ajuste.</summary>
    private const int WM_SETTINGCHANGE = 0x001A;

    private const string ClaveDelTema = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static bool _fondoSolido;
    private static bool _cambioPendiente;
    private static HwndSource? _vigilada;

    /// <summary>El modo elegido. Empieza en automático.</summary>
    public static ModoTema Modo { get; private set; } = ModoTema.Sistema;

    /// <summary>true si ahora mismo se ve el tema oscuro.</summary>
    public static bool EsOscuro { get; private set; } = true;

    /// <summary>
    /// El fondo de las ventanas: Mica (el fondo translúcido de Windows 11) cuando el equipo lo admite, o un color liso.
    /// </summary>
    public static WpfUi.WindowBackdropType Fondo =>
        !_fondoSolido && WpfUi.WindowBackdrop.IsSupported(WpfUi.WindowBackdropType.Mica)
            ? WpfUi.WindowBackdropType.Mica
            : WpfUi.WindowBackdropType.None;

    /// <summary>
    /// El tema que eligió la persona la última vez (en preferencias.json, aparte del respaldo), o «Automático» si no eligió
    /// ninguno o lo guardado no vale. Nunca lanza.
    /// </summary>
    public static ModoTema Guardado() =>
        Enum.TryParse(Preferencias.Leer().Tema, ignoreCase: true, out ModoTema modo) && Enum.IsDefined(modo) ? modo : ModoTema.Sistema;

    /// <summary>
    /// Recuerda el tema elegido para la próxima vez, en segundo plano. No toca Windows ni el respaldo: «Revertir todo» no lo
    /// cambia. Si no se puede guardar, solo se olvida (queda apuntado en el registro de actividad).
    /// </summary>
    public static void Recordar(ModoTema modo) => _ = Task.Run(() => Preferencias.Cambiar(datos => datos.Tema = modo.ToString()));

    /// <summary>Siempre un color liso, sin Mica. La autoprueba lo usa para que las capturas salgan bien.</summary>
    public static void UsarFondoSolido() => _fondoSolido = true;

    /// <summary>Pone el tema en todas las ventanas abiertas.</summary>
    public static void Aplicar(ModoTema modo)
    {
        Modo = modo;
        bool oscuro = modo switch
        {
            ModoTema.Oscuro => true,
            ModoTema.Claro => false,
            _ => SistemaEnOscuro(),
        };
        EsOscuro = oscuro;
        try
        {
            ApplicationThemeManager.Apply(oscuro ? ApplicationTheme.Dark : ApplicationTheme.Light, Fondo, true);
        }
        catch (Exception error)
        {
            // El tema solo cambia cómo se ve: si falla, el programa sigue con el que tenía.
            Bitacora.Escribir("No se ha podido cambiar el tema: " + error.Message);
        }

        if (Application.Current is { } aplicacion)
        {
            foreach (Window ventana in aplicacion.Windows) PonerFondo(ventana);
        }
    }

    /// <summary>Prepara una ventana nueva: Mica o color liso. Se llama en su constructor.</summary>
    public static void PrepararVentana(WpfUi.FluentWindow ventana)
    {
        ArgumentNullException.ThrowIfNull(ventana);
        ventana.WindowBackdropType = Fondo;
        if (Fondo != WpfUi.WindowBackdropType.None) return;

        PonerFondo(ventana);
        // Al abrirse, WPF-UI le pone un color fijo; se cambia por el del tema cuando ya ha terminado de abrirse.
        ventana.Loaded += (_, _) =>
            ventana.Dispatcher.InvokeAsync(() => PonerFondo(ventana), DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Escucha los avisos de Windows en esa ventana (la principal) para seguir el tema de Windows en el modo automático.
    /// Se llama cuando la ventana ya existe para Windows (OnSourceInitialized).
    /// </summary>
    public static void Vigilar(Window ventana)
    {
        ArgumentNullException.ThrowIfNull(ventana);
        if (_vigilada is not null) return;
        IntPtr identificador = new WindowInteropHelper(ventana).Handle;
        if (identificador == IntPtr.Zero) return;
        _vigilada = HwndSource.FromHwnd(identificador);
        _vigilada?.AddHook(AlRecibirMensaje);
    }

    private static IntPtr AlRecibirMensaje(IntPtr ventana, int mensaje, IntPtr wParam, IntPtr lParam, ref bool atendido)
    {
        if (mensaje == WM_SETTINGCHANGE && Modo == ModoTema.Sistema && !_cambioPendiente && lParam != IntPtr.Zero
            && Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet")
        {
            // Windows manda varios avisos seguidos: se atiende uno, con calma, cuando la ventana está libre.
            _cambioPendiente = true;
            Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                _cambioPendiente = false;
                if (Modo == ModoTema.Sistema) Aplicar(ModoTema.Sistema);
            }, DispatcherPriority.Background);
        }
        return IntPtr.Zero;
    }

    /// <summary>Sin Mica, el fondo de la ventana sigue el color del tema (también al cambiar de tema).</summary>
    private static void PonerFondo(Window ventana)
    {
        if (Fondo == WpfUi.WindowBackdropType.None)
        {
            ventana.SetResourceReference(Control.BackgroundProperty, "ApplicationBackgroundBrush");
        }
    }

    /// <summary>
    /// El tema de las apps que ha elegido en Windows la persona que usa el equipo. Si no se puede leer, el claro,
    /// que es el que trae Windows.
    /// </summary>
    private static bool SistemaEnOscuro()
    {
        try
        {
            return Plataforma.Registro.Leer(true, ClaveDelTema, "AppsUseLightTheme") is { Dato: int valor } && valor == 0;
        }
        catch (Exception error)
        {
            // El tema solo cambia cómo se ve: un fallo al leerlo nunca debe impedir que se abra el programa.
            Bitacora.Escribir("No se ha podido leer el tema de Windows: " + error.Message);
            return false;
        }
    }
}
