using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Servicios;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Ventanas;

/// <summary>
/// La ventana donde el motor hace una operación: enseña lo que va haciendo, hace sus preguntas aquí mismo (con «Sí» y
/// «No») y termina con el resultado. No se puede cerrar a mitad. Es el único sitio de la ventana desde el que se cambia
/// algo del equipo.
/// </summary>
/// <remarks>
/// Punto de ampliación: otro paquete de trabajo añadirá aquí la vista previa antes de aplicar,
/// <c>internal static Task&lt;Resultado?&gt; MostrarPlanAsync(Window duenio, string titulo, Func&lt;Plan&gt; preparar)</c>
/// (interna, igual que <see cref="MostrarAsync"/>, porque <c>Plan</c> y <c>Resultado</c> son tipos internos del motor).
/// Puede reutilizar <see cref="EnMarcha"/>, el registro de líneas (<see cref="PonerLinea"/>), las barras de pregunta y el
/// resultado de esta ventana.
/// </remarks>
public partial class VentanaOperacion : WpfUi.FluentWindow
{
    /// <summary>Para que una operación muy larga no llene la ventana de líneas: se quitan las más antiguas.</summary>
    private const int MaximoDeLineas = 3000;

    private readonly Func<Resultado> _trabajo;
    private readonly bool _automatico;
    private readonly TaskCompletionSource<Resultado?> _cerrada = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _terminada = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource<bool>? _respuestaSiNo;
    private TaskCompletionSource<string?>? _respuestaOpcion;
    private Resultado? _resultado;
    private bool _empezada;
    private bool _forzarCierre;
    private bool _yaCerrada;

    private VentanaOperacion(string titulo, Func<Resultado> trabajo, bool automatico)
    {
        _trabajo = trabajo;
        _automatico = automatico;
        InitializeComponent();
        Title = titulo;
        TextoTitulo.Text = titulo;
        Tema.PrepararVentana(this);
        ContentRendered += AlAparecer;
        Closing += AlIntentarCerrar;
        Closed += AlCerrarse;
        PreviewKeyDown += AlPulsarTecla;
    }

    /// <summary>La ventana de operación abierta ahora (solo puede haber una), o null.</summary>
    internal static VentanaOperacion? Abierta { get; private set; }

    /// <summary>true si hay una operación en marcha: entonces no se puede cerrar el programa.</summary>
    public static bool HayUnaEnMarcha => Abierta?.EnMarcha == true;

    /// <summary>true mientras el motor está trabajando en esta ventana.</summary>
    public bool EnMarcha { get; private set; }

    /// <summary>Termina cuando el trabajo ha acabado (bien o mal), aunque la ventana siga abierta.</summary>
    internal Task Terminada => _terminada.Task;

    /// <summary>
    /// Abre la ventana encima de <paramref name="duenio"/> y hace <paramref name="trabajo"/> con el motor. Lo que el motor
    /// escribe se ve en la ventana, y sus preguntas se contestan en ella. Se puede llamar desde cualquier hilo.
    /// </summary>
    /// <remarks>Es interna porque <c>Resultado</c> es un tipo interno del motor.</remarks>
    /// <param name="trabajo">
    /// La operación del motor, que devuelve cómo ha terminado; por ejemplo,
    /// <c>() =&gt; Reversion.Deshacer(equipo, grupos)</c>.
    /// </param>
    /// <param name="automatico">
    /// true solo en la autoprueba: nadie contesta, así que cada pregunta recibe su respuesta de «sin nadie delante».
    /// </param>
    /// <returns>
    /// Cómo ha terminado la operación (el <c>Resultado</c> del motor), cuando la persona cierra la ventana. null si no se
    /// ha podido hacer: ya había otra operación abierta, la ventana no se ha podido abrir o el trabajo ha fallado con un
    /// error inesperado.
    /// </returns>
    internal static Task<Resultado?> MostrarAsync(Window duenio, string titulo, Func<Resultado> trabajo, bool automatico = false)
    {
        ArgumentNullException.ThrowIfNull(duenio);
        ArgumentNullException.ThrowIfNull(titulo);
        ArgumentNullException.ThrowIfNull(trabajo);
        if (!duenio.Dispatcher.CheckAccess())
        {
            return duenio.Dispatcher.InvokeAsync(() => MostrarAsync(duenio, titulo, trabajo, automatico)).Task.Unwrap();
        }
        if (Abierta is not null) return Task.FromResult<Resultado?>(null);

        var ventana = new VentanaOperacion(titulo, trabajo, automatico);
        try
        {
            ventana.Owner = duenio;
        }
        catch (InvalidOperationException)
        {
            // El dueño aún no se ha enseñado: la ventana se abre igual, centrada en la pantalla.
            ventana.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        Abierta = ventana;

        // ShowDialog no vuelve hasta que se cierra la ventana: se abre en el siguiente turno de la ventana y el resultado
        // llega por la tarea, para que quien la abre pueda esperarla con await.
        duenio.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                ventana.ShowDialog();
            }
            catch (Exception error)
            {
                // Cualquier error, no solo los previstos: InvokeAsync guarda el error en una tarea que nadie mira y no avisa
                // a nadie. Sin esto, quien espera la operación esperaría para siempre y no se podría abrir ninguna otra.
                Bitacora.Escribir("No se ha podido abrir la ventana de la operación: " + error);
                if (ReferenceEquals(Abierta, ventana)) Abierta = null;
                ventana._cerrada.TrySetResult(null);
            }
        });
        return ventana._cerrada.Task;
    }

    /// <summary>
    /// Vista previa y después los cambios: prepara el plan con el motor (sin cambiar nada), lo enseña para que la persona
    /// elija y, solo si pulsa «Aplicar» (o «Simular»), aplica lo elegido. Se puede llamar desde cualquier hilo.
    /// </summary>
    /// <remarks>
    /// PROVISIONAL, hasta que exista la vista previa de verdad: aplica sin preguntar todo lo que no tiene pregunta
    /// (lo que la tiene se deja fuera, que es lo prudente). La firma ya es la definitiva.
    /// </remarks>
    /// <param name="preparar">Lo que lee el motor; por ejemplo, <c>() =&gt; Motor.Preparar(op.Nombre, op.Ajustes, op.Acciones, equipo)</c>.</param>
    /// <param name="automatico">true solo en la autoprueba: nunca aplica nada si la simulación está apagada.</param>
    /// <returns>Como <see cref="MostrarAsync"/>; null también si la persona cancela en la vista previa.</returns>
    internal static Task<Resultado?> MostrarPlanAsync(Window duenio, string titulo, Func<Plan> preparar, bool automatico = false)
    {
        ArgumentNullException.ThrowIfNull(preparar);
        return MostrarAsync(duenio, titulo, () =>
        {
            Plan plan = preparar();
            if (automatico && !Motor.Simulacion) return Resultado.NoSeHaHecho;
            List<AjustePrevisto> sinPregunta = plan.Ajustes.Where(ajuste => ajuste.Pregunta is null).ToList();
            return Motor.AplicarPlan(plan, sinPregunta, plan.Limpiezas.ToList());
        }, automatico);
    }

    /// <summary>Cierra la ventana aunque el trabajo siga en marcha. Solo para la autoprueba.</summary>
    internal void CerrarDesdeCodigo()
    {
        _forzarCierre = true;
        if (!_yaCerrada) Close();
    }

    /// <summary>Añade una línea al registro de la ventana. La llama <see cref="PantallaVentana"/> en el hilo de la ventana.</summary>
    /// <param name="nivel">Sangría: 0 sin sangría, 1 un poco más adentro, y así.</param>
    /// <param name="conHueco">Antes había una línea en blanco: se deja un poco más de espacio.</param>
    internal void PonerLinea(TipoLinea tipo, string texto, int nivel, bool conHueco)
    {
        bool estabaAlFinal = Desplazador.VerticalOffset >= Desplazador.ScrollableHeight - 40;
        if (Registro.Children.Count >= MaximoDeLineas) Registro.Children.RemoveAt(0);

        double arriba = tipo switch
        {
            TipoLinea.Titulo => Registro.Children.Count == 0 ? 0 : 16,
            TipoLinea.Seccion => 12,
            _ => conHueco ? 8 : 2,
        };
        var linea = new System.Windows.Controls.TextBlock
        {
            Text = texto,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(Math.Min(Math.Max(nivel, 0), 6) * 16, arriba, 0, 0),
        };
        switch (tipo)
        {
            case TipoLinea.Titulo:
                linea.FontSize = 18;
                linea.FontWeight = FontWeights.SemiBold;
                linea.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
                break;
            case TipoLinea.Seccion:
                linea.FontSize = 15;
                linea.FontWeight = FontWeights.SemiBold;
                break;
            case TipoLinea.Elemento:
                linea.FontWeight = FontWeights.SemiBold;
                break;
            case TipoLinea.Detalle:
                linea.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
                break;
            case TipoLinea.Bien:
                linea.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SystemFillColorSuccessBrush");
                break;
            case TipoLinea.Aviso:
                linea.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SystemFillColorCautionBrush");
                break;
            case TipoLinea.Error:
                linea.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SystemFillColorCriticalBrush");
                linea.FontWeight = FontWeights.SemiBold;
                break;
        }
        Registro.Children.Add(linea);
        // Solo baja sola si la persona ya estaba viendo el final (si ha subido para leer algo, no se la mueve).
        if (estabaAlFinal) Desplazador.ScrollToEnd();
    }

    /// <summary>Enseña una pregunta de sí o no y espera la respuesta. «No» es la opción que tiene el foco.</summary>
    internal Task<bool> PreguntarSiNoAsync(string pregunta)
    {
        _respuestaSiNo?.TrySetResult(false);
        var respuesta = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _respuestaSiNo = respuesta;
        if (_yaCerrada)
        {
            respuesta.TrySetResult(false);
            return respuesta.Task;
        }
        TextoPregunta.Text = pregunta;
        BarraPregunta.Visibility = Visibility.Visible;
        TextoEstado.Text = "Esperando tu respuesta…";
        Desplazador.ScrollToEnd();
        BotonNo.Focus();
        return respuesta.Task;
    }

    /// <summary>Enseña las opciones del motor como botones y espera la elegida. «Cancelar» devuelve null.</summary>
    internal Task<string?> ElegirAsync(string mensaje, IReadOnlyList<(string Tecla, string Texto)> opciones)
    {
        _respuestaOpcion?.TrySetResult(null);
        var respuesta = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _respuestaOpcion = respuesta;
        if (_yaCerrada)
        {
            respuesta.TrySetResult(null);
            return respuesta.Task;
        }
        TextoOpciones.Text = mensaje;
        ListaOpciones.Children.Clear();
        foreach ((string tecla, string texto) in opciones)
        {
            ListaOpciones.Children.Add(BotonDeOpcion($"[{tecla}] {texto}", tecla));
        }
        ListaOpciones.Children.Add(BotonDeOpcion("Cancelar", null));
        BarraOpciones.Visibility = Visibility.Visible;
        TextoEstado.Text = "Elige una opción…";
        Desplazador.ScrollToEnd();
        return respuesta.Task;
    }

    private WpfUi.Button BotonDeOpcion(string texto, string? tecla)
    {
        var boton = new WpfUi.Button
        {
            Content = new System.Windows.Controls.TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap },
            MaxWidth = 760,
            Margin = new Thickness(0, 0, 8, 8),
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        boton.Click += (_, _) => ContestarOpcion(tecla);
        return boton;
    }

    /// <summary>El trabajo empieza cuando la ventana ya se ve, para que la persona vea todo desde la primera línea.</summary>
    private async void AlAparecer(object? sender, EventArgs e)
    {
        if (_empezada) return;
        _empezada = true;
        await EjecutarAsync();
    }

    private async Task EjecutarAsync()
    {
        EnMarcha = true;
        bool simulacion = Motor.Simulacion;
        try
        {
            Resultado resultado = await MotorUi.EnColaAsync(_trabajo, new PantallaVentana(this, _automatico));
            _resultado = resultado;
            MostrarResultado(resultado, simulacion);
        }
        catch (Exception error)
        {
            Bitacora.Escribir($"ERROR INESPERADO en la operación «{Title}»: {error}");
            string mensaje = error.Message;
            if (CarpetaDatos.Problema is null) mensaje += $" Los detalles están en {Rutas.ArchivoBitacora}.";
            PonerLinea(TipoLinea.Error, "[X] " + error.Message, 0, true);
            PonerResultado(WpfUi.InfoBarSeverity.Error, "Ha ocurrido un error que no esperaba.", mensaje);
        }
        finally
        {
            EnMarcha = false;
            _respuestaSiNo?.TrySetResult(false);
            _respuestaOpcion?.TrySetResult(null);
            Anillo.Visibility = Visibility.Collapsed;
            BarraPregunta.Visibility = Visibility.Collapsed;
            BarraOpciones.Visibility = Visibility.Collapsed;
            TextoEstado.Text = "Terminado.";
            BotonCerrar.IsEnabled = true;
            if (!_yaCerrada) BotonCerrar.Focus();
            _terminada.TrySetResult();
        }
    }

    private void MostrarResultado(Resultado resultado, bool simulacion)
    {
        (WpfUi.InfoBarSeverity gravedad, string titulo, string mensaje) = resultado switch
        {
            Resultado.Correcto when simulacion =>
                (WpfUi.InfoBarSeverity.Success, "Hecho.", "Era solo una simulación: no se ha cambiado nada en tu equipo."),
            Resultado.Correcto => (WpfUi.InfoBarSeverity.Success, "Hecho.", ""),
            Resultado.ConAvisos =>
                (WpfUi.InfoBarSeverity.Warning, "Hecho, pero algo no se ha podido cambiar.", "Mira las líneas en rojo."),
            Resultado.NoSeHaHecho => (WpfUi.InfoBarSeverity.Informational, "No se ha cambiado nada.", ""),
            Resultado.HayCambios =>
                (WpfUi.InfoBarSeverity.Warning, "Hay ajustes que ya no están como los dejaste.", "Mira la lista de arriba."),
            _ => (WpfUi.InfoBarSeverity.Warning, "Terminado.", "Mira las líneas de arriba."),
        };
        PonerResultado(gravedad, titulo, mensaje);
    }

    private void PonerResultado(WpfUi.InfoBarSeverity gravedad, string titulo, string mensaje)
    {
        BarraResultado.Severity = gravedad;
        BarraResultado.Title = titulo;
        BarraResultado.Message = mensaje;
        BarraResultado.IsOpen = true;
    }

    private void AlPulsarSi(object sender, RoutedEventArgs e) => ContestarSiNo(true);

    private void AlPulsarNo(object sender, RoutedEventArgs e) => ContestarSiNo(false);

    private void AlPulsarCerrar(object sender, RoutedEventArgs e) => Close();

    private void ContestarSiNo(bool si)
    {
        TaskCompletionSource<bool>? respuesta = _respuestaSiNo;
        _respuestaSiNo = null;
        BarraPregunta.Visibility = Visibility.Collapsed;
        if (EnMarcha) TextoEstado.Text = "Trabajando…";
        respuesta?.TrySetResult(si);
    }

    private void ContestarOpcion(string? tecla)
    {
        TaskCompletionSource<string?>? respuesta = _respuestaOpcion;
        _respuestaOpcion = null;
        BarraOpciones.Visibility = Visibility.Collapsed;
        ListaOpciones.Children.Clear();
        if (EnMarcha) TextoEstado.Text = "Trabajando…";
        respuesta?.TrySetResult(tecla);
    }

    /// <summary>Esc cierra la ventana, pero solo cuando ya ha terminado.</summary>
    private void AlPulsarTecla(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || EnMarcha) return;
        e.Handled = true;
        Close();
    }

    /// <summary>
    /// A mitad del trabajo la ventana no se cierra. Si había una pregunta, intentar cerrar cuenta como «No» (o como no
    /// elegir nada), igual que en la consola.
    /// </summary>
    private void AlIntentarCerrar(object? sender, CancelEventArgs e)
    {
        if (!EnMarcha || _forzarCierre) return;
        e.Cancel = true;
        if (_respuestaSiNo is not null) ContestarSiNo(false);
        if (_respuestaOpcion is not null) ContestarOpcion(null);
        TextoEstado.Text = "Espera a que termine: no se puede cerrar a mitad de los cambios.";
    }

    private void AlCerrarse(object? sender, EventArgs e)
    {
        _yaCerrada = true;
        _respuestaSiNo?.TrySetResult(false);
        _respuestaOpcion?.TrySetResult(null);
        if (ReferenceEquals(Abierta, this)) Abierta = null;
        _cerrada.TrySetResult(_resultado);
        // El motor ha llegado a trabajar: las páginas vuelven a leer cómo está el equipo.
        if (_empezada) Novedades.AvisarEquipoCambiado();
    }
}
