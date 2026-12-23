using System.ComponentModel;
using System.Windows;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>
/// Ajustes: cada ajuste que sabe hacer el programa, cómo está en este equipo, qué ganas y qué pierdes. La persona elige qué
/// incluir y lo aplica con vista previa. También la parte de Multimedia (MMCSS).
/// </summary>
public partial class PaginaAjustes : System.Windows.Controls.Page, IPaginaConDatos
{
    /// <summary>Los datos de la franja de arriba de la ventana principal (la simulación).</summary>
    private VentanaPrincipalModelo? _franja;

    public PaginaAjustes()
    {
        InitializeComponent();
        DataContext = Modelo;
        Cargando = Modelo.CargarAsync();
        RegistroDePaginas.Registrar(this);
        Loaded += AlCargarse;
        IsVisibleChanged += AlCambiarVisibilidad;
    }

    /// <summary>Los datos que enseña la página.</summary>
    public PaginaAjustesModelo Modelo { get; } = new();

    /// <summary>Termina cuando ya se ha leído cómo está cada ajuste (o se ha explicado por qué no).</summary>
    public Task Cargando { get; }

    /// <summary>Se apunta una sola vez a los cambios de la simulación, que se enciende y apaga en la franja de arriba.</summary>
    private void AlCargarse(object? sender, RoutedEventArgs e)
    {
        if (_franja is null && VentanaPrincipal.Actual?.Modelo is VentanaPrincipalModelo franja)
        {
            _franja = franja;
            franja.PropertyChanged += AlCambiarLaFranja;
        }
        Modelo.RefrescarSimulacion();
    }

    private void AlCambiarLaFranja(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(VentanaPrincipalModelo.Simulacion))
        {
            Modelo.RefrescarSimulacion();
        }
    }

    /// <summary>Si el equipo ha cambiado mientras la página no se veía, se vuelve a leer al volver a ella.</summary>
    private void AlCambiarVisibilidad(object? sender, DependencyPropertyChangedEventArgs e) =>
        Modelo.CambiarVisibilidad(e.NewValue is true);
}
