using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>Seguridad: cómo está la protección de Windows, con consejos. Solo lee: no cambia nada.</summary>
public partial class PaginaSeguridad : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaSeguridad()
    {
        InitializeComponent();
        RegistroDePaginas.Registrar(this);
    }

    /// <summary>Esta página todavía no lee datos: ya está lista.</summary>
    public Task Cargando { get; } = Task.CompletedTask;
}
