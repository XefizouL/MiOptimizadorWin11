using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;
using Wpf.Ui.Appearance;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>
/// Memoria y apps: cómo se reparte la RAM (como en RAMMap), cuatro botones para vaciarla a mano y las apps que se abren
/// solas al iniciar Windows (la opción M7 de la consola).
/// </summary>
public partial class PaginaMemoriaYApps : System.Windows.Controls.Page, IPaginaConDatos
{
    // Los colores de la barra de memoria en cada tema (los mismos tonos, un paso más claros en el oscuro).
    private static readonly Color EnUsoClaro = Color.FromRgb(0x25, 0x7D, 0xE0);
    private static readonly Color EnUsoOscuro = Color.FromRgb(0x33, 0x8C, 0xED);
    private static readonly Color ModificadaClaro = Color.FromRgb(0xF4, 0x72, 0x30);
    private static readonly Color ModificadaOscuro = Color.FromRgb(0xE7, 0x66, 0x24);
    private static readonly Color EnEsperaClaro = Color.FromRgb(0x00, 0xB8, 0x94);
    private static readonly Color EnEsperaOscuro = Color.FromRgb(0x00, 0xA8, 0x88);
    private static readonly Color LibreClaro = Color.FromRgb(0xA8, 0xA8, 0xA8);
    private static readonly Color LibreOscuro = Color.FromRgb(0x6A, 0x6A, 0x6A);

    /// <summary>
    /// Vuelve a leer la memoria cada 2 segundos, solo mientras la página se ve. Solo lee para dibujar la barra: nunca vacía
    /// nada.
    /// </summary>
    private readonly DispatcherTimer _reloj;

    private VentanaPrincipalModelo? _cabecera;
    private bool? _coloresOscuros;

    public PaginaMemoriaYApps()
    {
        InitializeComponent();
        PonerColores(Tema.EsOscuro);
        DataContext = Modelo;
        _reloj = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _reloj.Tick += AlTocarElReloj;
        Loaded += AlCargarse;
        Unloaded += AlDescargarse;
        IsVisibleChanged += AlCambiarVisibilidad;
        Cargando = Modelo.CargarAsync();
        RegistroDePaginas.Registrar(this);
    }

    /// <summary>Los datos que enseña la página.</summary>
    public PaginaMemoriaYAppsModelo Modelo { get; } = new();

    /// <summary>Termina cuando ya se han leído la memoria y la lista de apps (o se ha explicado por qué no).</summary>
    public Task Cargando { get; }

    /// <summary>
    /// La página aparece (también al volver a ella: el menú la guarda y la reutiliza). Se conecta a los avisos de tema y de
    /// simulación y enciende el reloj.
    /// </summary>
    private void AlCargarse(object sender, RoutedEventArgs e)
    {
        PonerColores(Tema.EsOscuro);
        ApplicationThemeManager.Changed -= AlCambiarTema;
        ApplicationThemeManager.Changed += AlCambiarTema;

        if (_cabecera is not null) _cabecera.PropertyChanged -= AlCambiarCabecera;
        _cabecera = VentanaPrincipal.Actual?.Modelo;
        if (_cabecera is not null) _cabecera.PropertyChanged += AlCambiarCabecera;

        Modelo.RefrescarSimulacion();
        RevisarReloj();
        Modelo.AlVolverAVerse();
    }

    /// <summary>La página se va (se ha elegido otra en el menú): se para el reloj y se desconectan los avisos.</summary>
    private void AlDescargarse(object sender, RoutedEventArgs e)
    {
        _reloj.Stop();
        Modelo.PaginaVisible = false;
        ApplicationThemeManager.Changed -= AlCambiarTema;
        if (_cabecera is not null) _cabecera.PropertyChanged -= AlCambiarCabecera;
        _cabecera = null;
    }

    private void AlCambiarVisibilidad(object sender, DependencyPropertyChangedEventArgs e) => RevisarReloj();

    /// <summary>El reloj solo anda mientras la página está cargada y se ve.</summary>
    private void RevisarReloj()
    {
        bool seVe = IsLoaded && IsVisible;
        Modelo.PaginaVisible = seVe;
        if (seVe && !_reloj.IsEnabled)
        {
            _reloj.Start();
            // Al volver a la página se ve al momento cómo está, sin esperar 2 segundos.
            _ = Modelo.LeerMemoriaAsync();
        }
        else if (!seVe && _reloj.IsEnabled)
        {
            _reloj.Stop();
        }
    }

    private void AlTocarElReloj(object? sender, EventArgs e)
    {
        // Con la ventana minimizada nadie mira la barra: no hace falta leer.
        if (Window.GetWindow(this) is { WindowState: WindowState.Minimized }) return;
        // LeerMemoriaAsync nunca termina con error (lo enseña en la página), así que no hace falta esperarla.
        _ = Modelo.LeerMemoriaAsync();
    }

    private void AlCambiarCabecera(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(VentanaPrincipalModelo.Simulacion))
        {
            Modelo.RefrescarSimulacion();
        }
    }

    private void AlCambiarTema(ApplicationTheme tema, Color acento)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.InvokeAsync(() => AlCambiarTema(tema, acento));
            return;
        }
        PonerColores(tema == ApplicationTheme.Dark);
    }

    /// <summary>
    /// Pone los colores de la barra y de la leyenda del tema claro o del oscuro. La página los usa con DynamicResource, así
    /// que cambian al momento.
    /// </summary>
    private void PonerColores(bool oscuro)
    {
        if (_coloresOscuros == oscuro) return;
        _coloresOscuros = oscuro;
        Resources["PincelMemoriaEnUso"] = Pincel(oscuro ? EnUsoOscuro : EnUsoClaro);
        Resources["PincelMemoriaModificada"] = Pincel(oscuro ? ModificadaOscuro : ModificadaClaro);
        Resources["PincelMemoriaEnEspera"] = Pincel(oscuro ? EnEsperaOscuro : EnEsperaClaro);
        Resources["PincelMemoriaLibre"] = Pincel(oscuro ? LibreOscuro : LibreClaro);
    }

    private static SolidColorBrush Pincel(Color color)
    {
        var pincel = new SolidColorBrush(color);
        pincel.Freeze();
        return pincel;
    }
}
