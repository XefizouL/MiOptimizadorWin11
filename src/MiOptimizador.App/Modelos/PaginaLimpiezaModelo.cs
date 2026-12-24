using System.ComponentModel;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Los datos de la página Limpieza (la opción L de la consola): cuánto se puede liberar con cada limpieza y la casilla de
/// cada una. La página solo mide: lo que se borra pasa siempre por la ventana de operación, con su vista previa.
/// </summary>
public sealed class PaginaLimpiezaModelo : Observable
{
    /// <summary>El nombre de la operación en la ventana y en el registro de actividad.</summary>
    private const string TituloOperacion = "LIMPIEZA";

    /// <summary>La autoprueba espera 90 segundos por página: la carga termina antes, aunque la medida siga.</summary>
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(75);

    private readonly List<LimpiarTarjeta> _rapidas;
    private Equipo? _equipo;
    private bool _midiendo;
    private bool _repetir;
    private bool _visible;
    private bool _medirAlVolver;
    private int _elegidas;
    private string _textoBotonLimpiar = "";
    private string _textoSeleccion = "";
    private string _textoMedido = "";
    private bool _noEsWindows11;
    private bool _hayError;
    private string _textoError = "";

    public PaginaLimpiezaModelo()
    {
        _rapidas =
        [
            new LimpiarTarjeta(
                LimpiarTipo.Temporales,
                "Archivos temporales",
                "Lo que dejan los programas y las instalaciones en las carpetas temporales. Solo lo que tiene más de 24 horas y no está en uso.",
                "Espacio en el disco.",
                "Nada que estés usando, pero se borra para siempre: no va a la papelera. Cierra antes los programas y las instalaciones que tengas abiertos.",
                WpfUi.SymbolRegular.DocumentDismiss24,
                marcadaDeEntrada: true,
                Recalcular),
            new LimpiarTarjeta(
                LimpiarTipo.WindowsUpdate,
                "Descargas de Windows Update",
                "Los archivos con los que se instalaron las actualizaciones. Solo lo que tiene más de 24 horas.",
                "Espacio en el disco. Las actualizaciones ya instaladas siguen igual.",
                "Si hay alguna actualización descargada y sin instalar, Windows la volverá a descargar. Para borrar hay que parar Windows Update un momento; después se deja como estaba. Si hay una actualización a medio instalar, no se borra nada.",
                WpfUi.SymbolRegular.ArrowDownload24,
                marcadaDeEntrada: false,
                Recalcular),
            new LimpiarTarjeta(
                LimpiarTipo.Distribucion,
                "Caché de Optimización de distribución",
                "Trozos de actualizaciones y de apps de la Tienda que Windows guarda (una caché) para compartirlos con otros equipos. En inglés se llama «Delivery Optimization».",
                "Espacio en el disco.",
                "Si Windows vuelve a necesitar esos trozos, los descarga otra vez. Mientras tanto, tu equipo tendrá menos que compartir con otros.",
                WpfUi.SymbolRegular.Share24,
                marcadaDeEntrada: false,
                Recalcular),
            new LimpiarTarjeta(
                LimpiarTipo.Sombreadores,
                "Caché de sombreadores de DirectX",
                "Los gráficos que los juegos ya han preparado (los «sombreadores» o «shaders»). Windows los guarda para no tener que prepararlos cada vez.",
                "Espacio en el disco. Puede arreglar fallos gráficos que aparecen después de cambiar el controlador de la tarjeta gráfica (el programa que la hace funcionar).",
                "La primera vez que abras cada juego puede ir a tirones mientras vuelve a preparar sus gráficos. Cierra antes los juegos. Si no tienes problemas gráficos, mejor no la marques.",
                WpfUi.SymbolRegular.Games24,
                marcadaDeEntrada: false,
                Recalcular),
        ];

        Componentes = new LimpiarTarjeta(
            LimpiarTipo.Componentes,
            "Versiones antiguas de las piezas de Windows",
            "Windows guarda la versión anterior de lo que actualiza. DISM, la herramienta de mantenimiento de Windows, puede borrar las que ya no hacen falta.",
            "Espacio en el disco, aunque solo se libera una parte de lo que ocupan. Windows hace esta misma limpieza por su cuenta, más despacio.",
            "Quizá no puedas desinstalar las actualizaciones que ya tienes puestas. Puede tardar desde un minuto hasta más de media hora y no se puede parar a medias: no apagues el equipo mientras tanto.",
            WpfUi.SymbolRegular.WindowWrench24,
            marcadaDeEntrada: false,
            Recalcular);
        Componentes.Analizar = new ComandoAsync(AnalizarAsync, () => !Componentes.Midiendo);

        LimpiarSeleccion = new ComandoAsync(LimpiarAsync, PuedeLimpiar);
        VolverAMedir = new ComandoAsync(MedirAsync, () => !_midiendo);
        AbrirAlmacenamiento = new ComandoAsync(AbrirAlmacenamientoAsync);
        TextoProblemaCarpeta = App.ProblemaCarpeta ?? "";

        Novedades.EquipoCambiado += AlCambiarElEquipo;
        if (VentanaPrincipal.Actual is { } principal) principal.Modelo.PropertyChanged += AlCambiarLaVentana;
        Recalcular();
    }

    /// <summary>Las cuatro limpiezas rápidas, que se miden al abrir la página.</summary>
    public IReadOnlyList<LimpiarTarjeta> Tarjetas => _rapidas;

    /// <summary>La limpieza de DISM, que solo se analiza si se pide.</summary>
    public LimpiarTarjeta Componentes { get; }

    /// <summary>Abre la ventana de operación con lo marcado: vista previa y, solo si se confirma allí, la limpieza.</summary>
    public ComandoAsync LimpiarSeleccion { get; }

    public ComandoAsync VolverAMedir { get; }

    /// <summary>Abre Almacenamiento en la Configuración de Windows, como la persona que usa el equipo.</summary>
    public ComandoAsync AbrirAlmacenamiento { get; }

    /// <summary>Por ejemplo, «Limpiar selección (2) (L)»: L es la letra de esta opción en la consola.</summary>
    public string TextoBotonLimpiar { get => _textoBotonLimpiar; private set => Poner(ref _textoBotonLimpiar, value); }

    /// <summary>Por ejemplo, «Has marcado 2 limpiezas: hasta 459 MB.».</summary>
    public string TextoSeleccion { get => _textoSeleccion; private set => Poner(ref _textoSeleccion, value); }

    /// <summary>Si se está midiendo, o a qué hora se midió.</summary>
    public string TextoMedido { get => _textoMedido; private set => Poner(ref _textoMedido, value); }

    /// <summary>Con la simulación encendida se ve lo que se borraría, pero no se borra nada.</summary>
    public bool Simulacion => Motor.Simulacion;

    /// <summary>En Windows 10 o en Windows Server se puede mirar y simular, pero no se borra nada.</summary>
    public bool NoEsWindows11 { get => _noEsWindows11; private set => Poner(ref _noEsWindows11, value); }

    public bool HayError { get => _hayError; private set => Poner(ref _hayError, value); }

    public string TextoError { get => _textoError; private set => Poner(ref _textoError, value); }

    /// <summary>La carpeta de datos no se puede usar: sin ella no hay respaldo, así que no se borra nada.</summary>
    public bool HayProblemaCarpeta => TextoProblemaCarpeta.Length > 0;

    public string TextoProblemaCarpeta { get; }

    /// <summary>
    /// La primera medida. Nunca termina con error, y como mucho espera 75 segundos: si Windows tarda más, la medida sigue
    /// y las tarjetas se van rellenando solas.
    /// </summary>
    public async Task CargarAsync()
    {
        try
        {
            await Task.WhenAny(MedirAsync(), Task.Delay(EsperaMaxima));
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Limpieza: no se ha podido empezar a medir: " + error);
        }
    }

    /// <summary>La página se ve otra vez (las páginas se guardan al cambiar de sección).</summary>
    internal void AlMostrarse()
    {
        _visible = true;
        Avisar(nameof(Simulacion));
        if (!_medirAlVolver) return;
        _medirAlVolver = false;
        _ = MedirAsync();
    }

    /// <summary>La página ha dejado de verse.</summary>
    internal void AlOcultarse() => _visible = false;

    /// <summary>
    /// Mide las cuatro limpiezas rápidas, una a una, cada una en su turno del motor. Si se pide otra medida mientras tanto,
    /// se repite al terminar. Nunca termina con error.
    /// </summary>
    private async Task MedirAsync()
    {
        if (_midiendo)
        {
            _repetir = true;
            return;
        }
        _midiendo = true;
        _medirAlVolver = false;
        Comando.Revisar();
        try
        {
            do
            {
                _repetir = false;
                await UnaMedidaAsync();
            }
            while (_repetir);
        }
        catch (Exception error)
        {
            // No debería pasar: cada limpieza ya explica sus fallos en su tarjeta.
            Bitacora.Escribir("Limpieza: error inesperado al medir: " + error);
            TextoMedido = "No se ha podido terminar de medir. Prueba con «Volver a medir».";
            foreach (LimpiarTarjeta tarjeta in _rapidas.Where(tarjeta => tarjeta.Midiendo))
            {
                tarjeta.Mostrar(new LimpiarMedida([], null, "No se ha podido medir."));
            }
        }
        finally
        {
            _midiendo = false;
            Recalcular();
        }
    }

    private async Task UnaMedidaAsync()
    {
        TextoMedido = "Midiendo cuánto ocupa cada cosa…";
        foreach (LimpiarTarjeta tarjeta in _rapidas) tarjeta.EmpezarAMedir();
        Recalcular();

        Equipo? equipo = await LeerEquipoAsync();
        foreach (LimpiarTarjeta tarjeta in _rapidas)
        {
            LimpiarTipo tipo = tarjeta.Tipo;
            LimpiarMedida medida;
            try
            {
                medida = await MotorUi.EnColaAsync(() => LimpiarAcciones.Medir(tipo, equipo));
            }
            catch (Exception error)
            {
                Bitacora.Escribir($"Limpieza: no se ha podido medir «{tipo}»: {error}");
                medida = new LimpiarMedida([], null, LimpiarAcciones.Explicar(error));
            }
            tarjeta.Mostrar(medida);
            Recalcular();
        }
        TextoMedido = $"Medido a las {DateTime.Now:HH:mm}.";
    }

    /// <summary>El equipo leído al abrir el programa (la misma lectura para todas las páginas).</summary>
    private async Task<Equipo?> LeerEquipoAsync()
    {
        try
        {
            Equipo equipo = await DatosDelEquipo.ObtenerAsync();
            _equipo = equipo;
            NoEsWindows11 = !equipo.EsWindows11;
            HayError = false;
            return equipo;
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Limpieza: no se han podido leer los datos del equipo: " + error);
            TextoError = LimpiarAcciones.Explicar(error);
            HayError = true;
            return _equipo; // La lectura anterior, si la había.
        }
    }

    /// <summary>El análisis de DISM, solo cuando se pide: puede tardar varios minutos. No cambia nada.</summary>
    private async Task AnalizarAsync()
    {
        try
        {
            Componentes.EmpezarAMedir();
            Recalcular();
            LimpiarMedida medida;
            try
            {
                medida = await MotorUi.EnColaAsync(() => LimpiarAcciones.Medir(LimpiarTipo.Componentes, null));
            }
            catch (Exception error)
            {
                Bitacora.Escribir("Limpieza: no se ha podido analizar con DISM: " + error);
                medida = new LimpiarMedida([], null, LimpiarAcciones.Explicar(error));
            }
            Componentes.Mostrar(medida);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Limpieza: error inesperado al analizar con DISM: " + error);
            ServiciosUi.Avisar("No se ha podido analizar", LimpiarAcciones.Explicar(error),
                WpfUi.ControlAppearance.Caution, WpfUi.SymbolRegular.Warning24);
        }
        finally
        {
            Recalcular();
        }
    }

    private bool PuedeLimpiar() =>
        _equipo is not null && _elegidas > 0 && !_midiendo && !Componentes.Midiendo && !MotorUi.Ocupado;

    /// <summary>
    /// La opción L de la consola con lo marcado. La ventana de operación lo vuelve a leer, enseña la vista previa y solo
    /// borra si la persona lo confirma allí (en simulación, solo cuenta lo que haría).
    /// </summary>
    private async Task LimpiarAsync()
    {
        try
        {
            if (_equipo is not { } equipo || VentanaPrincipal.Actual is not { } principal) return;
            List<LimpiarTipo> elegidas = TodasLasTarjetas().Where(t => t.ElegidaDeVerdad).Select(t => t.Tipo).ToList();
            if (elegidas.Count == 0) return;
            IReadOnlyList<string>? analisis = elegidas.Contains(LimpiarTipo.Componentes) ? Componentes.Analisis : null;
            bool simulacion = Motor.Simulacion;

            Resultado? resultado = await VentanaOperacion.MostrarPlanAsync(
                principal,
                TituloOperacion,
                () => Motor.Preparar(TituloOperacion, [], LimpiarAcciones.Crear(elegidas, equipo, analisis), equipo),
                yaElegido: true);

            // Si DISM ha podido limpiar, lo analizado antes ya no vale. Las demás se vuelven a medir solas al cerrarse la
            // ventana de operación (Novedades.EquipoCambiado).
            if (analisis is not null && !simulacion && !Motor.Simulacion
                && resultado is (Resultado.Correcto or Resultado.ConAvisos))
            {
                Componentes.Olvidar("Lo analizado antes ya no vale. Pulsa «Analizar» para ver si queda algo.");
            }
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Limpieza: no se ha podido abrir la operación: " + error);
            ServiciosUi.Avisar("No se ha podido limpiar", LimpiarAcciones.Explicar(error),
                WpfUi.ControlAppearance.Danger, WpfUi.SymbolRegular.ErrorCircle24);
        }
        finally
        {
            Recalcular();
        }
    }

    /// <summary>Lo único que no pasa por el motor: abrir una página de la Configuración, que no cambia nada.</summary>
    private static async Task AbrirAlmacenamientoAsync()
    {
        try
        {
            await Task.Run(() => Plataforma.Herramientas.Abrir("ms-settings:storagesense"));
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Limpieza: no se ha podido abrir Almacenamiento: " + error);
            ServiciosUi.Avisar("No se ha podido abrir Almacenamiento", LimpiarAcciones.Explicar(error),
                WpfUi.ControlAppearance.Caution, WpfUi.SymbolRegular.Warning24);
        }
    }

    /// <summary>Después de una operación, lo de la página puede haber cambiado. Si no se está viendo, se mide al volver.</summary>
    private void AlCambiarElEquipo(object? remitente, EventArgs e)
    {
        if (_visible) _ = MedirAsync();
        else _medirAlVolver = true;
    }

    /// <summary>El interruptor de simulación está en la ventana principal: su nota de aquí cambia con él.</summary>
    private void AlCambiarLaVentana(object? remitente, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(VentanaPrincipalModelo.Simulacion) or null or "") Avisar(nameof(Simulacion));
    }

    private IEnumerable<LimpiarTarjeta> TodasLasTarjetas() => _rapidas.Append(Componentes);

    /// <summary>Cuenta lo marcado y prepara los textos del botón y del resumen.</summary>
    private void Recalcular()
    {
        List<LimpiarTarjeta> elegidas = TodasLasTarjetas().Where(t => t.ElegidaDeVerdad).ToList();
        _elegidas = elegidas.Count;
        TextoBotonLimpiar = $"Limpiar selección ({elegidas.Count}) (L)";
        TextoSeleccion = Resumir(elegidas);
        Comando.Revisar();
    }

    private static string Resumir(List<LimpiarTarjeta> elegidas)
    {
        if (elegidas.Count == 0) return "Marca las limpiezas que quieras hacer.";
        string cuantas = elegidas.Count == 1 ? "Has marcado 1 limpieza" : $"Has marcado {elegidas.Count} limpiezas";

        var partes = new List<string>();
        long? bytes = null;
        foreach (LimpiarTarjeta tarjeta in elegidas)
        {
            if (tarjeta.Bytes is long medidos) bytes = (bytes ?? 0) + medidos;
        }
        if (bytes is long total) partes.Add(total < 1024 * 1024 ? "menos de 1 MB" : "hasta " + LimpiarAcciones.Tamano(total));
        if (elegidas.Exists(tarjeta => tarjeta.EsDeComponentes))
        {
            partes.Add(partes.Count == 0 ? "lo que libere DISM" : "más lo que libere DISM");
        }
        return partes.Count == 0 ? cuantas + "." : $"{cuantas}: {string.Join(", ", partes)}.";
    }
}
