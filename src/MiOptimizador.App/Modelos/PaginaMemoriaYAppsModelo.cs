using System.Windows;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Los datos de la página «Memoria y apps»: cómo está repartida la memoria RAM (como en RAMMap), los cuatro botones para
/// vaciarla a mano y las apps que se abren solas al iniciar Windows (la opción M7 de la consola).
/// </summary>
public sealed class PaginaMemoriaYAppsModelo : Observable
{
    /// <summary>Configuración > Aplicaciones > Inicio: ahí se cambian también las apps de la Tienda.</summary>
    private const string EnlaceInicio = "ms-settings:startupapps";

    /// <summary>En el diálogo de «Aplicar cambios» se nombran como mucho estas apps; del resto solo se dice cuántas son.</summary>
    private const int MaximoEnLaPregunta = 10;

    /// <summary>Lo que se lee en el hilo del motor para la lista de apps de inicio, de una vez.</summary>
    private sealed record LecturaDeApps(AppsIntocables Intocables, List<AppLeida> Apps, string? MotivoParaNoCambiar,
        DateTime Medido);

    /// <summary>Una app de inicio con lo que se ha averiguado de ella.</summary>
    private sealed record AppLeida(AppDeInicio App, string? Motivo, string Memoria, long Bytes);

    /// <summary>Un cambio que ha pedido la persona: la app tal como se listó y cómo tiene que quedar.</summary>
    private sealed record CambioPedido(AppDeInicio App, bool Activar, string Nombre);

    // Memoria
    private bool _hayMemoria;
    private bool _leyendoMemoria;
    private bool _falloDeMemoriaAnotado;
    private bool _hayErrorMemoria;
    private string _textoErrorMemoria = "";
    private GridLength _anchoEnUso = new(0, GridUnitType.Star);
    private GridLength _anchoModificada = new(0, GridUnitType.Star);
    private GridLength _anchoEnEspera = new(0, GridUnitType.Star);
    private GridLength _anchoLibre = new(0, GridUnitType.Star);
    private string _textoEnUso = "";
    private string _textoModificada = "";
    private string _textoEnEspera = "";
    private string _textoLibre = "";
    private string _ayudaEnUso = "";
    private string _ayudaModificada = "";
    private string _ayudaEnEspera = "";
    private string _ayudaLibre = "";
    private string _textoTotal = "";
    private string _textoLeido = "";
    private string _textoComprimida = "";
    private string _textoEnEsperaBaja = "";
    private string _descripcionBarra = "";
    private bool _vaciando;
    private string _textoUltimoResultado = "";

    // Apps de inicio
    private Equipo? _equipo;
    private AppsIntocables? _intocables;
    private bool _cargandoApps;
    private bool _repetirCarga;
    private bool _releerIntocables;
    private bool _recargarAlVolver;
    private bool _appsLeidas;
    private IReadOnlyList<MemoriaYAppsFila> _apps = Array.Empty<MemoriaYAppsFila>();
    private bool _hayErrorApps;
    private string _textoErrorApps = "";
    private bool _noSeSabeElAntivirus;
    private string _motivoParaNoCambiar = "";
    private int _cambiosPendientes;
    private string _textoMedido = "";

    public PaginaMemoriaYAppsModelo()
    {
        // «Suave» primero: es lo que menos molesta.
        Acciones = new[]
        {
            new MemoriaYAppsAccion(OrdenMemoria.VaciarEnEsperaBaja, WpfUi.SymbolRegular.LeafOne24, "Vaciar", VaciarAsync, PuedeVaciar),
            new MemoriaYAppsAccion(OrdenMemoria.VaciarEnEspera, WpfUi.SymbolRegular.Broom24, "Vaciar", VaciarAsync, PuedeVaciar),
            new MemoriaYAppsAccion(OrdenMemoria.VolcarModificada, WpfUi.SymbolRegular.Save24, "Guardar", VaciarAsync, PuedeVaciar),
            new MemoriaYAppsAccion(OrdenMemoria.VaciarWorkingSets, WpfUi.SymbolRegular.Apps24, "Vaciar…", VaciarAsync, PuedeVaciar),
        };
        AbrirInicioEnConfiguracion = new ComandoAsync(AbrirConfiguracionAsync);
        Aplicar = new ComandoAsync(AplicarAsync, PuedeAplicar);
        Descartar = new Comando(DescartarCambios, () => CambiosPendientes > 0);
        VolverALeer = new ComandoAsync(() => CargarAppsAsync(releerIntocables: true), () => !CargandoApps);

        // Después de una operación (de esta página o de otra) las apps de inicio pueden haber cambiado.
        // La página se guarda en memoria y se reutiliza, así que este modelo se crea una sola vez.
        Novedades.EquipoCambiado += AlCambiarElEquipo;
    }

    // ───────────────────────────── Página ─────────────────────────────

    /// <summary>Modo simulación (el interruptor de arriba de la ventana): entonces no se cambia nada.</summary>
    public bool Simulacion => Motor.Simulacion;

    /// <summary>
    /// true mientras la página se ve. La pone la página; con ella oculta no se vuelve a leer la lista de apps al momento,
    /// sino al volver a verla.
    /// </summary>
    public bool PaginaVisible { get; set; }

    /// <summary>Lee la memoria y la lista de apps. Nunca termina con error: si algo falla, se explica en la página.</summary>
    public async Task CargarAsync()
    {
        try
        {
            await Task.WhenAll(LeerMemoriaAsync(), CargarAppsAsync(releerIntocables: false));
        }
        catch (Exception error)
        {
            // Las dos ya recogen sus fallos: esto es solo por si acaso, porque la autoprueba espera esta tarea.
            Bitacora.Escribir("Fallo inesperado al abrir la página Memoria y apps: " + error);
        }
    }

    /// <summary>La simulación se ha encendido o apagado arriba en la ventana.</summary>
    public void RefrescarSimulacion()
    {
        Avisar(nameof(Simulacion));
        Comando.Revisar();
    }

    /// <summary>La página se vuelve a ver: si mientras tanto ha cambiado el equipo, se vuelve a leer la lista de apps.</summary>
    public void AlVolverAVerse()
    {
        if (!_recargarAlVolver) return;
        _recargarAlVolver = false;
        _ = CargarAppsAsync(releerIntocables: false);
    }

    private void AlCambiarElEquipo(object? sender, EventArgs e)
    {
        if (PaginaVisible) _ = CargarAppsAsync(releerIntocables: false);
        else _recargarAlVolver = true;
    }

    // ───────────────────────────── Memoria RAM ─────────────────────────────

    /// <summary>El aviso sincero del motor, para enseñarlo junto a los botones.</summary>
    public string TextoAviso => LimpiadorMemoria.Aviso;

    /// <summary>Los cuatro botones para vaciar la memoria a mano, «Suave» el primero.</summary>
    public IReadOnlyList<MemoriaYAppsAccion> Acciones { get; }

    public bool HayMemoria
    {
        get => _hayMemoria;
        private set
        {
            if (Poner(ref _hayMemoria, value)) Avisar(nameof(EsperandoMemoria));
        }
    }

    /// <summary>true hasta la primera lectura (buena o mala).</summary>
    public bool EsperandoMemoria => !HayMemoria && !HayErrorMemoria;

    public bool HayErrorMemoria
    {
        get => _hayErrorMemoria;
        private set
        {
            if (Poner(ref _hayErrorMemoria, value)) Avisar(nameof(EsperandoMemoria));
        }
    }

    public string TextoErrorMemoria { get => _textoErrorMemoria; private set => Poner(ref _textoErrorMemoria, value); }

    /// <summary>Lo que ocupa cada parte en la barra (proporcional a sus MB).</summary>
    public GridLength AnchoEnUso { get => _anchoEnUso; private set => Poner(ref _anchoEnUso, value); }

    public GridLength AnchoModificada { get => _anchoModificada; private set => Poner(ref _anchoModificada, value); }

    public GridLength AnchoEnEspera { get => _anchoEnEspera; private set => Poner(ref _anchoEnEspera, value); }

    public GridLength AnchoLibre { get => _anchoLibre; private set => Poner(ref _anchoLibre, value); }

    /// <summary>Para la leyenda: «9.210 MB · 56 %».</summary>
    public string TextoEnUso { get => _textoEnUso; private set => Poner(ref _textoEnUso, value); }

    public string TextoModificada { get => _textoModificada; private set => Poner(ref _textoModificada, value); }

    public string TextoEnEspera { get => _textoEnEspera; private set => Poner(ref _textoEnEspera, value); }

    public string TextoLibre { get => _textoLibre; private set => Poner(ref _textoLibre, value); }

    /// <summary>Para la ayuda que sale al dejar el ratón encima de cada parte de la barra: «En uso: 9.210 MB · 56 %».</summary>
    public string AyudaEnUso { get => _ayudaEnUso; private set => Poner(ref _ayudaEnUso, value); }

    public string AyudaModificada { get => _ayudaModificada; private set => Poner(ref _ayudaModificada, value); }

    public string AyudaEnEspera { get => _ayudaEnEspera; private set => Poner(ref _ayudaEnEspera, value); }

    public string AyudaLibre { get => _ayudaLibre; private set => Poner(ref _ayudaLibre, value); }

    /// <summary>«16.316 MB en total».</summary>
    public string TextoTotal { get => _textoTotal; private set => Poner(ref _textoTotal, value); }

    /// <summary>«Leída a las 12:03:04».</summary>
    public string TextoLeido { get => _textoLeido; private set => Poner(ref _textoLeido, value); }

    /// <summary>Cuánta hay comprimida, o que la compresión de memoria está apagada.</summary>
    public string TextoComprimida { get => _textoComprimida; private set => Poner(ref _textoComprimida, value); }

    /// <summary>Cuánta memoria en espera es de prioridad baja: la que quita el botón «Suave».</summary>
    public string TextoEnEsperaBaja { get => _textoEnEsperaBaja; private set => Poner(ref _textoEnEsperaBaja, value); }

    /// <summary>La barra entera en palabras, para los lectores de pantalla.</summary>
    public string DescripcionBarra { get => _descripcionBarra; private set => Poner(ref _descripcionBarra, value); }

    /// <summary>true mientras uno de los cuatro botones está trabajando.</summary>
    public bool Vaciando { get => _vaciando; private set => Poner(ref _vaciando, value); }

    /// <summary>Lo que pasó la última vez que se pulsó uno de los botones, con la hora.</summary>
    public string TextoUltimoResultado
    {
        get => _textoUltimoResultado;
        private set
        {
            if (Poner(ref _textoUltimoResultado, value)) Avisar(nameof(HayUltimoResultado));
        }
    }

    public bool HayUltimoResultado => TextoUltimoResultado.Length > 0;

    /// <summary>
    /// Lee cómo está repartida la memoria (solo lee: nunca vacía nada). La página lo llama cada 2 segundos mientras se ve.
    /// Nunca termina con error.
    /// </summary>
    public async Task LeerMemoriaAsync()
    {
        if (_leyendoMemoria) return;
        _leyendoMemoria = true;
        try
        {
            EstadoMemoria estado = await Task.Run(() => LimpiadorMemoria.Leer());
            PonerMemoria(estado);
            HayErrorMemoria = false;
            _falloDeMemoriaAnotado = false;
        }
        catch (Exception error)
        {
            // Se lee cada 2 segundos: el fallo se apunta una vez, no en cada lectura.
            if (!_falloDeMemoriaAnotado) Bitacora.Escribir("No se ha podido leer cómo está la memoria: " + error.Message);
            _falloDeMemoriaAnotado = true;
            TextoErrorMemoria = error.Message;
            HayErrorMemoria = true;
        }
        finally
        {
            _leyendoMemoria = false;
        }
    }

    private void PonerMemoria(EstadoMemoria estado)
    {
        long suma = estado.EnUso + estado.Modificada + estado.EnEspera + estado.Libre;
        double total = Math.Max(Math.Max(suma, estado.Total), 1);

        AnchoEnUso = Ancho(estado.EnUso);
        AnchoModificada = Ancho(estado.Modificada);
        AnchoEnEspera = Ancho(estado.EnEspera);
        AnchoLibre = Ancho(estado.Libre);

        TextoEnUso = Parte(estado.EnUso, total);
        TextoModificada = Parte(estado.Modificada, total);
        TextoEnEspera = Parte(estado.EnEspera, total);
        TextoLibre = Parte(estado.Libre, total);

        AyudaEnUso = "En uso: " + TextoEnUso;
        AyudaModificada = "Modificada: " + TextoModificada;
        AyudaEnEspera = "En espera: " + TextoEnEspera;
        AyudaLibre = "Libre: " + TextoLibre;
        DescripcionBarra = $"Memoria RAM. {AyudaEnUso}. {AyudaModificada}. {AyudaEnEspera}. {AyudaLibre}.";

        TextoTotal = $"{LimpiadorMemoria.Mb(estado.Total)} en total";
        TextoLeido = $"Leída a las {estado.Leido:HH:mm:ss}";
        TextoComprimida = estado.Comprimida < 0
            ? "Compresión de memoria apagada."
            : $"Memoria comprimida: {LimpiadorMemoria.Mb(estado.Comprimida)}. Ya está contada en «En uso»: es lo que Windows " +
              "comprime para que quepa más en la RAM.";
        TextoEnEsperaBaja = $"De la memoria en espera, {LimpiadorMemoria.Mb(estado.EnEsperaBaja)} es la menos importante (la " +
            "que Windows soltaría primero): es lo que quita el botón «Suave».";
        HayMemoria = true;
    }

    /// <summary>Las partes van en proporción a sus MB. Las que están a cero no ocupan nada.</summary>
    private static GridLength Ancho(long bytes) => new(Math.Max(bytes, 0) / 1048576.0, GridUnitType.Star);

    /// <summary>«9.210 MB · 56 %».</summary>
    private static string Parte(long bytes, double total)
    {
        double porcentaje = Math.Max(bytes, 0) * 100.0 / total;
        string cuanto = bytes > 0 && porcentaje < 1 ? "menos del 1 %" : $"{Math.Round(porcentaje):0} %";
        return $"{LimpiadorMemoria.Mb(Math.Max(bytes, 0))} · {cuanto}";
    }

    private bool PuedeVaciar() => !Vaciando;

    /// <summary>
    /// Vacía una lista de la memoria una vez, cuando la persona pulsa el botón. No cambia ningún ajuste de Windows. En
    /// simulación el motor no toca nada y lo dice.
    /// </summary>
    private async Task VaciarAsync(MemoriaYAppsAccion accion)
    {
        if (Vaciando) return;
        bool simulacion = Motor.Simulacion;
        Vaciando = true;
        Comando.Revisar();
        try
        {
            // En simulación no se toca la memoria, así que no hay tirones de los que avisar.
            if (accion.PideConfirmacion && !simulacion)
            {
                bool si = await ServiciosUi.PreguntarAsync(
                    "¿Vacío la memoria de todos los programas?",
                    accion.Explicacion + "\n\nNo se cierra ningún programa ni se pierde nada: las apps abiertas pueden tardar " +
                    "un momento en responder mientras recuperan sus datos.",
                    "Vaciar",
                    "Cancelar");
                if (!si) return;
            }

            accion.EnMarcha = true;
            ResultadoMemoria resultado = await Task.Run(() => LimpiadorMemoria.Ejecutar(accion.Orden));
            TextoUltimoResultado = $"Último resultado ({DateTime.Now:HH:mm}): {resultado.Mensaje}";
            if (resultado.Hecho)
            {
                ServiciosUi.Avisar(accion.Titulo, resultado.Mensaje, WpfUi.ControlAppearance.Success,
                    WpfUi.SymbolRegular.CheckmarkCircle24);
            }
            else if (simulacion)
            {
                ServiciosUi.Avisar("Simulación", resultado.Mensaje, WpfUi.ControlAppearance.Info, WpfUi.SymbolRegular.Info24);
            }
            else
            {
                ServiciosUi.Avisar("No se ha podido hacer", resultado.Mensaje, WpfUi.ControlAppearance.Danger,
                    WpfUi.SymbolRegular.ErrorCircle24);
            }

            if (resultado.Despues is { } despues)
            {
                PonerMemoria(despues);
                HayErrorMemoria = false;
            }
            else
            {
                await LeerMemoriaAsync();
            }
        }
        catch (Exception error)
        {
            // El motor ya recoge sus fallos: esto es solo por si acaso.
            Bitacora.Escribir($"Fallo inesperado al vaciar la memoria ({accion.Titulo}): {error}");
            ServiciosUi.Avisar("No se ha podido hacer", error.Message, WpfUi.ControlAppearance.Danger,
                WpfUi.SymbolRegular.ErrorCircle24);
        }
        finally
        {
            accion.EnMarcha = false;
            Vaciando = false;
            Comando.Revisar();
        }
    }

    // ───────────────────────────── Apps de inicio (M7) ─────────────────────────────

    /// <summary>Las apps que se abren solas: primero las que se abren, después por nombre (el orden del motor).</summary>
    public IReadOnlyList<MemoriaYAppsFila> Apps
    {
        get => _apps;
        private set
        {
            if (!Poner(ref _apps, value)) return;
            Avisar(nameof(HayApps));
            Avisar(nameof(SinApps));
        }
    }

    public bool HayApps => _apps.Count > 0;

    /// <summary>Ya se ha leído la lista y no hay ninguna app.</summary>
    public bool SinApps => _appsLeidas && _apps.Count == 0;

    /// <summary>true mientras se lee la lista (al abrir la página, con «Volver a leer» o después de una operación).</summary>
    public bool CargandoApps { get => _cargandoApps; private set => Poner(ref _cargandoApps, value); }

    public bool HayErrorApps { get => _hayErrorApps; private set => Poner(ref _hayErrorApps, value); }

    public string TextoErrorApps { get => _textoErrorApps; private set => Poner(ref _textoErrorApps, value); }

    /// <summary>
    /// Windows no ha dicho cuál es el antivirus: entonces el motor no deja apagar ninguna app, por si fuera esa.
    /// </summary>
    public bool NoSeSabeElAntivirus { get => _noSeSabeElAntivirus; private set => Poner(ref _noSeSabeElAntivirus, value); }

    /// <summary>Por qué no se puede cambiar nada en este equipo (no es Windows 11, no hay carpeta de datos…), o vacío.</summary>
    public string MotivoParaNoCambiar
    {
        get => _motivoParaNoCambiar;
        private set
        {
            if (!Poner(ref _motivoParaNoCambiar, value)) return;
            Avisar(nameof(HayMotivoParaNoCambiar));
            Avisar(nameof(TextoMotivoParaNoCambiar));
        }
    }

    public bool HayMotivoParaNoCambiar => MotivoParaNoCambiar.Length > 0;

    /// <summary>El motivo, con lo que sí se puede hacer.</summary>
    public string TextoMotivoParaNoCambiar =>
        MotivoParaNoCambiar + " Puedes ver la lista y usar la simulación para saber qué pasaría.";

    /// <summary>Cuántos interruptores no están como la app en Windows.</summary>
    public int CambiosPendientes
    {
        get => _cambiosPendientes;
        private set
        {
            if (!Poner(ref _cambiosPendientes, value)) return;
            Avisar(nameof(TextoAplicar));
            Avisar(nameof(TextoPendientes));
        }
    }

    /// <summary>«Aplicar cambios (2)»: el número es cuántos cambios hay pendientes.</summary>
    public string TextoAplicar => $"Aplicar cambios ({CambiosPendientes})";

    public string TextoPendientes => CambiosPendientes switch
    {
        0 => "Mueve los interruptores y pulsa «Aplicar cambios». Hasta entonces no se cambia nada.",
        1 => "1 cambio sin aplicar. Todavía no se ha cambiado nada.",
        _ => $"{CambiosPendientes} cambios sin aplicar. Todavía no se ha cambiado nada.",
    };

    /// <summary>Cuándo se midió la RAM de cada app.</summary>
    public string TextoMedido { get => _textoMedido; private set => Poner(ref _textoMedido, value); }

    /// <summary>Aplica los interruptores que se han movido, en la ventana de operación (como la opción M7 de la consola).</summary>
    public ComandoAsync Aplicar { get; }

    /// <summary>Deja todos los interruptores como están las apps en Windows.</summary>
    public Comando Descartar { get; }

    /// <summary>Vuelve a leer la lista, la RAM de cada app y cuál es el antivirus.</summary>
    public ComandoAsync VolverALeer { get; }

    /// <summary>Abre Configuración > Aplicaciones > Inicio, como la persona que usa el equipo.</summary>
    public ComandoAsync AbrirInicioEnConfiguracion { get; }

    private bool PuedeAplicar() =>
        CambiosPendientes > 0
        && !CargandoApps
        && _intocables is not null
        && (MotivoParaNoCambiar.Length == 0 || Motor.Simulacion)
        && !MotorUi.Ocupado
        && !VentanaOperacion.HayUnaEnMarcha;

    /// <summary>
    /// Lee la lista de apps. Si ya se estaba leyendo, se vuelve a leer al terminar, para no enseñar datos viejos. Nunca
    /// termina con error.
    /// </summary>
    private async Task CargarAppsAsync(bool releerIntocables)
    {
        if (CargandoApps)
        {
            _repetirCarga = true;
            _releerIntocables |= releerIntocables;
            return;
        }

        CargandoApps = true;
        _releerIntocables = releerIntocables;
        Comando.Revisar();
        try
        {
            do
            {
                _repetirCarga = false;
                bool releer = _releerIntocables;
                _releerIntocables = false;
                await LeerAppsUnaVezAsync(releer);
            }
            while (_repetirCarga);
        }
        finally
        {
            CargandoApps = false;
            Comando.Revisar();
        }
    }

    private async Task LeerAppsUnaVezAsync(bool releerIntocables)
    {
        try
        {
            Equipo? equipo = await ObtenerEquipoAsync();
            AppsIntocables? conocidas = releerIntocables ? null : _intocables;
            LecturaDeApps lectura = await MotorUi.EnColaAsync(() => LeerApps(conocidas, equipo));
            if (equipo is not null) _equipo = equipo;
            _intocables = lectura.Intocables;
            HayErrorApps = false;
            MostrarApps(lectura);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("No se han podido leer las apps de inicio: " + error);
            TextoErrorApps = error.Message;
            HayErrorApps = true;
        }
    }

    /// <summary>El equipo, leído una sola vez para todas las páginas. null si no se ha podido leer.</summary>
    private static async Task<Equipo?> ObtenerEquipoAsync()
    {
        try
        {
            return await DatosDelEquipo.ObtenerAsync();
        }
        catch (Exception error)
        {
            Bitacora.Escribir("La página Memoria y apps no ha podido leer el equipo: " + error.Message);
            return null;
        }
    }

    /// <summary>
    /// En el hilo del motor: la misma lista que la opción M7 (Arranque.Listar), cuáles no se tocan (AppsIntocables) y la RAM
    /// de cada una con todo lo que abre (Procesos.Agrupar y Modulo7Inicio.Memoria). Solo lee.
    /// </summary>
    private static LecturaDeApps LeerApps(AppsIntocables? conocidas, Equipo? equipo)
    {
        // Saber cuál es el antivirus tarda unos segundos (pregunta a Windows con PowerShell): se lee una vez y se guarda.
        AppsIntocables intocables = conocidas ?? AppsIntocables.Leer();
        List<AppDeInicio> apps = Arranque.Listar();
        List<GrupoApp> abiertas = Procesos.Agrupar();
        var leidas = new List<AppLeida>(apps.Count);
        foreach (AppDeInicio app in apps)
        {
            long bytes = Procesos.DeUnaApp(app.Ejecutable, abiertas).Sum(grupo => grupo.Bytes);
            leidas.Add(new AppLeida(app, intocables.Motivo(app), Modulo7Inicio.Memoria(app, abiertas), bytes));
        }
        string? motivo = equipo is null ? null : Motor.MotivoParaNoCambiar(equipo);
        return new LecturaDeApps(intocables, leidas, motivo, DateTime.Now);
    }

    private void MostrarApps(LecturaDeApps lectura)
    {
        // Lo que la persona ya había movido y aún no se ha aplicado se conserva, si sigue siendo un cambio.
        var deseadas = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (MemoriaYAppsFila fila in _apps)
        {
            if (fila.Cambiada && fila.Clave.Length > 0) deseadas[fila.Clave] = fila.Activada;
        }

        long maximo = lectura.Apps.Count == 0 ? 0 : lectura.Apps.Max(app => app.Bytes);
        var filas = new List<MemoriaYAppsFila>(lectura.Apps.Count);
        foreach (AppLeida leida in lectura.Apps)
        {
            string clave = MemoriaYAppsFila.ClaveDe(leida.App);
            bool? deseada = clave.Length > 0 && deseadas.TryGetValue(clave, out bool quiere) ? quiere : null;
            filas.Add(new MemoriaYAppsFila(leida.App, leida.Motivo, leida.Memoria, leida.Bytes, maximo, deseada,
                AbrirInicioEnConfiguracion, RecontarCambios));
        }

        _appsLeidas = true;
        Apps = filas;
        Avisar(nameof(SinApps));
        NoSeSabeElAntivirus = !lectura.Intocables.SeSabeElAntivirus;
        MotivoParaNoCambiar = lectura.MotivoParaNoCambiar ?? "";
        TextoMedido = $"La RAM de cada app se ha medido a las {lectura.Medido:HH:mm}, contando lo que abre por su cuenta " +
            "(por ejemplo, WebView2). La barra la compara con la app que más usa. Para medir otra vez, pulsa «Volver a leer».";
        RecontarCambios();
    }

    private void RecontarCambios()
    {
        CambiosPendientes = _apps.Count(fila => fila.Cambiada);
        Comando.Revisar();
    }

    private void DescartarCambios()
    {
        foreach (MemoriaYAppsFila fila in _apps) fila.Descartar();
        RecontarCambios();
    }

    /// <summary>
    /// «Aplicar cambios (N)»: pregunta una vez con la lista de lo que va a cambiar y lo hace en la ventana de operación,
    /// con el respaldo y el punto de restauración del motor. Al cerrarse, la lista se vuelve a leer sola (Novedades).
    /// </summary>
    private async Task AplicarAsync()
    {
        try
        {
            List<MemoriaYAppsFila> cambiadas = _apps.Where(fila => fila.Cambiada).ToList();
            AppsIntocables? intocables = _intocables;
            if (cambiadas.Count == 0 || intocables is null || VentanaPrincipal.Actual is not { } principal) return;

            Equipo? equipo = _equipo ?? await ObtenerEquipoAsync();
            if (equipo is null)
            {
                ServiciosUi.Avisar("No se ha podido leer tu equipo",
                    "Sin esos datos no se cambia nada. Prueba otra vez dentro de un momento.",
                    WpfUi.ControlAppearance.Danger, WpfUi.SymbolRegular.ErrorCircle24);
                return;
            }
            _equipo = equipo;

            bool simulacion = Motor.Simulacion;
            bool si = await ServiciosUi.PreguntarAsync(
                simulacion ? "¿Simulo estos cambios?" : "¿Aplico estos cambios?",
                TextoDeLaPregunta(cambiadas, simulacion),
                simulacion ? "Simular" : "Aplicar",
                "Cancelar");
            if (!si) return;

            List<CambioPedido> pedidos = cambiadas
                .Select(fila => new CambioPedido(fila.App, fila.Activada, fila.Nombre))
                .ToList();
            await VentanaOperacion.MostrarAsync(principal, "APPS DE INICIO (M7)",
                () => CambiarEnElMotor(pedidos, intocables, equipo));
        }
        catch (Exception error)
        {
            Bitacora.Escribir("No se ha podido hacer la operación de apps de inicio: " + error);
            ServiciosUi.Avisar("No se ha podido hacer", error.Message, WpfUi.ControlAppearance.Danger,
                WpfUi.SymbolRegular.ErrorCircle24);
        }
    }

    private static string TextoDeLaPregunta(List<MemoriaYAppsFila> cambiadas, bool simulacion)
    {
        IEnumerable<string> lineas = cambiadas
            .Take(MaximoEnLaPregunta)
            .Select(fila => fila.Activada
                ? $"• {fila.Nombre}: se abrirá sola al iniciar Windows."
                : $"• {fila.Nombre}: dejará de abrirse sola.");
        string lista = string.Join("\n", lineas);
        int resto = cambiadas.Count - MaximoEnLaPregunta;
        if (resto > 0) lista += resto == 1 ? "\n• Y 1 app más." : $"\n• Y {resto} apps más.";

        string final = simulacion
            ? "Modo simulación: no se cambiará nada en tu equipo, solo verás lo que se habría hecho."
            : "No se desinstala ni se borra nada. Antes de cambiar nada se guarda una copia de cómo estaba, para poder " +
              "deshacerlo, y la primera vez se crea además un punto de restauración de Windows (una copia del sistema para " +
              "poder volver atrás).";
        return lista + "\n\n" + final;
    }

    /// <summary>
    /// En el hilo del motor, dentro de la ventana de operación: <see cref="Modulo7Inicio.Cambiar"/> para cada app, como
    /// el número de una app en el menú de la opción M7. La lista se vuelve a leer justo antes, por si alguna app ha cambiado
    /// por otro lado mientras tanto (Cambiar da la vuelta a como está ahora).
    /// </summary>
    private static Resultado CambiarEnElMotor(List<CambioPedido> pedidos, AppsIntocables intocables, Equipo equipo)
    {
        List<AppDeInicio> ahora = Arranque.Listar();
        List<GrupoApp> abiertas = Procesos.Agrupar();
        int hechas = 0;
        bool conAvisos = false;

        for (int i = 0; i < pedidos.Count; i++)
        {
            CambioPedido pedido = pedidos[i];
            Consola.Seccion(pedido.Activar
                ? $"Que {pedido.Nombre} se abra al encender"
                : $"Que {pedido.Nombre} no se abra al encender");

            AppDeInicio? app = ahora.Find(otra => otra.Sitio is not null && otra.Sitio == pedido.App.Sitio
                && string.Equals(otra.Entrada, pedido.App.Entrada, StringComparison.OrdinalIgnoreCase));
            if (app is null)
            {
                Consola.Aviso($"{pedido.Nombre} ya no está en la lista de apps de inicio: no se toca.");
                conAvisos = true;
                continue;
            }
            if (app.Habilitada == pedido.Activar)
            {
                Consola.Bien($"{pedido.Nombre} ya estaba así: no hace falta cambiarla.");
                hechas++;
                continue;
            }

            // La misma regla que usa Cambiar, solo para saber si un «no se ha hecho» es de esta app o de todas.
            bool protegida = (!pedido.Activar || app.Sitio is null) && intocables.Motivo(app) is not null;
            Resultado resultado = Modulo7Inicio.Cambiar(app, abiertas, intocables, equipo);
            if (resultado == Resultado.NoSeHaHecho && protegida)
            {
                conAvisos = true; // Cambiar ya ha explicado por qué no se toca.
                continue;
            }
            if (resultado == Resultado.NoSeHaHecho)
            {
                // Lo que para una app (sin punto de restauración, sin respaldo, no es Windows 11) pararía también las demás.
                List<string> sinTocar = pedidos.Skip(i + 1).Select(otro => otro.Nombre).ToList();
                if (sinTocar.Count > 0) Consola.Aviso("Por eso no se ha tocado ninguna de las demás: " + string.Join(", ", sinTocar) + ".");
                return hechas == 0 && !conAvisos ? Resultado.NoSeHaHecho : Resultado.ConAvisos;
            }
            if (resultado != Resultado.Correcto) conAvisos = true;
            hechas++;
        }
        return conAvisos ? Resultado.ConAvisos : Resultado.Correcto;
    }

    private static async Task AbrirConfiguracionAsync()
    {
        try
        {
            // Se abre como la persona que usa el equipo, no como administrador.
            await Task.Run(() => Plataforma.Herramientas.Abrir(EnlaceInicio));
        }
        catch (Exception error)
        {
            Bitacora.Escribir("No se ha podido abrir Configuración > Aplicaciones > Inicio: " + error.Message);
            ServiciosUi.Avisar("No se ha podido abrir Configuración", "Ábrela tú: Configuración > Aplicaciones > Inicio.",
                WpfUi.ControlAppearance.Caution, WpfUi.SymbolRegular.Warning24);
        }
    }
}
