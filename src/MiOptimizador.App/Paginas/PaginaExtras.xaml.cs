using System.Windows;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>
/// Extras: parpadeos de pantalla (MPO), apps de la Tienda que se quitaron y seguridad basada en virtualización (VBS).
/// </summary>
public partial class PaginaExtras : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaExtras()
    {
        InitializeComponent();
        DataContext = Modelo;
        Cargando = Modelo.CargarAsync();
        RegistroDePaginas.Registrar(this);
        Loaded += AlCargarse;
        Unloaded += AlDescargarse;
    }

    /// <summary>Los datos que enseña la página.</summary>
    public PaginaExtrasModelo Modelo { get; } = new();

    /// <summary>Termina cuando ya se han leído los datos de la página (o se ha explicado por qué no).</summary>
    public Task Cargando { get; }

    /// <summary>La página se guarda al cambiar de sección: se avisa al modelo cuando se ve y cuando deja de verse.</summary>
    private void AlCargarse(object sender, RoutedEventArgs e) => Modelo.CambiarVisible(true);

    private void AlDescargarse(object sender, RoutedEventArgs e) => Modelo.CambiarVisible(false);
}
