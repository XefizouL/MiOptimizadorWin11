using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>Memoria y apps: cómo se reparte la RAM y qué apps se abren solas al encender el equipo.</summary>
public partial class PaginaMemoriaYApps : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaMemoriaYApps()
    {
        InitializeComponent();
        RegistroDePaginas.Registrar(this);
    }

    /// <summary>Esta página todavía no lee datos: ya está lista.</summary>
    public Task Cargando { get; } = Task.CompletedTask;
}
