using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>Medir y revisar: medidas antes y después, lo que se ha cambiado y cómo deshacerlo.</summary>
public partial class PaginaMedirYRevisar : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaMedirYRevisar()
    {
        InitializeComponent();
        RegistroDePaginas.Registrar(this);
    }

    /// <summary>Esta página todavía no lee datos: ya está lista.</summary>
    public Task Cargando { get; } = Task.CompletedTask;
}
