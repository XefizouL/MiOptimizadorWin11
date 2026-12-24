using System.Windows;
using System.Windows.Threading;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Servicios;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Paginas;

/// <summary>
/// Medir y revisar: antes y después (opción C), si algo ha vuelto a cambiar (U), el historial para deshacer un ajuste (H)
/// y revertir todo (R).
/// </summary>
public partial class PaginaMedirYRevisar : System.Windows.Controls.Page, IPaginaConDatos
{
    private bool _irARevisionAlCargar;

    public PaginaMedirYRevisar()
    {
        InitializeComponent();
        DataContext = Modelo;
        Cargando = Modelo.CargarAsync();
        RegistroDePaginas.Registrar(this);
        Loaded += AlCargarse;
        Unloaded += AlDescargarse;
    }

    /// <summary>Los datos que enseña la página.</summary>
    public PaginaMedirYRevisarModelo Modelo { get; } = new();

    /// <summary>Termina cuando ya se ha medido y leído la copia de seguridad (o se ha explicado por qué no).</summary>
    public Task Cargando { get; }

    /// <summary>
    /// Lleva la vista a «¿Ha cambiado algo?». Sirve para el aviso de Inicio que dice cuántos ajustes han cambiado: si la
    /// página aún no se ve, lo hace al aparecer.
    /// </summary>
    public void IrARevision()
    {
        if (!IsLoaded)
        {
            _irARevisionAlCargar = true;
            return;
        }
        // Después de colocar la página, para que ya se sepa dónde queda la sección.
        Dispatcher.InvokeAsync(() => SeccionRevision.BringIntoView(), DispatcherPriority.Loaded);
    }

    private async void AlCargarse(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_irARevisionAlCargar)
            {
                _irARevisionAlCargar = false;
                IrARevision();
            }
            await Modelo.AlMostrarseAsync();
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Medir y revisar: fallo al volver a la página: " + error);
            ServiciosUi.Avisar("No se ha podido actualizar la página", error.Message,
                WpfUi.ControlAppearance.Caution, WpfUi.SymbolRegular.Warning24);
        }
    }

    private void AlDescargarse(object sender, RoutedEventArgs e) => Modelo.AlOcultarse();
}
