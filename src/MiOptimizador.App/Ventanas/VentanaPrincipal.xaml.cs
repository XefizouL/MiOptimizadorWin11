using System.ComponentModel;
using System.Windows;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Paginas;
using MiOptimizadorWin11.Ventana.Servicios;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Ventanas;

/// <summary>
/// La ventana principal: barra de título, franja con la simulación y el tema, y el menú de la izquierda con las siete
/// páginas. Los avisos cortos y los diálogos se dibujan dentro de ella.
/// </summary>
public partial class VentanaPrincipal : WpfUi.FluentWindow
{
    public VentanaPrincipal()
    {
        Actual = this;
        DataContext = Modelo;
        InitializeComponent();
        Tema.PrepararVentana(this);
        if (App.EnAutoprueba)
        {
            // Sin animación al cambiar de página: así las capturas salen siempre igual.
            Navegacion.Transition = Wpf.Ui.Animations.Transition.None;
            Navegacion.TransitionDuration = 0;
        }
        ServiciosUi.Conectar(PresentadorAvisos, AnfitrionDialogos);
        Loaded += AlCargar;
        Closing += AlCerrar;
    }

    /// <summary>La ventana principal abierta (hay una sola), o null si todavía no se ha creado.</summary>
    public static VentanaPrincipal? Actual { get; private set; }

    /// <summary>Los datos de la franja de arriba.</summary>
    public VentanaPrincipalModelo Modelo { get; } = new();

    /// <summary>Abre la página de ese tipo (por ejemplo, <c>typeof(PaginaMedirYRevisar)</c>).</summary>
    /// <returns>false si no se ha podido, o si ya era la página que se estaba viendo.</returns>
    public bool Navegar(Type tipoDePagina)
    {
        ArgumentNullException.ThrowIfNull(tipoDePagina);
        return Navegacion.Navigate(tipoDePagina);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Ya existe para Windows: desde ahora puede recibir el aviso de que el tema de Windows ha cambiado.
        Tema.Vigilar(this);
    }

    /// <summary>La primera página se abre cuando la ventana ya está cargada (antes, el menú aún no está listo).</summary>
    private void AlCargar(object sender, RoutedEventArgs e)
    {
        Loaded -= AlCargar;
        Navegar(typeof(PaginaInicio));
    }

    /// <summary>A mitad de una operación no se cierra el programa.</summary>
    private void AlCerrar(object? sender, CancelEventArgs e)
    {
        if (VentanaOperacion.HayUnaEnMarcha) e.Cancel = true;
    }
}
