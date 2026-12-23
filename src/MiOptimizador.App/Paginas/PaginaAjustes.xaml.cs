using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>Ajustes: el estado de cada ajuste del catálogo, con lo que se gana y lo que se pierde.</summary>
public partial class PaginaAjustes : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaAjustes()
    {
        InitializeComponent();
        RegistroDePaginas.Registrar(this);
    }

    /// <summary>Esta página todavía no lee datos: ya está lista.</summary>
    public Task Cargando { get; } = Task.CompletedTask;
}
