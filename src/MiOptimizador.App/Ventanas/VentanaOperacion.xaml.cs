using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Servicios;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Ventanas;

/// <summary>
/// La ventana donde se cambia el equipo: es el único sitio de la ventana desde el que se cambia algo. Tiene dos fases.
/// En la primera (solo con <see cref="MostrarPlanAsync"/>) el motor lee cómo está el equipo sin cambiar nada y la ventana
/// enseña lo que haría, con una casilla en cada cosa; «Cancelar» cierra sin escribir nada. En la segunda el motor hace
/// lo elegido: se ve lo que va haciendo, sus preguntas se contestan aquí mismo (con «Sí» y «No») y termina con el
/// resultado. A mitad de la segunda fase no se puede cerrar. <see cref="MostrarAsync"/> empieza directamente en ella.
/// </summary>
public partial class VentanaOperacion : WpfUi.FluentWindow
{
    /// <summary>Para que una operación muy larga no llene la ventana de líneas: se quitan las más antiguas.</summary>
    private const int MaximoDeLineas = 3000;

    /// <summary>En la autoprueba, lo que la vista previa se queda a la vista antes de pulsar «Simular».</summary>
    private static readonly TimeSpan EsperaAutomatica = TimeSpan.FromSeconds(1.5);

    /// <summary>En la autoprueba, lo más que se espera a que avise de que ya tiene la captura de la vista previa.</summary>
    private static readonly TimeSpan EsperaMaximaCaptura = TimeSpan.FromSeconds(20);

    private readonly Func<Resultado>? _trabajo;
    private readonly Func<Plan>? _preparar;

    /// <summary>La persona ya ha elegido cada cosa en su página: la vista previa sale con todo marcado.</summary>
    private readonly bool _yaElegido;
    private readonly bool _automatico;
    private readonly TaskCompletionSource<Resultado?> _cerrada = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _terminada = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> _vistaPreviaLista = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _capturada = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource<bool>? _respuestaSiNo;
    private TaskCompletionSource<string?>? _respuestaOpcion;
    private Resultado? _resultado;
    private Plan? _plan;
    private VistaPreviaModelo? _vista;
    private Fase _fase;
    private bool _aparecida;

    /// <summary>true desde que el motor empieza la segunda fase (los cambios). Cancelar en la vista previa no cuenta.</summary>
    private bool _empezada;

    /// <summary>El plan no tenía nada que elegir: la segunda fase solo dice que no queda nada por cambiar.</summary>
    private bool _nadaQueElegir;

    private bool _forzarCierre;
    private bool _yaCerrada;

    private VentanaOperacion(string titulo, Func<Resultado>? trabajo, Func<Plan>? preparar, bool automatico,
        bool yaElegido = false)
    {
        _trabajo = trabajo;
        _preparar = preparar;
        _automatico = automatico;
        _yaElegido = yaElegido;
        InitializeComponent();
        Title = titulo;
        TextoTitulo.Text = titulo;
        CaberEnLaPantalla();
        Tema.PrepararVentana(this);
        PonerFase(preparar is null ? Fase.Trabajando : Fase.Leyendo);
        ContentRendered += AlAparecer;
        Closing += AlIntentarCerrar;
        Closed += AlCerrarse;
        PreviewKeyDown += AlPulsarTecla;
    }

    /// <summary>En qué punto está la ventana.</summary>
    private enum Fase
    {
        /// <summary>El motor está leyendo el equipo para la vista previa.</summary>
        Leyendo,

        /// <summary>La vista previa, esperando a que la persona elija.</summary>
        VistaPrevia,

        /// <summary>El motor hace (o ya ha hecho) los cambios: es la segunda fase.</summary>
        Trabajando,

        /// <summary>No se ha podido seguir: solo queda cerrar.</summary>
        Fallo,
    }

    /// <summary>La ventana de operación abierta ahora (solo puede haber una), o null.</summary>
    internal static VentanaOperacion? Abierta { get; private set; }

    /// <summary>
    /// true si hay una operación cambiando el equipo: entonces no se puede cerrar el programa. Durante la vista previa
    /// es false, porque todavía no se ha cambiado nada.
    /// </summary>
    public static bool HayUnaEnMarcha => Abierta?.EnMarcha == true;

    /// <summary>true mientras el motor está haciendo los cambios en esta ventana (la segunda fase).</summary>
    public bool EnMarcha { get; private set; }

    /// <summary>
    /// Termina cuando esta ventana ya no va a hacer nada más con el motor: la segunda fase ha acabado (bien o mal), la
    /// vista previa no se ha podido leer, o se ha cerrado sin llegar a la segunda fase. La ventana puede seguir abierta.
    /// </summary>
    internal Task Terminada => _terminada.Task;

    /// <summary>
    /// Para la autoprueba: termina con true cuando la vista previa ya se ve entera, o con false si no se va a ver (no se
    /// ha podido leer el equipo, no había nada que elegir o se ha cerrado la ventana).
    /// </summary>
    internal Task<bool> VistaPreviaLista => _vistaPreviaLista.Task;

    /// <summary>
    /// Abre la ventana encima de <paramref name="duenio"/> y hace <paramref name="trabajo"/> con el motor, sin vista
    /// previa. Lo que el motor escribe se ve en la ventana, y sus preguntas se contestan en ella. Se puede llamar desde
    /// cualquier hilo.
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
        return Abrir(duenio, () => new VentanaOperacion(titulo, trabajo, null, automatico));
    }

    /// <summary>
    /// Vista previa y después los cambios: prepara el plan con el motor (sin cambiar nada), lo enseña para que la persona
    /// elija y, solo si pulsa «Aplicar» (o «Simular» con la simulación encendida), hace lo elegido con el motor. Se puede
    /// llamar desde cualquier hilo.
    /// </summary>
    /// <remarks>
    /// Es interna porque <c>Plan</c> y <c>Resultado</c> son tipos internos del motor. Si el plan no tiene nada que elegir,
    /// pasa directamente a la segunda fase, que solo dice que no queda nada por cambiar (igual que la consola).
    /// </remarks>
    /// <param name="preparar">
    /// Lo que lee el motor, en su hilo; por ejemplo, <c>() =&gt; Motor.Preparar(op.Nombre, op.Ajustes, op.Acciones, equipo)</c>.
    /// </param>
    /// <param name="automatico">
    /// true solo en la autoprueba: enseña la vista previa un momento y pulsa «Simular» ella sola, pero solo si la
    /// simulación está encendida; si no, cancela. Nunca aplica nada de verdad.
    /// </param>
    /// <param name="yaElegido">
    /// true cuando la persona ya ha elegido cada cosa en una página que le enseñó antes lo que pierde (Limpieza): todo sale
    /// marcado y lo que la consola preguntaría se enseña como aviso. false (perfiles, Ajustes, Extras): lo que la consola
    /// pregunta sale sin marcar, y se marca en la vista previa después de leer su aviso.
    /// </param>
    /// <returns>Como <see cref="MostrarAsync"/>; null también si la persona cancela en la vista previa.</returns>
    internal static Task<Resultado?> MostrarPlanAsync(Window duenio, string titulo, Func<Plan> preparar, bool automatico = false,
        bool yaElegido = false)
    {
        ArgumentNullException.ThrowIfNull(duenio);
        ArgumentNullException.ThrowIfNull(titulo);
        ArgumentNullException.ThrowIfNull(preparar);
        return Abrir(duenio, () => new VentanaOperacion(titulo, null, preparar, automatico, yaElegido));
    }

    /// <summary>Solo para la autoprueba: ya ha guardado la captura de la vista previa, así que la ventana puede seguir.</summary>
    internal void VistaPreviaCapturada() => _capturada.TrySetResult();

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

    /// <summary>
    /// La parte común de las dos maneras de abrir la ventana: solo una a la vez, en el hilo de la ventana, y el
    /// resultado llega por la tarea cuando se cierra.
    /// </summary>
    private static Task<Resultado?> Abrir(Window duenio, Func<VentanaOperacion> crear)
    {
        if (!duenio.Dispatcher.CheckAccess())
        {
            return duenio.Dispatcher.InvokeAsync(() => Abrir(duenio, crear)).Task.Unwrap();
        }
        if (Abierta is not null) return Task.FromResult<Resultado?>(null);

        VentanaOperacion ventana = crear();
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
                ventana._vistaPreviaLista.TrySetResult(false);
                if (!ventana._empezada) ventana._terminada.TrySetResult();
                ventana._cerrada.TrySetResult(null);
            }
        });
        return ventana._cerrada.Task;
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

    /// <summary>El trabajo empieza cuando la ventana ya se ve, para que la persona vea todo desde el principio.</summary>
    private async void AlAparecer(object? sender, EventArgs e)
    {
        if (_aparecida) return;
        _aparecida = true;
        try
        {
            if (_preparar is not null) await PrepararVistaPreviaAsync(_preparar);
            else if (_trabajo is not null) await EjecutarAsync(_trabajo);
        }
        catch (Exception error)
        {
            // Las dos fases ya recogen sus propios errores: esto es por si falla algo de la propia ventana.
            Bitacora.Escribir($"ERROR INESPERADO en la ventana de la operación «{Title}»: {error}");
            MostrarFallo("Ha ocurrido un error que no esperaba.", error.Message);
        }
    }

    /// <summary>Fase 1: el motor lee el equipo sin cambiar nada y la ventana enseña lo que haría.</summary>
    private async Task PrepararVistaPreviaAsync(Func<Plan> preparar)
    {
        PonerFase(Fase.Leyendo);
        PlanLeido leido;
        try
        {
            leido = await MotorUi.EnColaAsync(() => LeerPlan(preparar));
        }
        catch (Exception error)
        {
            Bitacora.Escribir($"No se ha podido preparar la vista previa de «{Title}»: {error}");
            if (!_yaCerrada) MostrarFallo("No he podido leer cómo está tu equipo.", error.Message);
            return;
        }

        // Si se ha cancelado mientras se leía, no se enseña nada y no se cambia nada.
        if (_yaCerrada) return;

        var vista = new VistaPreviaModelo(leido.Contenido, leido.NombresDeModulo, leido.Motivo, Motor.Simulacion, _yaElegido);
        _plan = leido.Contenido;
        _vista = vista;

        if (vista.HayAlgoQueElegir)
        {
            MostrarVistaPrevia(vista);
            return;
        }

        // No hay nada que elegir: como en la consola, la segunda fase solo apunta lo que ya estaba puesto y lo dice.
        _vistaPreviaLista.TrySetResult(false);
        if ((_automatico || App.EnAutoprueba) && !Motor.Simulacion)
        {
            // La autoprueba nunca hace nada sin la simulación encendida.
            Close();
            return;
        }
        _nadaQueElegir = true;
        Plan plan = leido.Contenido;
        await EjecutarAsync(() => NadaQueElegir(plan));
    }

    /// <summary>Enseña la vista previa y deja el foco en la primera casilla.</summary>
    private void MostrarVistaPrevia(VistaPreviaModelo vista)
    {
        DataContext = vista;
        PonerFase(Fase.VistaPrevia);
        PonerEstadoDeLaVistaPrevia(vista);
        DesplazadorVistaPrevia.ScrollToTop();

        // Cuando ya está dibujada: el foco va a la primera casilla, y la autoprueba ya puede hacer su captura.
        Dispatcher.InvokeAsync(() =>
        {
            if (_yaCerrada || _fase != Fase.VistaPrevia)
            {
                _vistaPreviaLista.TrySetResult(false);
                return;
            }
            try
            {
                if (BuscarPrimera<System.Windows.Controls.CheckBox>(PanelVistaPrevia) is { } casilla) casilla.Focus();
                else BotonCancelar.Focus();
            }
            catch (Exception error)
            {
                // Sin foco la vista previa se puede usar igual: no merece la pena pararla.
                Bitacora.Escribir("No se ha podido poner el foco en la vista previa: " + error.Message);
            }
            _vistaPreviaLista.TrySetResult(true);
            if (_automatico) _ = SeguirSolaAsync();
        }, DispatcherPriority.Loaded);
    }

    private void PonerEstadoDeLaVistaPrevia(VistaPreviaModelo vista) =>
        TextoEstado.Text = vista.Simulacion
            ? "Vista previa con la simulación encendida: no se cambiará nada."
            : "Vista previa: todavía no se ha cambiado nada.";

    /// <summary>
    /// Solo en la autoprueba: deja la vista previa a la vista hasta que la autoprueba tiene su captura (o un rato como
    /// mucho) y después pulsa «Simular», pero solo con la simulación encendida. Si no, cancela.
    /// </summary>
    private async Task SeguirSolaAsync()
    {
        try
        {
            Task captura = Task.WhenAny(_capturada.Task, Task.Delay(EsperaMaximaCaptura));
            await Task.WhenAll(Task.Delay(EsperaAutomatica), captura);
            if (_yaCerrada || _fase != Fase.VistaPrevia || _vista is null) return;
            if (Motor.Simulacion && _vista.PuedeAplicar)
            {
                await AplicarAsync();
            }
            else
            {
                Bitacora.Escribir($"«{Title}»: la prueba automática cancela la vista previa (sin simulación no aplica nada).");
                Close();
            }
        }
        catch (Exception error)
        {
            Bitacora.Escribir($"ERROR INESPERADO en la prueba automática de «{Title}»: {error}");
            MostrarFallo("Ha ocurrido un error que no esperaba.", error.Message);
        }
    }

    private async void AlPulsarAplicar(object sender, RoutedEventArgs e)
    {
        try
        {
            await AplicarAsync();
        }
        catch (Exception error)
        {
            Bitacora.Escribir($"ERROR INESPERADO al aplicar «{Title}»: {error}");
            MostrarFallo("Ha ocurrido un error que no esperaba.", error.Message);
        }
    }

    private void AlPulsarCancelar(object sender, RoutedEventArgs e) => Close();

    /// <summary>De la vista previa a la segunda fase, con lo que está marcado.</summary>
    private Task AplicarAsync()
    {
        if (_fase != Fase.VistaPrevia || _vista is not { } vista || _plan is not { } plan) return Task.CompletedTask;
        if (vista.Simulacion != Motor.Simulacion)
        {
            // La simulación ha cambiado desde que se preparó la vista previa: primero se enseña el botón como toca, para
            // que nunca se aplique de verdad algo que se veía como «Simular».
            vista.CambiarSimulacion(Motor.Simulacion);
            PonerEstadoDeLaVistaPrevia(vista);
            return Task.CompletedTask;
        }
        if (!vista.PuedeAplicar) return Task.CompletedTask;

        List<AjustePrevisto> elegidos = vista.AjustesElegidos();
        List<LimpiezaPrevista> limpiezas = vista.LimpiezasElegidas();
        bool automatico = _automatico;
        return EjecutarAsync(() => AplicarLoElegido(plan, elegidos, limpiezas, automatico));
    }

    /// <summary>Fase 2: hace el trabajo con el motor, enseñando lo que escribe y preguntando aquí mismo.</summary>
    private async Task EjecutarAsync(Func<Resultado> trabajo)
    {
        PonerFase(Fase.Trabajando);
        _empezada = true;
        EnMarcha = true;
        bool simulacion = Motor.Simulacion;
        try
        {
            Resultado resultado = await MotorUi.EnColaAsync(trabajo, new PantallaVentana(this, _automatico));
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

    /// <summary>En el hilo del motor: lee el plan, el nombre de cada módulo y si este equipo admite cambios.</summary>
    private static PlanLeido LeerPlan(Func<Plan> preparar)
    {
        Plan plan = preparar();
        var nombres = new Dictionary<int, string>();
        foreach (AjustePrevisto previsto in plan.Ajustes)
        {
            int modulo = previsto.Ajuste.Modulo;
            if (!nombres.ContainsKey(modulo)) nombres[modulo] = MiOptimizadorWin11.Modulos.Catalogo.NombreDelModulo(modulo);
        }
        return new PlanLeido(plan, nombres, Motor.MotivoParaNoCambiar(plan.Equipo));
    }

    /// <summary>En el hilo del motor: lo marcado en la vista previa, con el mismo final que en la consola.</summary>
    private static Resultado AplicarLoElegido(Plan plan, List<AjustePrevisto> elegidos, List<LimpiezaPrevista> limpiezas,
        bool automatico)
    {
        bool simulacion = Motor.Simulacion;
        Consola.Titulo(plan.Nombre + (simulacion ? "  (SIMULACIÓN)" : ""));
        // Defensa extra: la prueba automática nunca cambia nada de verdad.
        if ((automatico || App.EnAutoprueba) && !simulacion)
        {
            Consola.Error("La prueba automática solo hace simulaciones: no se ha cambiado nada.");
            return Resultado.NoSeHaHecho;
        }

        string total = Motor.Total(elegidos, limpiezas);
        Consola.Seccion("Lo que has elegido: " + total);
        foreach (AjustePrevisto ajuste in elegidos) Consola.Linea("    " + ajuste.Titulo, ConsoleColor.Cyan);
        foreach (LimpiezaPrevista limpieza in limpiezas) Consola.Linea("    " + limpieza.Titulo, ConsoleColor.Cyan);
        Consola.Linea();
        Bitacora.Escribir($"Elegido en la vista previa: {total}.");
        return Motor.AplicarPlan(plan, elegidos, limpiezas);
    }

    /// <summary>En el hilo del motor: no había nada que elegir. Se cuenta lo que no se toca y el motor lo da por hecho.</summary>
    private static Resultado NadaQueElegir(Plan plan)
    {
        Consola.Titulo(plan.Nombre + (Motor.Simulacion ? "  (SIMULACIÓN)" : ""));
        if (plan.Notas.Count > 0)
        {
            Consola.Seccion("No hace falta tocar o no se puede en este equipo");
            foreach (string nota in plan.Notas) Consola.Parrafo("- " + nota, 4, ConsoleColor.DarkGray);
        }
        return Motor.AplicarPlan(plan, Array.Empty<AjustePrevisto>(), Array.Empty<LimpiezaPrevista>());
    }

    private void MostrarResultado(Resultado resultado, bool simulacion)
    {
        (WpfUi.InfoBarSeverity gravedad, string titulo, string mensaje) = resultado switch
        {
            Resultado.Correcto when _nadaQueElegir => (WpfUi.InfoBarSeverity.Success, "No queda nada por cambiar.",
                simulacion ? "Era solo una simulación: no se ha cambiado nada en tu equipo." : "Todo estaba ya como lo deja esta operación."),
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

    /// <summary>
    /// Algo ha fallado fuera de lo que hace el motor (por ejemplo, al leer el equipo para la vista previa): se explica
    /// y solo queda «Cerrar».
    /// </summary>
    private void MostrarFallo(string titulo, string motivo)
    {
        bool sinCambios = !_empezada;
        PonerFase(Fase.Fallo);
        PonerLinea(TipoLinea.Error, "[X] " + motivo, 0, true);
        if (sinCambios) PonerLinea(TipoLinea.Detalle, "No se ha cambiado nada.", 0, false);

        string mensaje = motivo + (sinCambios ? " No se ha cambiado nada." : "");
        if (CarpetaDatos.Problema is null) mensaje += $" Los detalles están en {Rutas.ArchivoBitacora}.";
        PonerResultado(WpfUi.InfoBarSeverity.Error, titulo, mensaje);
        BotonCerrar.IsEnabled = true;
        if (!_yaCerrada) BotonCerrar.Focus();
        _vistaPreviaLista.TrySetResult(false);
        // Si la segunda fase sigue en marcha, ya avisará ella al terminar.
        if (!EnMarcha) _terminada.TrySetResult();
    }

    /// <summary>Enseña lo que toca en cada fase: el centro de la ventana, la barra de abajo y el anillo.</summary>
    private void PonerFase(Fase fase)
    {
        _fase = fase;
        bool primeraFase = fase is Fase.Leyendo or Fase.VistaPrevia;
        PanelLeyendo.Visibility = Ver(fase == Fase.Leyendo);
        PanelVistaPrevia.Visibility = Ver(fase == Fase.VistaPrevia);
        MarcoRegistro.Visibility = Ver(!primeraFase);
        BarraVistaPrevia.Visibility = Ver(primeraFase);
        BotonAplicar.Visibility = Ver(fase == Fase.VistaPrevia);
        BarraFinal.Visibility = Ver(!primeraFase);
        Anillo.Visibility = Ver(fase == Fase.Trabajando);
        TextoEstado.Text = fase switch
        {
            Fase.Leyendo => "Preparando la vista previa…",
            Fase.Trabajando => "Trabajando…",
            Fase.Fallo => _empezada ? "Terminado." : "No se ha cambiado nada.",
            _ => TextoEstado.Text,
        };
    }

    private static Visibility Ver(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>En pantallas pequeñas la ventana se encoge para que quepa entera.</summary>
    private void CaberEnLaPantalla()
    {
        Rect zona = SystemParameters.WorkArea;
        if (zona.Width < 1 || zona.Height < 1) return;
        MinWidth = Math.Min(MinWidth, zona.Width);
        MinHeight = Math.Min(MinHeight, zona.Height);
        Width = Math.Max(MinWidth, Math.Min(Width, zona.Width - 32));
        Height = Math.Max(MinHeight, Math.Min(Height, zona.Height - 32));
    }

    /// <summary>El primer elemento de ese tipo dentro de <paramref name="raiz"/>, recorriendo lo que se dibuja, o null.</summary>
    private static T? BuscarPrimera<T>(DependencyObject raiz)
        where T : DependencyObject
    {
        int hijos = System.Windows.Media.VisualTreeHelper.GetChildrenCount(raiz);
        for (int i = 0; i < hijos; i++)
        {
            DependencyObject hijo = System.Windows.Media.VisualTreeHelper.GetChild(raiz, i);
            if (hijo is T encontrado) return encontrado;
            if (BuscarPrimera<T>(hijo) is { } dentro) return dentro;
        }
        return null;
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

    /// <summary>Esc cierra la ventana cuando no está cambiando nada. En la vista previa es lo mismo que «Cancelar».</summary>
    private void AlPulsarTecla(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || EnMarcha) return;
        e.Handled = true;
        Close();
    }

    /// <summary>
    /// A mitad de los cambios la ventana no se cierra. Si había una pregunta, intentar cerrar cuenta como «No» (o como no
    /// elegir nada), igual que en la consola. En la vista previa sí se puede cerrar: es lo mismo que «Cancelar».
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
        if (_fase is Fase.Leyendo or Fase.VistaPrevia)
        {
            Bitacora.Escribir($"«{Title}»: se ha cerrado en la vista previa. No se ha cambiado nada.");
        }
        _vistaPreviaLista.TrySetResult(false);
        _capturada.TrySetResult();
        // Sin segunda fase el motor ya no hará nada más por esta ventana. Con ella, avisa la propia segunda fase al acabar.
        if (!_empezada) _terminada.TrySetResult();
        if (ReferenceEquals(Abierta, this)) Abierta = null;
        _cerrada.TrySetResult(_resultado);
        // El motor ha llegado a hacer los cambios: las páginas vuelven a leer cómo está el equipo.
        if (_empezada) Novedades.AvisarEquipoCambiado();
    }

    /// <summary>Lo que se lee en el hilo del motor para la vista previa.</summary>
    /// <param name="Contenido">El plan del motor.</param>
    /// <param name="NombresDeModulo">El nombre de cada módulo que sale en el plan.</param>
    /// <param name="Motivo">Por qué no se puede cambiar nada en este equipo, o null si se puede.</param>
    private sealed record PlanLeido(Plan Contenido, IReadOnlyDictionary<int, string> NombresDeModulo, string? Motivo);
}
