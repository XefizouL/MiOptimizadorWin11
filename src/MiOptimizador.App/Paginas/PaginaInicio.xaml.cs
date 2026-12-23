using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>Inicio: cómo es el equipo y los dos perfiles recomendados (Seguro y Gaming).</summary>
public partial class PaginaInicio : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaInicio()
    {
        InitializeComponent();
        DataContext = Modelo;
        Cargando = Modelo.CargarAsync();
        RegistroDePaginas.Registrar(this);
    }

    /// <summary>Los datos que enseña la página.</summary>
    public PaginaInicioModelo Modelo { get; } = new();

    /// <summary>Termina cuando ya se han leído los datos del equipo (o se ha explicado por qué no).</summary>
    public Task Cargando { get; }
}
