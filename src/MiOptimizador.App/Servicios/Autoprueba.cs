using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Modelos;
using MiOptimizadorWin11.Ventana.Paginas;
using MiOptimizadorWin11.Ventana.Ventanas;

namespace MiOptimizadorWin11.Ventana.Servicios;

/// <summary>
/// La prueba automática de la ventana («MiOptimizadorWin11.exe --autoprueba carpeta»). Abre las siete páginas, espera a
/// que cada una tenga sus datos y guarda una captura de cada una; repite Inicio con el tema claro; y hace el perfil Seguro
/// en modo simulación, que nunca cambia nada: captura su vista previa y, después, lo que ha hecho la simulación. Al final
/// escribe «informe-autoprueba.txt» y se cierra: código 0 si todo ha ido bien, 1 si algo ha fallado y 2 si se ha quedado
/// colgada (lo corta un vigilante a los 7 minutos).
/// Nunca enseña un aviso ni un diálogo, y nunca aplica nada.
/// </summary>
public static class Autoprueba
{
    private const string NombreDelInforme = "informe-autoprueba.txt";
    private const string TituloDeLaOperacion = "PERFIL SEGURO RECOMENDADO";
    private const string ArchivoVistaPrevia = "09-vista-previa.png";
    private const string ArchivoOperacion = "10-operacion-simulada.png";

    /// <summary>
    /// El vigilante corta aquí. Deja sitio a los pasos lentos (las máquinas de pruebas con procesador ARM lo hacen todo
    /// emulado) y aun así termina antes de que el guion de pruebas deje de esperar (540 s), con su informe escrito.
    /// </summary>
    private static readonly TimeSpan LimiteTotal = TimeSpan.FromSeconds(420);
    private static readonly TimeSpan EsperaPorPagina = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan EsperaVentanaOperacion = TimeSpan.FromSeconds(30);

    /// <summary>Lo más que puede tardar la operación simulada entera: leer el equipo para la vista previa y simular.</summary>
    private static readonly TimeSpan EsperaOperacion = TimeSpan.FromSeconds(180);
    private static readonly TimeSpan Asentar = TimeSpan.FromMilliseconds(700);

    private static readonly (Type Pagina, string Nombre, string Archivo)[] Recorrido =
    [
        (typeof(PaginaInicio), "Inicio", "01-inicio.png"),
        (typeof(PaginaAjustes), "Ajustes", "02-ajustes.png"),
        (typeof(PaginaMemoriaYApps), "Memoria y apps", "03-memoria-y-apps.png"),
        (typeof(PaginaLimpieza), "Limpieza", "04-limpieza.png"),
        (typeof(PaginaMedirYRevisar), "Medir y revisar", "05-medir-y-revisar.png"),
        (typeof(PaginaSeguridad), "Seguridad", "06-seguridad.png"),
        (typeof(PaginaExtras), "Extras", "07-extras.png"),
    ];

    private static readonly object Cerrojo = new();
    private static readonly List<string> Pasos = [];
    private static readonly Stopwatch Reloj = new();
    private static string? _carpeta;
    private static bool _hayErrores;
    private static bool _terminando;

    /// <summary>El vigilante: si la autoprueba se queda colgada, la corta. Se guarda aquí para que no desaparezca.</summary>
    private static System.Threading.Timer? _vigilante;

    /// <summary>
    /// true si algún paso ha fallado, también si ha sido mientras el programa ya se cerraba. App lo mira al salir para que
    /// el código de salida diga lo mismo que el informe.
    /// </summary>
    internal static bool HayErrores
    {
        get
        {
            lock (Cerrojo) return _hayErrores;
        }
    }

    /// <summary>Empieza la autoprueba. Lo llama App al abrirse, con la ventana principal ya enseñada.</summary>
    /// <param name="carpeta">Dónde se dejan las capturas y el informe. Ya existe.</param>
    public static void Iniciar(VentanaPrincipal principal, string carpeta)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentException.ThrowIfNullOrWhiteSpace(carpeta);
        _carpeta = carpeta;
        Reloj.Start();
        _vigilante = new System.Threading.Timer(_ => SeAcaboElTiempo(), null, LimiteTotal, Timeout.InfiniteTimeSpan);
        _ = RecorrerAsync(principal);
    }

    /// <summary>
    /// Un error que nadie esperaba (lo llama App desde sus manejadores de errores). Se apunta y se escribe ya el
    /// informe, porque después el programa se cierra.
    /// </summary>
    internal static void FalloGrave(Exception? error)
    {
        Apuntar(false, "Error inesperado", Reloj.Elapsed, error is null ? "sin detalles" : $"{error.GetType().Name}: {error.Message}");
        EscribirInforme();
    }

    private static async Task RecorrerAsync(VentanaPrincipal principal)
    {
        try
        {
            await PasoAsync("Ventana abierta", async () =>
            {
                await EsperarQueAsync(() => principal.IsLoaded, EsperaPorPagina, "la ventana principal no ha terminado de abrirse");
                return FormattableString.Invariant($"{principal.ActualWidth:0} x {principal.ActualHeight:0}");
            });

            foreach ((Type pagina, string nombre, string archivo) in Recorrido)
            {
                await PasoAsync("Página " + nombre, () => CapturarPaginaAsync(principal, pagina, archivo));
            }

            await PasoAsync("Inicio con el tema claro", async () =>
            {
                principal.Modelo.TemaElegido = (int)ModoTema.Claro;
                try
                {
                    return await CapturarPaginaAsync(principal, typeof(PaginaInicio), "08-inicio-claro.png");
                }
                finally
                {
                    principal.Modelo.TemaElegido = (int)ModoTema.Oscuro;
                }
            });

            await PasoAsync("Operación simulada", () => OperacionSimuladaAsync(principal));
        }
        catch (Exception error)
        {
            Apuntar(false, "Autoprueba", Reloj.Elapsed, $"{error.GetType().Name}: {error.Message}");
        }
        Terminar();
    }

    /// <summary>Hace un paso y apunta cómo ha ido. Si falla, se apunta el error y la autoprueba sigue con el siguiente.</summary>
    private static async Task PasoAsync(string paso, Func<Task<string>> hacer)
    {
        var reloj = Stopwatch.StartNew();
        try
        {
            string detalle = await hacer();
            Apuntar(true, paso, reloj.Elapsed, detalle);
        }
        catch (Exception error)
        {
            Apuntar(false, paso, reloj.Elapsed, $"{error.GetType().Name}: {error.Message}");
            Bitacora.Escribir($"Autoprueba: ha fallado «{paso}»: {error}");
        }
    }

    private static async Task<string> CapturarPaginaAsync(VentanaPrincipal principal, Type tipo, string archivo)
    {
        // Navegar devuelve false si ya era la página que se está viendo (Inicio, al empezar): entonces solo se espera a
        // que termine de abrirse. Si además no existe ninguna página de ese tipo, no se ha podido abrir.
        bool navegado = principal.Navegar(tipo);
        if (!navegado && RegistroDePaginas.Buscar(tipo) is null)
        {
            throw new InvalidOperationException("no se ha podido abrir la página");
        }

        var reloj = Stopwatch.StartNew();
        IPaginaConDatos pagina = await BuscarAsync<IPaginaConDatos>(
            () => (RegistroDePaginas.Buscar(tipo) is { } encontrada && encontrada is FrameworkElement { IsLoaded: true })
                ? encontrada
                : null,
            EsperaPorPagina,
            "la página no se ha abierto");

        TimeSpan queda = EsperaPorPagina - reloj.Elapsed;
        if (queda > TimeSpan.Zero) await Task.WhenAny(pagina.Cargando, Task.Delay(queda));
        if (!pagina.Cargando.IsCompleted)
        {
            throw new TimeoutException(
                FormattableString.Invariant($"la página no ha terminado de leer sus datos en {EsperaPorPagina.TotalSeconds:0} segundos"));
        }

        await AsentarAsync();
        Guardar(principal, archivo);
        return archivo;
    }

    /// <summary>
    /// El perfil Seguro de verdad, pero en simulación. El motor lee el equipo y la ventana enseña la vista previa, que se
    /// captura; después la ventana pulsa «Simular» ella sola (solo lo hace con la simulación encendida) y el motor cuenta
    /// lo que haría sin escribir nada, que también se captura. La simulación se enciende solo para este paso.
    /// </summary>
    private static async Task<string> OperacionSimuladaAsync(VentanaPrincipal principal)
    {
        bool simulacionAntes = Motor.Simulacion;
        Task<Resultado?>? operacion = null;
        VentanaOperacion? ventana = null;
        try
        {
            Motor.Simulacion = true;
            principal.Modelo.Refrescar();
            if (!Motor.Simulacion) throw new InvalidOperationException("no se ha podido encender la simulación");

            Equipo equipo = await DatosDelEquipo.ObtenerAsync();
            var reloj = Stopwatch.StartNew();

            Task<Resultado?> abierta = VentanaOperacion.MostrarPlanAsync(
                principal,
                TituloDeLaOperacion,
                () =>
                {
                    // Defensa extra: si por lo que sea la simulación estuviera apagada, no se prepara nada.
                    if (!Motor.Simulacion) throw new InvalidOperationException("La autoprueba solo puede hacer simulaciones.");
                    var perfil = Operaciones.PerfilSeguro(equipo);
                    return Motor.Preparar(perfil.Nombre, perfil.Ajustes, perfil.Acciones, equipo);
                },
                automatico: true);
            operacion = abierta;

            VentanaOperacion encontrada = await BuscarAsync<VentanaOperacion>(
                () =>
                {
                    if (abierta.IsCompleted) throw new InvalidOperationException("la ventana de la operación no se ha podido abrir");
                    return (VentanaOperacion.Abierta is { IsLoaded: true } enPantalla) ? enPantalla : null;
                },
                EsperaVentanaOperacion,
                "la ventana de la operación no se ha abierto");
            ventana = encontrada;

            // Primera fase: la vista previa. La ventana no pulsa «Simular» hasta que tiene su captura (o pasa un rato).
            if (!await AcabaATiempoAsync(encontrada.VistaPreviaLista, EsperaOperacion - reloj.Elapsed))
            {
                encontrada.CerrarDesdeCodigo();
                throw new TimeoutException(
                    FormattableString.Invariant($"la vista previa no ha salido en {EsperaOperacion.TotalSeconds:0} segundos"));
            }
            string vistaPrevia = "sin vista previa (no había nada que elegir)";
            try
            {
                if (await encontrada.VistaPreviaLista)
                {
                    await AsentarAsync();
                    Guardar(encontrada, ArchivoVistaPrevia);
                    vistaPrevia = ArchivoVistaPrevia;
                }
            }
            finally
            {
                encontrada.VistaPreviaCapturada();
            }

            // Segunda fase: la simulación.
            if (!await AcabaATiempoAsync(encontrada.Terminada, EsperaOperacion - reloj.Elapsed))
            {
                encontrada.CerrarDesdeCodigo();
                throw new TimeoutException(
                    FormattableString.Invariant($"la operación no ha terminado en {EsperaOperacion.TotalSeconds:0} segundos"));
            }
            if (!ReferenceEquals(VentanaOperacion.Abierta, encontrada))
            {
                throw new InvalidOperationException("la ventana de la operación se ha cerrado sin hacer la simulación");
            }

            await AsentarAsync();
            Guardar(encontrada, ArchivoOperacion);
            encontrada.CerrarDesdeCodigo();

            Resultado? resultado = await abierta;
            if (resultado is null) throw new InvalidOperationException("la operación no ha terminado bien (mira el registro de actividad)");
            if (resultado != Resultado.Correcto) throw new InvalidOperationException($"la operación ha terminado con «{resultado}»");
            return $"{vistaPrevia} y {ArchivoOperacion}, resultado {resultado}";
        }
        finally
        {
            // La simulación vuelve a como estaba, pero solo cuando la ventana ya no puede pedir nada más al motor: una
            // operación que siguiera en marcha no debe encontrarla apagada.
            bool sinNadaEnMarcha = ventana is not null
                ? ventana.Terminada.IsCompleted
                : operacion is null || operacion.IsCompleted;
            if (sinNadaEnMarcha)
            {
                Motor.Simulacion = simulacionAntes;
                principal.Modelo.Refrescar();
            }
            else
            {
                Bitacora.Escribir("Autoprueba: la operación simulada sigue en marcha, así que la simulación se queda encendida.");
            }
        }
    }

    /// <summary>Espera a que <paramref name="tarea"/> termine, como mucho <paramref name="limite"/>. true si ha terminado.</summary>
    private static async Task<bool> AcabaATiempoAsync(Task tarea, TimeSpan limite)
    {
        if (!tarea.IsCompleted && limite > TimeSpan.Zero) await Task.WhenAny(tarea, Task.Delay(limite));
        return tarea.IsCompleted;
    }

    /// <summary>Espera a que la ventana haya terminado de moverse y de dibujarse.</summary>
    private static async Task AsentarAsync()
    {
        await Task.Delay(Asentar);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    private static async Task EsperarQueAsync(Func<bool> condicion, TimeSpan limite, string queFalta)
    {
        var reloj = Stopwatch.StartNew();
        while (!condicion())
        {
            if (reloj.Elapsed > limite) throw new TimeoutException(queFalta);
            await Task.Delay(100);
        }
    }

    private static async Task<T> BuscarAsync<T>(Func<T?> buscar, TimeSpan limite, string queFalta)
        where T : class
    {
        var reloj = Stopwatch.StartNew();
        while (true)
        {
            if (buscar() is { } encontrado) return encontrado;
            if (reloj.Elapsed > limite) throw new TimeoutException(queFalta);
            await Task.Delay(100);
        }
    }

    /// <summary>
    /// Guarda en PNG lo que se ve dentro de la ventana, con los píxeles reales de la pantalla (también con la letra
    /// agrandada en Windows).
    /// </summary>
    private static void Guardar(Window ventana, string archivo)
    {
        if (ventana.Content is not FrameworkElement contenido) throw new InvalidOperationException("la ventana no tiene contenido");
        contenido.UpdateLayout();
        double ancho = contenido.ActualWidth;
        double alto = contenido.ActualHeight;
        if (ancho < 1 || alto < 1) throw new InvalidOperationException("la ventana está vacía o minimizada");

        DpiScale escala = VisualTreeHelper.GetDpi(contenido);
        int pixelesDeAncho = (int)Math.Ceiling(ancho * escala.DpiScaleX);
        int pixelesDeAlto = (int)Math.Ceiling(alto * escala.DpiScaleY);
        var mapa = new RenderTargetBitmap(pixelesDeAncho, pixelesDeAlto, escala.PixelsPerInchX, escala.PixelsPerInchY,
            PixelFormats.Pbgra32);

        // Primero el fondo: el contenido es transparente donde la ventana pinta su propio fondo.
        var fondo = new DrawingVisual();
        using (DrawingContext lienzo = fondo.RenderOpen())
        {
            lienzo.DrawRectangle(FondoDe(ventana), null, new Rect(0, 0, ancho, alto));
        }
        mapa.Render(fondo);
        mapa.Render(contenido);

        var codificador = new PngBitmapEncoder();
        codificador.Frames.Add(BitmapFrame.Create(mapa));
        using FileStream salida = File.Create(Path.Combine(_carpeta!, archivo));
        codificador.Save(salida);
    }

    private static Brush FondoDe(Window ventana)
    {
        if (ventana.Background is SolidColorBrush { Color.A: 255 } liso) return liso;
        return Application.Current.TryFindResource("ApplicationBackgroundBrush") as Brush ?? Brushes.Black;
    }

    private static void Apuntar(bool bien, string paso, TimeSpan duracion, string detalle)
    {
        string linea = FormattableString.Invariant(
            $"{(bien ? "OK" : "ERROR")} {paso} ({duracion.TotalSeconds:0.0} s) {detalle.ReplaceLineEndings(" ")}");
        lock (Cerrojo)
        {
            Pasos.Add(linea.TrimEnd());
            if (!bien) _hayErrores = true;
        }
    }

    /// <summary>Al acabar todos los pasos: informe y cierre con 0 (todo bien) o 1 (algo ha fallado).</summary>
    private static void Terminar()
    {
        int codigo;
        lock (Cerrojo)
        {
            if (_terminando) return;
            _terminando = true;
            codigo = _hayErrores ? 1 : 0;
        }
        EscribirInforme();
        // El vigilante sigue, pero con menos tiempo: si el cierre se quedara colgado, corta en un minuto.
        _vigilante?.Change(TimeSpan.FromSeconds(60), Timeout.InfiniteTimeSpan);
        // Si la operación se hubiera quedado abierta, se cierra: con ella abierta el programa no se cerraría.
        VentanaOperacion.Abierta?.CerrarDesdeCodigo();
        Application.Current.Shutdown(codigo);
    }

    /// <summary>Lo llama el vigilante (en otro hilo) si la autoprueba sigue en marcha al llegar al límite.</summary>
    private static void SeAcaboElTiempo()
    {
        Apuntar(false, "Vigilante", Reloj.Elapsed,
            FormattableString.Invariant($"la autoprueba no ha terminado en {LimiteTotal.TotalSeconds:0} segundos"));
        EscribirInforme();
        Environment.Exit(2);
    }

    /// <summary>
    /// Escribe el informe entero, con todos los pasos apuntados hasta ahora. Cada llamada lo rehace: así el archivo
    /// siempre tiene la última versión, con «RESULTADO: MAL» si algo ha fallado después (por ejemplo, al cerrarse o
    /// porque ha saltado el vigilante).
    /// </summary>
    private static void EscribirInforme()
    {
        lock (Cerrojo)
        {
            string? carpeta = _carpeta ?? App.CarpetaAutoprueba;
            if (string.IsNullOrEmpty(carpeta)) return;

            var texto = new StringBuilder();
            texto.AppendLine("Autoprueba de MiOptimizadorWin11 (la ventana)");
            texto.AppendLine("Versión del programa: " + VentanaPrincipalModelo.VersionDelPrograma);
            texto.AppendLine("Windows: " + Environment.OSVersion.VersionString);
            texto.AppendLine("Fecha: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            texto.AppendLine();
            foreach (string paso in Pasos) texto.AppendLine(paso);
            texto.AppendLine();
            texto.AppendLine(FormattableString.Invariant($"Tiempo total: {Reloj.Elapsed.TotalSeconds:0.0} s"));
            texto.AppendLine(_hayErrores || Pasos.Count == 0 ? "RESULTADO: MAL" : "RESULTADO: BIEN");
            try
            {
                File.WriteAllText(Path.Combine(carpeta, NombreDelInforme), texto.ToString(), new UTF8Encoding(true));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Bitacora.Escribir("Autoprueba: no se ha podido escribir el informe: " + error.Message);
            }
        }
    }
}
