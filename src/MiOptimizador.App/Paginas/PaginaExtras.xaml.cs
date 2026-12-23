using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>Extras: parpadeos de pantalla, apps de la Tienda que se quitaron y aislamiento del núcleo.</summary>
public partial class PaginaExtras : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaExtras()
    {
        InitializeComponent();
        RegistroDePaginas.Registrar(this);
    }

    /// <summary>Esta página todavía no lee datos: ya está lista.</summary>
    public Task Cargando { get; } = Task.CompletedTask;
}
