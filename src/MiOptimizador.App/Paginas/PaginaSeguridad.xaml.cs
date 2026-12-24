using System.Windows;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Servicios;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>
/// Seguridad: la auditoría de seguridad (opción A de la consola). Solo lee y explica. Para cambiar algo, lleva a la
/// página oficial de Windows.
/// </summary>
public partial class PaginaSeguridad : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaSeguridad()
    {
        InitializeComponent();
        DataContext = Modelo;
        Cargando = Modelo.CargarAsync();
        RegistroDePaginas.Registrar(this);
        Loaded += AlCargar;
        Unloaded += AlDescargar;
    }

    public PaginaSeguridadModelo Modelo { get; } = new();

    public Task Cargando { get; }

    /// <summary>Cada vez que se vuelve a la página (es la misma: se guarda al salir).</summary>
    private async void AlCargar(object sender, RoutedEventArgs e)
    {
        try
        {
            await Modelo.AlAbrirseAsync();
        }
        catch (Exception ex)
        {
            Bitacora.Escribir($"Seguridad: {ex.GetType().Name}: {ex.Message}");
            ServiciosUi.Avisar("No se ha podido revisar la seguridad", ex.Message,
                WpfUi.ControlAppearance.Danger, WpfUi.SymbolRegular.ErrorCircle24);
        }
    }

    private void AlDescargar(object sender, RoutedEventArgs e) => Modelo.AlCerrarse();
}
