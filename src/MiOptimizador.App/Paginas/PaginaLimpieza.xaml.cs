using System.Windows;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>
/// Limpieza (la opción L de la consola): cuánto se puede liberar con cada limpieza y, con lo marcado, la operación con su
/// vista previa. La página nunca borra nada por su cuenta.
/// </summary>
public partial class PaginaLimpieza : System.Windows.Controls.Page, IPaginaConDatos
{
    public PaginaLimpieza()
    {
        InitializeComponent();
        DataContext = Modelo;
        Cargando = Modelo.CargarAsync();
        RegistroDePaginas.Registrar(this);
        Loaded += AlCargarse;
        Unloaded += AlDescargarse;
    }

    /// <summary>Los datos que enseña la página.</summary>
    public PaginaLimpiezaModelo Modelo { get; } = new();

    /// <summary>Termina con la primera medida (o, como mucho, a los 75 segundos; la medida sigue después).</summary>
    public Task Cargando { get; }

    /// <summary>
    /// La página se guarda al cambiar de sección y vuelve a cargarse al volver a ella: si mientras tanto ha habido una
    /// operación, se vuelve a medir.
    /// </summary>
    private void AlCargarse(object sender, RoutedEventArgs e) => Modelo.AlMostrarse();

    private void AlDescargarse(object sender, RoutedEventArgs e) => Modelo.AlOcultarse();
}
