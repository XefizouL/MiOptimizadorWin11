using System.Windows;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>
/// Inicio: cómo es el equipo, su copia de seguridad, su seguridad y los dos perfiles recomendados (Seguro y Gaming).
/// </summary>
public partial class PaginaInicio : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaInicio()
    {
        InitializeComponent();
        DataContext = Modelo;
        Cargando = Modelo.CargarAsync();
        RegistroDePaginas.Registrar(this);
        Loaded += AlCargarse;
    }

    /// <summary>Los datos que enseña la página.</summary>
    public PaginaInicioModelo Modelo { get; } = new();

    /// <summary>Termina cuando ya se han leído los datos del equipo (o se ha explicado por qué no).</summary>
    public Task Cargando { get; }

    /// <summary>
    /// La página se guarda al cambiar de sección y vuelve a cargarse al volver a ella: entonces se pone al día la RAM
    /// y el texto de la simulación.
    /// </summary>
    private void AlCargarse(object sender, RoutedEventArgs e) => Modelo.AlMostrarse();
}
