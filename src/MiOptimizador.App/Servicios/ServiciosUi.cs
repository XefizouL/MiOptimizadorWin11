using System.Windows;
using System.Windows.Threading;
using MiOptimizadorWin11.Nucleo;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Servicios;

/// <summary>
/// Los avisos cortos que aparecen abajo (y se van solos) y los diálogos con pregunta. Los dos se dibujan dentro de la
/// ventana principal, que los conecta al abrirse.
/// </summary>
public static class ServiciosUi
{
    /// <summary>Los avisos cortos de abajo (en WPF-UI se llaman «snackbar»).</summary>
    public static Wpf.Ui.ISnackbarService Avisos { get; } = new Wpf.Ui.SnackbarService();

    /// <summary>Los diálogos con pregunta, dibujados encima de la ventana principal.</summary>
    public static Wpf.Ui.IContentDialogService Dialogos { get; } = new Wpf.Ui.ContentDialogService();

    /// <summary>Lo llama la ventana principal al crearse, con los dos sitios donde se dibujan.</summary>
    public static void Conectar(WpfUi.SnackbarPresenter presentador, WpfUi.ContentDialogHost anfitrion)
    {
        ArgumentNullException.ThrowIfNull(presentador);
        ArgumentNullException.ThrowIfNull(anfitrion);
        Avisos.SetSnackbarPresenter(presentador);
        Dialogos.SetDialogHost(anfitrion);
    }

    /// <summary>Un aviso corto abajo, que se va solo a los 5 segundos. Se puede llamar desde cualquier hilo.</summary>
    public static void Avisar(string titulo, string mensaje, WpfUi.ControlAppearance aspecto, WpfUi.SymbolRegular icono)
    {
        Dispatcher? ui = Application.Current?.Dispatcher;
        if (ui is null) return;
        if (!ui.CheckAccess())
        {
            ui.InvokeAsync(() => Avisar(titulo, mensaje, aspecto, icono));
            return;
        }
        if (Avisos.GetSnackbarPresenter() is null) return;
        Avisos.Show(titulo, mensaje, aspecto, new WpfUi.SymbolIcon(icono), TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// Pregunta algo con un diálogo encima de la ventana principal.
    /// </summary>
    /// <returns>
    /// true solo si se pulsa <paramref name="textoSi"/>. En la autoprueba no se enseña nada y la respuesta es false.
    /// </returns>
    public static async Task<bool> PreguntarAsync(string titulo, string texto, string textoSi, string textoNo)
    {
        if (App.EnAutoprueba) return false;
        Dispatcher? ui = Application.Current?.Dispatcher;
        if (ui is null) return false;
        if (!ui.CheckAccess())
        {
            return await ui.InvokeAsync(() => PreguntarAsync(titulo, texto, textoSi, textoNo)).Task.Unwrap();
        }
        if (Dialogos.GetDialogHostEx() is null) return false;

        var dialogo = new WpfUi.ContentDialog
        {
            Title = titulo,
            Content = new System.Windows.Controls.TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = textoSi,
            CloseButtonText = textoNo,
            // Pulsar Intro sin pensar nunca debe aceptar.
            DefaultButton = WpfUi.ContentDialogButton.Close,
        };
        WpfUi.ContentDialogResult respuesta = await Dialogos.ShowAsync(dialogo, CancellationToken.None);
        return respuesta == WpfUi.ContentDialogResult.Primary;
    }

    /// <summary>
    /// Enseña las licencias de las piezas de otros que lleva el programa (WPF-UI, .NET), con barra para desplazarse. La
    /// licencia MIT pide que su aviso vaya en cada copia: este es su sitio en la ventana. Nunca lanza errores.
    /// </summary>
    public static async Task MostrarLicenciasAsync()
    {
        try
        {
            if (App.EnAutoprueba || Dialogos.GetDialogHostEx() is null) return;
            var texto = new System.Windows.Controls.TextBlock
            {
                Text = Licencias.Texto,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas, Courier New"),
                FontSize = 12,
            };
            var dialogo = new WpfUi.ContentDialog
            {
                Title = "Licencias",
                Content = new System.Windows.Controls.ScrollViewer
                {
                    Content = texto,
                    MaxHeight = 440,
                    HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                },
                CloseButtonText = "Cerrar",
                DefaultButton = WpfUi.ContentDialogButton.Close,
                DialogMaxWidth = 760,
            };
            await Dialogos.ShowAsync(dialogo, CancellationToken.None);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("No se han podido enseñar las licencias: " + error);
        }
    }
}
