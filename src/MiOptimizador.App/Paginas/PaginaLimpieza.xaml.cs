using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>Limpieza: archivos temporales y restos de actualizaciones que se pueden borrar.</summary>
public partial class PaginaLimpieza : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaLimpieza()
    {
        InitializeComponent();
        RegistroDePaginas.Registrar(this);
    }

    /// <summary>Esta página todavía no lee datos: ya está lista.</summary>
    public Task Cargando { get; } = Task.CompletedTask;
}
