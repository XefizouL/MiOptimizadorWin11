using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Los datos de «Medir y revisar»: antes y después (opción C), si algo ha vuelto a cambiar (U), el historial para deshacer
/// un ajuste (H) y revertir todo (R). Aquí solo se lee: los cambios van siempre por la ventana de operación.
/// </summary>
public sealed class PaginaMedirYRevisarModelo : Observable
{
    // Los títulos de la ventana de operación, los mismos que pide el diseño.
    private const string TituloVolverAPoner = "VOLVER A PONER LO QUE HA CAMBIADO";
    private const string TituloRevertirTodo = "REVERTIR TODO";
    private const string PrefijoDeshacer = "DESHACER: ";

    /// <summary>Así empiezan los grupos de las apps de inicio (Catalogo.Conocidos).</summary>
    private const string PrefijoAppDeInicio = "App de inicio: ";

    private const string SinDato = "—";

    /// <summary>En la pregunta de «Revertir todo» solo caben unas pocas; las demás están en el historial.</summary>
    private const int MaximoSinVueltaAtrasEnPregunta = 5;

    /// <summary>Hasta cuántos ajustes cambiados se enseñan ya abiertos.</summary>
    private const int MaximoPerdidosAbiertos = 3;

    private const string AvisoSimulacionEnPregunta =
        "La simulación está encendida: no se cambiará nada.";

    private static readonly NumberFormatInfo Numeros = FormatoEspanol();

    /// <summary>Lo que se sabe de cada dato de la medición para decir si ha ido a mejor o a peor.</summary>
    /// <param name="Empieza">Cómo empieza su nombre en el motor (FilaMedicion.Nombre).</param>
    /// <param name="MenosEsMejor">true si bajar es mejor; false si subir es mejor; null si no se puede decir.</param>
    /// <param name="Umbral">Por debajo de esta diferencia se dice «Parecido»: puede ser casualidad.</param>
    private sealed record DatoMedido(string Empieza, string Explicacion, WpfUi.SymbolRegular Icono, bool? MenosEsMejor,
        double Umbral, bool EsArranque);

    private static readonly DatoMedido[] DatosMedidos =
    [
        new("RAM", "Memoria que usan los programas abiertos", WpfUi.SymbolRegular.Ram20, true, 100, false),
        new("Procesos", "Programas y partes de Windows en marcha", WpfUi.SymbolRegular.AppsList20, true, 3, false),
        new("Libre en el disco", "Espacio libre donde está Windows", WpfUi.SymbolRegular.Storage20, false, 0.5, false),
        new("Último arranque", "Lo que tardó Windows en arrancar", WpfUi.SymbolRegular.Timer20, true, 2, true),
    ];

    private static readonly DatoMedido DatoDesconocido = new("", "", WpfUi.SymbolRegular.DataHistogram20, null, 0, false);

    // Lo que se lee en el hilo del motor, de una vez.
    private sealed record LecturaMedida(DatosMedicion? Antes, string? ErrorAntes, DatosMedicion Ahora, ComparacionMedicion Comparacion);

    private sealed record LecturaGuardado(string? Error, ComparacionMedicion? Comparacion);

    /// <param name="Existe">false si todavía no hay copia de seguridad.</param>
    /// <param name="Problema">Por qué no se puede usar, o null.</param>
    private sealed record LecturaHistorial(bool Existe, string? Problema, DateTime Creado, int Entradas,
        List<GrupoGuardado> Grupos, List<string> SinVueltaAtras);

    private sealed record LecturaRevision(bool Existe, string? Problema, int Puestos, List<Revision.PerdidoVisible> Perdidos,
        List<string> Notas, DateTime Fecha);

    // Estado interno: solo se toca en el hilo de la ventana.
    private Equipo? _equipo;
    private DatosMedicion? _antes;
    private DatosMedicion? _ahora;
    private bool _respaldoUsable;
    private int _entradasGuardadas;
    private List<string> _sinVueltaAtras = [];
    private Task? _lecturaRespaldo;
    private bool _repetirLectura;
    private bool _hayQueReleer;
    private bool _estaVisible;
    private bool _simulacionEnlazada;
    private int _lecturasDeHistorial;
    private int _revisiones;

    private bool _simulacion;

    private bool _estaMidiendo;
    private bool _hayMedida;
    private string _textoMedida = "Midiendo tu equipo…";
    private bool _hayErrorMedida;
    private string _tituloErrorMedida = "";
    private string _textoErrorMedida = "";
    private bool _hayErrorAntes;
    private string _textoErrorAntes = "";
    private bool _recienGuardada;
    private bool _avisoMismoArranque;
    private bool _avisoAppsDistintas;
    private string _textoAppsDistintas = "";
    private bool _sinDatoDeArranque;
    private bool _hayMotivoParaNoGuardar;
    private string _textoMotivoParaNoGuardar = "";

    private bool _estaRevisando;
    private bool _revisionSinRespaldo;
    private bool _hayProblemaRevision;
    private string _textoProblemaRevision = "";
    private bool _todoSigueIgual;
    private string _textoTodoSigueIgual = "";
    private bool _hayPerdidos;
    private bool _hayVariosPerdidos;
    private string _tituloPerdidos = "";
    private string _textoPerdidos = "";
    private string _textoVolverAPoner = "Volver a ponerlos (0)";
    private bool _hayNotas;
    private string _tituloNotas = "";

    private bool _estaLeyendoHistorial;
    private bool _sinRespaldo;
    private bool _hayProblemaHistorial;
    private string _textoProblemaHistorial = "";
    private bool _historialVacio;
    private bool _hayGrupos;
    private string _textoResumenHistorial = "";
    private bool _haySinVueltaAtras;
    private string _tituloSinVueltaAtras = "";
    private string _textoRevertir = "Leyendo la copia de seguridad…";

    public PaginaMedirYRevisarModelo()
    {
        TextoProblemaCarpeta = App.ProblemaCarpeta ?? "";
        MedirAhora = new ComandoAsync(() => ProtegerAsync("medir el equipo", MedirAsync), () => !EstaMidiendo);
        GuardarAntes = new ComandoAsync(() => ProtegerAsync("guardar la medida", GuardarAntesAsync), PuedeGuardarAntes);
        RevisarAhora = new ComandoAsync(() => ProtegerAsync("revisar los ajustes", RevisarAhoraAsync), () => !EstaRevisando);
        VolverAPoner = new ComandoAsync(() => ProtegerAsync("volver a poner los ajustes", VolverAPonerAsync), PuedeVolverAPoner);
        MarcarTodos = new Comando(() => Elegir(true), () => Perdidos.Any(perdido => !perdido.Elegido));
        DesmarcarTodos = new Comando(() => Elegir(false), () => Perdidos.Any(perdido => perdido.Elegido));
        RevertirTodo = new ComandoAsync(() => ProtegerAsync("revertir todo", RevertirTodoAsync), PuedeRevertirTodo);
        Novedades.EquipoCambiado += AlCambiarElEquipo;
    }

    // ---------------------------------------------------------------- Botones

    /// <summary>Opción C: mide ahora y lo compara con la medida de antes, si la hay.</summary>
    public ComandoAsync MedirAhora { get; }

    /// <summary>Guarda la medida de ahora como «antes» (en la carpeta de datos). Nunca con la simulación encendida.</summary>
    public ComandoAsync GuardarAntes { get; }

    /// <summary>Opción U: compara cada ajuste aplicado con cómo está ahora. Solo lee.</summary>
    public ComandoAsync RevisarAhora { get; }

    /// <summary>Vuelve a poner los ajustes marcados, en la ventana de operación.</summary>
    public ComandoAsync VolverAPoner { get; }

    public Comando MarcarTodos { get; }

    public Comando DesmarcarTodos { get; }

    /// <summary>Opción R: pregunta y, si la persona dice que sí, lo devuelve todo a su estado original.</summary>
    public ComandoAsync RevertirTodo { get; }

    // ---------------------------------------------------------------- Toda la página

    /// <summary>La simulación del interruptor de arriba: si está encendida, aquí no se cambia nada.</summary>
    public bool Simulacion { get => _simulacion; private set => Poner(ref _simulacion, value); }

    /// <summary>La carpeta de datos no se puede usar: sin ella no hay copia ni medida guardada.</summary>
    public bool HayProblemaCarpeta => TextoProblemaCarpeta.Length > 0;

    public string TextoProblemaCarpeta { get; }

    // ---------------------------------------------------------------- Antes y después (C)

    public bool EstaMidiendo { get => _estaMidiendo; private set => Poner(ref _estaMidiendo, value); }

    /// <summary>true si hay filas en la tabla.</summary>
    public bool HayMedida { get => _hayMedida; private set => Poner(ref _hayMedida, value); }

    /// <summary>Qué se está comparando y de cuándo es cada medida.</summary>
    public string TextoMedida { get => _textoMedida; private set => Poner(ref _textoMedida, value); }

    public bool HayErrorMedida { get => _hayErrorMedida; private set => Poner(ref _hayErrorMedida, value); }

    public string TituloErrorMedida { get => _tituloErrorMedida; private set => Poner(ref _tituloErrorMedida, value); }

    public string TextoErrorMedida { get => _textoErrorMedida; private set => Poner(ref _textoErrorMedida, value); }

    /// <summary>El archivo de la medida de antes existe pero no se puede leer.</summary>
    public bool HayErrorAntes { get => _hayErrorAntes; private set => Poner(ref _hayErrorAntes, value); }

    public string TextoErrorAntes { get => _textoErrorAntes; private set => Poner(ref _textoErrorAntes, value); }

    /// <summary>Se acaba de guardar la medida como «antes»: se enseñan los pasos siguientes.</summary>
    public bool RecienGuardada { get => _recienGuardada; private set => Poner(ref _recienGuardada, value); }

    /// <summary>No ha habido ningún arranque nuevo desde la medida de antes.</summary>
    public bool AvisoMismoArranque { get => _avisoMismoArranque; private set => Poner(ref _avisoMismoArranque, value); }

    /// <summary>Antes había otro número de programas con ventana: la RAM y los procesos no se pueden comparar bien.</summary>
    public bool AvisoAppsDistintas { get => _avisoAppsDistintas; private set => Poner(ref _avisoAppsDistintas, value); }

    public string TextoAppsDistintas { get => _textoAppsDistintas; private set => Poner(ref _textoAppsDistintas, value); }

    /// <summary>Windows no tiene apuntado cuánto tardó el último arranque.</summary>
    public bool SinDatoDeArranque { get => _sinDatoDeArranque; private set => Poner(ref _sinDatoDeArranque, value); }

    public bool HayMotivoParaNoGuardar { get => _hayMotivoParaNoGuardar; private set => Poner(ref _hayMotivoParaNoGuardar, value); }

    /// <summary>Por qué «Guardar como «antes»» no se puede pulsar (simulación o carpeta de datos).</summary>
    public string TextoMotivoParaNoGuardar
    {
        get => _textoMotivoParaNoGuardar;
        private set => Poner(ref _textoMotivoParaNoGuardar, value);
    }

    /// <summary>RAM, procesos, disco libre y último arranque.</summary>
    public ObservableCollection<MedirYRevisarFila> Filas { get; } = new();

    // ---------------------------------------------------------------- Revisar (U)

    public bool EstaRevisando { get => _estaRevisando; private set => Poner(ref _estaRevisando, value); }

    /// <summary>No hay copia de seguridad: todavía no se ha aplicado nada.</summary>
    public bool RevisionSinRespaldo { get => _revisionSinRespaldo; private set => Poner(ref _revisionSinRespaldo, value); }

    public bool HayProblemaRevision { get => _hayProblemaRevision; private set => Poner(ref _hayProblemaRevision, value); }

    public string TextoProblemaRevision { get => _textoProblemaRevision; private set => Poner(ref _textoProblemaRevision, value); }

    public bool TodoSigueIgual { get => _todoSigueIgual; private set => Poner(ref _todoSigueIgual, value); }

    public string TextoTodoSigueIgual { get => _textoTodoSigueIgual; private set => Poner(ref _textoTodoSigueIgual, value); }

    public bool HayPerdidos { get => _hayPerdidos; private set => Poner(ref _hayPerdidos, value); }

    public bool HayVariosPerdidos { get => _hayVariosPerdidos; private set => Poner(ref _hayVariosPerdidos, value); }

    public string TituloPerdidos { get => _tituloPerdidos; private set => Poner(ref _tituloPerdidos, value); }

    public string TextoPerdidos { get => _textoPerdidos; private set => Poner(ref _textoPerdidos, value); }

    /// <summary>«Volver a ponerlos (N)», con N = los ajustes marcados.</summary>
    public string TextoVolverAPoner { get => _textoVolverAPoner; private set => Poner(ref _textoVolverAPoner, value); }

    /// <summary>Los ajustes que ya no están como se dejaron, agrupados como en la opción U.</summary>
    public ObservableCollection<MedirYRevisarPerdido> Perdidos { get; } = new();

    public bool HayNotas { get => _hayNotas; private set => Poner(ref _hayNotas, value); }

    public string TituloNotas { get => _tituloNotas; private set => Poner(ref _tituloNotas, value); }

    /// <summary>Lo que no se ha podido comparar, y por qué.</summary>
    public ObservableCollection<string> Notas { get; } = new();

    // ---------------------------------------------------------------- Historial (H) y revertir todo (R)

    public bool EstaLeyendoHistorial { get => _estaLeyendoHistorial; private set => Poner(ref _estaLeyendoHistorial, value); }

    /// <summary>Todavía no hay copia de seguridad: no se ha aplicado nada con este programa.</summary>
    public bool SinRespaldo { get => _sinRespaldo; private set => Poner(ref _sinRespaldo, value); }

    public bool HayProblemaHistorial { get => _hayProblemaHistorial; private set => Poner(ref _hayProblemaHistorial, value); }

    public string TextoProblemaHistorial { get => _textoProblemaHistorial; private set => Poner(ref _textoProblemaHistorial, value); }

    /// <summary>Hay copia, pero ya no guarda ningún ajuste.</summary>
    public bool HistorialVacio { get => _historialVacio; private set => Poner(ref _historialVacio, value); }

    public bool HayGrupos { get => _hayGrupos; private set => Poner(ref _hayGrupos, value); }

    public string TextoResumenHistorial { get => _textoResumenHistorial; private set => Poner(ref _textoResumenHistorial, value); }

    /// <summary>Los mismos grupos, con los mismos nombres y en el mismo orden, que la opción H.</summary>
    public ObservableCollection<MedirYRevisarGrupo> Grupos { get; } = new();

    public bool HaySinVueltaAtras { get => _haySinVueltaAtras; private set => Poner(ref _haySinVueltaAtras, value); }

    public string TituloSinVueltaAtras { get => _tituloSinVueltaAtras; private set => Poner(ref _tituloSinVueltaAtras, value); }

    /// <summary>Lo que se hizo y no se puede deshacer (por ejemplo, apps quitadas).</summary>
    public ObservableCollection<string> SinVueltaAtras { get; } = new();

    /// <summary>Qué haría «Revertir todo (R)» ahora, o por qué no se puede.</summary>
    public string TextoRevertir { get => _textoRevertir; private set => Poner(ref _textoRevertir, value); }

    // ---------------------------------------------------------------- Carga

    /// <summary>Lee todo al abrir la página. Nunca termina con error: los fallos se explican dentro de la página.</summary>
    public async Task CargarAsync()
    {
        try
        {
            EnlazarSimulacion();
            await Task.WhenAll(MedirAsync(), LeerRespaldoAsync());
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Medir y revisar: fallo inesperado al cargar la página: " + error);
        }
        finally
        {
            Comando.Revisar();
        }
    }

    /// <summary>La página se ve otra vez: mira la simulación y, si el equipo cambió mientras no se veía, vuelve a leer.</summary>
    public async Task AlMostrarseAsync()
    {
        _estaVisible = true;
        EnlazarSimulacion();
        if (!_hayQueReleer) return;
        _hayQueReleer = false;
        await LeerRespaldoAsync();
    }

    /// <summary>La página ha dejado de verse: si cambia algo, se vuelve a leer cuando vuelva a verse.</summary>
    public void AlOcultarse() => _estaVisible = false;

    /// <summary>Después de una operación: el historial y la revisión pueden haber cambiado. La medida no se repite sola.</summary>
    private async void AlCambiarElEquipo(object? sender, EventArgs e)
    {
        try
        {
            if (!_estaVisible)
            {
                _hayQueReleer = true;
                return;
            }
            await LeerRespaldoAsync();
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Medir y revisar: no se ha podido volver a leer después de un cambio: " + error);
            ServiciosUi.Avisar("No se ha podido actualizar «Medir y revisar»", error.Message,
                WpfUi.ControlAppearance.Caution, WpfUi.SymbolRegular.Warning24);
        }
    }

    // ---------------------------------------------------------------- Simulación

    private void EnlazarSimulacion()
    {
        if (!_simulacionEnlazada && VentanaPrincipal.Actual is { } principal)
        {
            principal.Modelo.PropertyChanged += AlCambiarLaVentanaPrincipal;
            _simulacionEnlazada = true;
        }
        ActualizarSimulacion();
    }

    private void AlCambiarLaVentanaPrincipal(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(VentanaPrincipalModelo.Simulacion))
            ActualizarSimulacion();
    }

    private void ActualizarSimulacion()
    {
        Simulacion = Motor.Simulacion;
        string motivo = HayProblemaCarpeta
            ? "Sin carpeta de datos no se puede guardar la medida."
            : Simulacion
                ? "Con la simulación encendida no se guarda la medida. Apágala arriba si quieres guardarla."
                : "";
        TextoMotivoParaNoGuardar = motivo;
        HayMotivoParaNoGuardar = motivo.Length > 0;
        Comando.Revisar();
    }

    // ---------------------------------------------------------------- Antes y después (C)

    private async Task MedirAsync()
    {
        EstaMidiendo = true;
        HayErrorMedida = false;
        ActualizarTextoMedida();
        Comando.Revisar();
        try
        {
            LecturaMedida lectura = await MotorUi.EnColaAsync(() => LeerMedida());
            _antes = lectura.Antes;
            _ahora = lectura.Ahora;
            RecienGuardada = false;
            TextoErrorAntes = lectura.ErrorAntes is null ? "" : "Se enseña solo la medida de ahora. Motivo: " + lectura.ErrorAntes;
            HayErrorAntes = lectura.ErrorAntes is not null;
            MostrarComparacion(lectura.Comparacion, comoAntes: false);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Medir y revisar: no se ha podido medir el equipo: " + error);
            TituloErrorMedida = "No he podido medir tu equipo.";
            TextoErrorMedida = error.Message;
            HayErrorMedida = true;
        }
        finally
        {
            EstaMidiendo = false;
            ActualizarTextoMedida();
            Comando.Revisar();
        }
    }

    /// <summary>En el hilo del motor: la medida guardada como «antes», la de ahora y las dos juntas. Solo lee.</summary>
    private static LecturaMedida LeerMedida()
    {
        (DatosMedicion? antes, string? errorAntes) = Medicion.LeerConError();
        DatosMedicion ahora = Medicion.Medir();
        return new LecturaMedida(antes, errorAntes, ahora, Medicion.Comparar(antes, ahora));
    }

    /// <summary>Hay una medida nueva que todavía no está guardada, y se puede escribir en la carpeta de datos.</summary>
    private bool PuedeGuardarAntes() =>
        _ahora is not null && !ReferenceEquals(_ahora, _antes) && !EstaMidiendo && !Motor.Simulacion && !HayProblemaCarpeta;

    private async Task GuardarAntesAsync()
    {
        if (_ahora is not DatosMedicion medida || !PuedeGuardarAntes()) return;
        if (_antes is DatosMedicion anterior)
        {
            bool empezar = await ServiciosUi.PreguntarAsync(
                "¿Empiezo de nuevo?",
                $"Ya tienes una medida de «antes», guardada {Cuando(anterior.Fecha)}. Si guardas la de ahora, esa se sustituye " +
                "y la comparación empieza de cero.",
                "Guardar la de ahora",
                "Cancelar");
            if (!empezar || !PuedeGuardarAntes()) return;
        }

        LecturaGuardado guardado;
        try
        {
            guardado = await MotorUi.EnColaAsync(() => Guardar(medida));
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Medir y revisar: no se ha podido guardar la medida: " + error);
            guardado = new LecturaGuardado(error.Message, null);
        }

        if (guardado.Error is not null || guardado.Comparacion is null)
        {
            TituloErrorMedida = "No se ha podido guardar la medida.";
            TextoErrorMedida = guardado.Error ?? "";
            HayErrorMedida = true;
            return;
        }
        _antes = medida;
        HayErrorMedida = false;
        HayErrorAntes = false;
        RecienGuardada = true;
        MostrarComparacion(guardado.Comparacion, comoAntes: true);
        ActualizarTextoMedida();
        Comando.Revisar();
    }

    /// <summary>
    /// En el hilo del motor. Medicion.Guardar no mira la simulación ni la carpeta de datos: se miran aquí, otra vez, por si
    /// han cambiado mientras la persona contestaba.
    /// </summary>
    private static LecturaGuardado Guardar(DatosMedicion medida)
    {
        string? error = CarpetaDatos.Problema
            ?? (Motor.Simulacion ? "con la simulación encendida no se guarda la medida." : Medicion.Guardar(medida));
        return new LecturaGuardado(error, error is null ? Medicion.Comparar(null, medida) : null);
    }

    /// <param name="comoAntes">true justo después de guardar: la medida guardada va en la columna «Antes».</param>
    private void MostrarComparacion(ComparacionMedicion comparacion, bool comoAntes)
    {
        Filas.Clear();
        foreach (FilaMedicion fila in comparacion.Filas) Filas.Add(CrearFila(fila, comoAntes));
        HayMedida = Filas.Count > 0;

        DatosMedicion? antes = comoAntes ? null : comparacion.Antes;
        AvisoMismoArranque = antes is not null && comparacion.HayArranque && comparacion.MismoArranque;
        AvisoAppsDistintas = antes is not null && comparacion.AppsDistintas;
        TextoAppsDistintas = antes is not null && comparacion.AppsDistintas
            ? $"Antes había {antes.AppsAbiertas} programas con ventana y ahora hay {comparacion.Ahora.AppsAbiertas}: la RAM y " +
              "los procesos no se pueden comparar bien. Para una comparación justa, abre los mismos programas que la otra vez."
            : "";
        SinDatoDeArranque = !comparacion.HayArranque;
    }

    private static MedirYRevisarFila CrearFila(FilaMedicion fila, bool comoAntes)
    {
        DatoMedido dato = DatosMedidos.FirstOrDefault(conocido =>
            fila.Nombre.StartsWith(conocido.Empieza, StringComparison.OrdinalIgnoreCase)) ?? DatoDesconocido;
        double? antes = comoAntes ? fila.Ahora : fila.Antes;
        double? ahora = comoAntes ? null : fila.Ahora;
        double? diferencia = ahora - antes;

        var tendencia = MedirYRevisarTendencia.SinDatos;
        string textoTendencia = "";
        if (diferencia is double cambio && dato.MenosEsMejor is bool menosEsMejor)
        {
            if (Math.Abs(cambio) < dato.Umbral)
            {
                tendencia = MedirYRevisarTendencia.Parecido;
                textoTendencia = "Parecido";
            }
            else
            {
                bool mejor = menosEsMejor ? cambio < 0 : cambio > 0;
                tendencia = mejor ? MedirYRevisarTendencia.Mejor : MedirYRevisarTendencia.Peor;
                textoTendencia = mejor ? "Mejor" : "Peor";
            }
        }
        else if (dato.EsArranque && antes is not null && ahora is null && !comoAntes)
        {
            textoTendencia = "Sin arranque nuevo";
        }

        double redondeada = diferencia is double valor ? Redondear(valor, Decimales(fila.Formato)) : 0;
        WpfUi.SymbolRegular flecha = redondeada > 0
            ? WpfUi.SymbolRegular.ArrowUp16
            : redondeada < 0 ? WpfUi.SymbolRegular.ArrowDown16 : WpfUi.SymbolRegular.Subtract16;
        string textoDiferencia = diferencia is null ? SinDato : (redondeada > 0 ? "+" : "") + Escribir(diferencia, fila);

        // El nombre tal cual: «Libre en el disco C:» lleva los dos puntos de la letra del disco.
        return new MedirYRevisarFila(fila.Nombre.Trim(), dato.Explicacion, dato.Icono, Escribir(antes, fila),
            Escribir(ahora, fila), textoDiferencia, flecha, diferencia is not null, tendencia, textoTendencia);
    }

    private void ActualizarTextoMedida()
    {
        if (_ahora is not DatosMedicion ahora)
        {
            TextoMedida = EstaMidiendo ? "Midiendo tu equipo…" : "Todavía no hay ninguna medida. Pulsa «Medir ahora (C)».";
            return;
        }
        if (RecienGuardada)
        {
            TextoMedida = $"Medida guardada como «antes» {Cuando(ahora.Fecha)}.";
            return;
        }
        TextoMedida = _antes is DatosMedicion antes
            ? $"Se compara la medida guardada {Cuando(antes.Fecha)} con la de ahora, tomada {Cuando(ahora.Fecha)}."
            : $"Medida tomada {Cuando(ahora.Fecha)}. Todavía no has guardado ninguna como «antes»: guárdala antes de " +
              "aplicar los ajustes para poder comparar después.";
    }

    // ---------------------------------------------------------------- Historial y revisión: lectura

    /// <summary>
    /// Lee el historial y luego revisa. Si ya se está leyendo, se vuelve a leer al terminar, para que lo último que se
    /// enseña sea siempre lo más nuevo.
    /// </summary>
    private Task LeerRespaldoAsync()
    {
        if (_lecturaRespaldo is { IsCompleted: false } enMarcha)
        {
            _repetirLectura = true;
            return enMarcha;
        }
        _lecturaRespaldo = LeerRespaldoHastaTerminarAsync();
        return _lecturaRespaldo;
    }

    private async Task LeerRespaldoHastaTerminarAsync()
    {
        ContarHistorial(+1);
        ContarRevision(+1);
        try
        {
            do
            {
                _repetirLectura = false;
                if (await ObtenerEquipoAsync() is not Equipo equipo) return;
                await LeerHistorialAsync(equipo);
                await LeerRevisionAsync(equipo);
            }
            while (_repetirLectura);
        }
        finally
        {
            ContarHistorial(-1);
            ContarRevision(-1);
        }
    }

    private async Task<Equipo?> ObtenerEquipoAsync()
    {
        try
        {
            Equipo equipo = await DatosDelEquipo.ObtenerAsync();
            _equipo = equipo;
            return equipo;
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Medir y revisar: no se han podido leer los datos del equipo: " + error);
            string texto = "No he podido leer los datos de tu equipo: " + error.Message;
            MostrarHistorial(new LecturaHistorial(true, texto, default, 0, [], []));
            MostrarRevision(new LecturaRevision(true, texto, 0, [], [], DateTime.Now));
            return null;
        }
    }

    private void ContarHistorial(int cambio)
    {
        _lecturasDeHistorial += cambio;
        EstaLeyendoHistorial = _lecturasDeHistorial > 0;
        Comando.Revisar();
    }

    private void ContarRevision(int cambio)
    {
        _revisiones += cambio;
        EstaRevisando = _revisiones > 0;
        Comando.Revisar();
    }

    private async Task LeerHistorialAsync(Equipo equipo)
    {
        ContarHistorial(+1);
        try
        {
            MostrarHistorial(await MotorUi.EnColaAsync(() => LeerHistorial(equipo)));
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Medir y revisar: no se ha podido leer el historial: " + error);
            MostrarHistorial(new LecturaHistorial(true, error.Message, default, 0, [], []));
        }
        finally
        {
            ContarHistorial(-1);
        }
    }

    /// <summary>
    /// En el hilo del motor. Abre la copia solo si ya existe, así nunca se crea una nueva, y no escribe nada. Lee Windows
    /// para saber qué pasaría con cada cosa guardada.
    /// </summary>
    private static LecturaHistorial LeerHistorial(Equipo equipo)
    {
        if (CarpetaDatos.Problema is string problema) return new LecturaHistorial(true, problema, default, 0, [], []);
        if (!Respaldo.Existe) return new LecturaHistorial(false, null, default, 0, [], []);
        try
        {
            Respaldo respaldo = Respaldo.AbrirOCrear();
            return new LecturaHistorial(true, null, respaldo.Creado, respaldo.Entradas.Count,
                Reversion.Grupos(respaldo, equipo), respaldo.SinVueltaAtras.ToList());
        }
        catch (Exception e) when (e is RespaldoInutilizableException or IOException or UnauthorizedAccessException
                                      or System.Security.SecurityException)
        {
            return new LecturaHistorial(true, e.Message, default, 0, [], []);
        }
    }

    private async Task LeerRevisionAsync(Equipo equipo)
    {
        ContarRevision(+1);
        try
        {
            MostrarRevision(await MotorUi.EnColaAsync(() => LeerRevision(equipo)));
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Medir y revisar: no se ha podido revisar: " + error);
            MostrarRevision(new LecturaRevision(true, error.Message, 0, [], [], DateTime.Now));
        }
        finally
        {
            ContarRevision(-1);
        }
    }

    /// <summary>En el hilo del motor: la comparación de la opción U, con los textos ya leídos. No cambia nada.</summary>
    private static LecturaRevision LeerRevision(Equipo equipo)
    {
        if (CarpetaDatos.Problema is string problema) return new LecturaRevision(true, problema, 0, [], [], DateTime.Now);
        try
        {
            if (Revision.Revisar(equipo) is not Revision.Informe informe)
                return new LecturaRevision(false, null, 0, [], [], DateTime.Now);
            return new LecturaRevision(true, null, informe.Puestos, Revision.Describir(informe), informe.Notas.ToList(),
                DateTime.Now);
        }
        catch (RespaldoInutilizableException e)
        {
            return new LecturaRevision(true, e.Message, 0, [], [], DateTime.Now);
        }
    }

    // ---------------------------------------------------------------- Historial y revisión: lo que se enseña

    private void MostrarHistorial(LecturaHistorial lectura)
    {
        Grupos.Clear();
        SinVueltaAtras.Clear();
        _respaldoUsable = lectura.Existe && lectura.Problema is null;
        _entradasGuardadas = _respaldoUsable ? lectura.Entradas : 0;
        _sinVueltaAtras = lectura.SinVueltaAtras;
        foreach (GrupoGuardado grupo in lectura.Grupos) Grupos.Add(CrearGrupo(grupo));
        foreach (string hecho in lectura.SinVueltaAtras) SinVueltaAtras.Add(hecho);

        SinRespaldo = !lectura.Existe && lectura.Problema is null;
        TextoProblemaHistorial = lectura.Problema ?? "";
        HayProblemaHistorial = lectura.Problema is not null;
        HistorialVacio = _respaldoUsable && Grupos.Count == 0;
        HayGrupos = Grupos.Count > 0;
        TextoResumenHistorial = HayGrupos
            ? $"Copia de seguridad creada {Cuando(lectura.Creado)}: guarda cómo estaban " +
              $"{Contar(lectura.Entradas, "cosa", "cosas")}, en {Contar(Grupos.Count, "grupo", "grupos")}."
            : "";
        HaySinVueltaAtras = SinVueltaAtras.Count > 0;
        TituloSinVueltaAtras = $"Esto no lo puede devolver el programa ({SinVueltaAtras.Count})";
        TextoRevertir = HayProblemaHistorial
            ? "No se puede usar la copia de seguridad: mira el aviso del historial."
            : SinRespaldo
                ? "Todavía no hay nada guardado que revertir."
                : _entradasGuardadas == 0
                    ? "No queda nada guardado que revertir."
                    : $"Devuelve a como estaban todas las cosas guardadas en la copia ({_entradasGuardadas}). Antes de " +
                      "empezar verás lo que no tiene vuelta atrás.";
        Comando.Revisar();
    }

    private MedirYRevisarGrupo CrearGrupo(GrupoGuardado grupo)
    {
        List<MedirYRevisarEntrada> entradas = grupo.Entradas.Select(entrada => CrearEntrada(entrada)).ToList();
        int noSePueden = entradas.Count(entrada =>
            entrada.Tipo is MedirYRevisarDestino.NoSePuede or MedirYRevisarDestino.NoSeSabe);
        string aviso = noSePueden == 0
            ? ""
            : noSePueden == entradas.Count
                ? "No se puede deshacer desde aquí: dentro verás el motivo."
                : $"{noSePueden} de {entradas.Count} no se pueden deshacer desde aquí: dentro verás el motivo.";
        return new MedirYRevisarGrupo(
            grupo.Titulo,
            $"Guardado {Cuando(grupo.Desde)} · {Contar(entradas.Count, "cosa guardada", "cosas guardadas")}",
            aviso,
            IconoDe(grupo.Titulo),
            entradas,
            elegido => ProtegerAsync("deshacer «" + elegido.Titulo + "»", () => DeshacerGrupoAsync(elegido)),
            PuedeCambiar);
    }

    private static MedirYRevisarEntrada CrearEntrada(EntradaGuardada entrada)
    {
        (MedirYRevisarDestino tipo, WpfUi.SymbolRegular icono) = Clasificar(entrada.Destino);
        return new MedirYRevisarEntrada(entrada.Ubicacion, ConMayuscula(entrada.Destino), FechaCorta(entrada.Fecha), tipo, icono);
    }

    /// <summary>Lee el texto del motor («volverá a: …», «no se puede: …»…) para elegir el icono y el color.</summary>
    private static (MedirYRevisarDestino Tipo, WpfUi.SymbolRegular Icono) Clasificar(string destino)
    {
        if (destino.StartsWith("volverá a", StringComparison.OrdinalIgnoreCase))
            return (MedirYRevisarDestino.Vuelve, WpfUi.SymbolRegular.ArrowUndo16);
        if (destino.StartsWith("no se puede leer", StringComparison.OrdinalIgnoreCase))
            return (MedirYRevisarDestino.NoSeSabe, WpfUi.SymbolRegular.Warning16);
        if (destino.StartsWith("no se puede", StringComparison.OrdinalIgnoreCase))
            return (MedirYRevisarDestino.NoSePuede, WpfUi.SymbolRegular.Prohibited16);
        return (MedirYRevisarDestino.SeOlvida, WpfUi.SymbolRegular.Info16);
    }

    private void MostrarRevision(LecturaRevision lectura)
    {
        Perdidos.Clear();
        Notas.Clear();
        // Un ajuste puede tener varias cosas técnicas: se marcan y se vuelven a poner juntas, para no dejarlo a medias.
        foreach (IGrouping<string, Revision.PerdidoVisible> grupo in lectura.Perdidos.GroupBy(perdido => perdido.Titulo))
        {
            List<MedirYRevisarCambioPerdido> cambios = grupo
                .Select(perdido => new MedirYRevisarCambioPerdido(perdido.Ubicacion, perdido.Ahora, perdido.LoDejaste))
                .ToList();
            Perdidos.Add(new MedirYRevisarPerdido(grupo.Key, grupo.Select(perdido => perdido.Id).ToList(), cambios,
                IconoDe(grupo.Key), grupo.Any(perdido => perdido.Reinicio), grupo.Any(perdido => !perdido.EsSeguro),
                ActualizarVolverAPoner));
        }
        // Si son pocos, se abren: el detalle («ahora» y «lo dejaste») es la vista previa de lo que se va a volver a poner.
        if (Perdidos.Count <= MaximoPerdidosAbiertos)
        {
            foreach (MedirYRevisarPerdido perdido in Perdidos) perdido.Expandido = true;
        }
        foreach (string nota in lectura.Notas) Notas.Add(nota);

        bool revisada = lectura.Existe && lectura.Problema is null;
        string revisado = $"Revisado {Cuando(lectura.Fecha)}.";
        RevisionSinRespaldo = !lectura.Existe && lectura.Problema is null;
        TextoProblemaRevision = lectura.Problema ?? "";
        HayProblemaRevision = lectura.Problema is not null;
        HayPerdidos = Perdidos.Count > 0;
        HayVariosPerdidos = Perdidos.Count > 1;
        TodoSigueIgual = revisada && Perdidos.Count == 0;
        TextoTodoSigueIgual = lectura.Puestos > 0
            ? $"Todo sigue como lo dejaste ({Contar(lectura.Puestos, "cosa comprobada", "cosas comprobadas")}). {revisado}"
            : Notas.Count > 0
                ? $"Esta vez no se ha podido comparar ningún ajuste: abajo verás por qué. {revisado}"
                : $"No queda ningún ajuste guardado que revisar. {revisado}";
        TituloPerdidos = Perdidos.Count == 1
            ? "1 ajuste ya no está como lo dejaste."
            : $"{Perdidos.Count} ajustes ya no están como los dejaste.";
        TextoPerdidos = "Lo ha podido hacer una actualización de Windows, otro programa o tú. Marca los que quieras volver a poner." +
            (Perdidos.Any(perdido => perdido.NoConsta)
                ? " Alguno quizá nunca llegó a ponerse: la versión 1.0 del programa no lo apuntaba, y tampoco consta si se " +
                  "cerró a mitad."
                : "") +
            $" Siguen como los dejaste: {lectura.Puestos}. {revisado}";
        HayNotas = Notas.Count > 0;
        TituloNotas = $"No se ha podido comparar ({Notas.Count})";
        ActualizarVolverAPoner();
    }

    private void ActualizarVolverAPoner()
    {
        TextoVolverAPoner = $"Volver a ponerlos ({Perdidos.Count(perdido => perdido.Elegido)})";
        Comando.Revisar();
    }

    private void Elegir(bool elegido)
    {
        foreach (MedirYRevisarPerdido perdido in Perdidos) perdido.Elegido = elegido;
        ActualizarVolverAPoner();
    }

    // ---------------------------------------------------------------- Acciones (siempre por la ventana de operación)

    /// <summary>Se sabe cómo es el equipo y el motor no está con otro trabajo.</summary>
    private bool PuedeCambiar() => _equipo is not null && !MotorUi.Ocupado;

    private async Task RevisarAhoraAsync()
    {
        if (_equipo is Equipo equipo) await LeerRevisionAsync(equipo);
        else await LeerRespaldoAsync(); // Si no se pudo leer el equipo, se vuelve a intentar todo.
    }

    private bool PuedeVolverAPoner() => PuedeCambiar() && !EstaRevisando && Perdidos.Any(perdido => perdido.Elegido);

    /// <summary>La lista marcada es la vista previa; el motor vuelve a comparar antes de poner nada.</summary>
    private async Task VolverAPonerAsync()
    {
        if (!PuedeVolverAPoner() || _equipo is not Equipo equipo || VentanaPrincipal.Actual is not { } principal) return;
        var ids = new HashSet<string>(
            Perdidos.Where(perdido => perdido.Elegido).SelectMany(perdido => perdido.Ids),
            StringComparer.Ordinal);
        if (ids.Count == 0) return;
        await VentanaOperacion.MostrarAsync(principal, TituloVolverAPoner, () => Revision.Reponer(equipo, ids));
    }

    private async Task DeshacerGrupoAsync(MedirYRevisarGrupo grupo)
    {
        if (_equipo is not Equipo equipo || VentanaPrincipal.Actual is null) return;
        bool simulacion = Motor.Simulacion;

        var cuentas = new List<string>();
        if (grupo.CuantasVuelven > 0) cuentas.Add($"Vuelven a como estaban: {grupo.CuantasVuelven}.");
        if (grupo.CuantasNoSePueden > 0)
            cuentas.Add($"No se pueden devolver: {grupo.CuantasNoSePueden}. En la ventana verás el motivo de cada una.");
        if (grupo.CuantasSeOlvidan > 0)
            cuentas.Add($"Solo se borran de la copia, porque no hay nada que devolver: {grupo.CuantasSeOlvidan}.");

        var bloques = new List<string>
        {
            "Vuelve a como estaba antes de que lo cambiara este programa. Lo demás se queda como está.",
        };
        if (cuentas.Count > 0) bloques.Add(string.Join("\n", cuentas));
        if (grupo.CuantasVuelven > 0) bloques.Add("Puede hacer falta reiniciar el equipo para que haga efecto.");
        if (simulacion) bloques.Add(AvisoSimulacionEnPregunta);

        bool deshacer = await ServiciosUi.PreguntarAsync(
            $"¿Deshago «{grupo.Titulo}»?",
            string.Join("\n\n", bloques),
            simulacion ? "Simular" : "Deshacer",
            "Cancelar");
        if (!deshacer || VentanaPrincipal.Actual is not { } principal) return;

        string titulo = grupo.Titulo;
        await VentanaOperacion.MostrarAsync(principal, PrefijoDeshacer + titulo,
            () => Reversion.Deshacer(equipo, new HashSet<string> { titulo }));
    }

    private bool PuedeRevertirTodo() => PuedeCambiar() && _respaldoUsable && _entradasGuardadas > 0 && !EstaLeyendoHistorial;

    /// <summary>Como la opción R: explica qué vuelve y qué no tiene vuelta atrás, y solo sigue si la persona dice que sí.</summary>
    private async Task RevertirTodoAsync()
    {
        if (!PuedeRevertirTodo() || _equipo is not Equipo equipo) return;
        bool simulacion = Motor.Simulacion;
        int noSePueden = Grupos.Sum(grupo => grupo.CuantasNoSePueden);

        var bloques = new List<string>
        {
            $"Volverán a su estado original los ajustes guardados ({_entradasGuardadas}): del último que se aplicó al " +
            "primero, y se comprobará cada uno.",
        };
        if (noSePueden > 0)
        {
            bloques.Add($"Algunos no se pueden devolver desde aquí ({noSePueden}): en la ventana verás el motivo de cada uno, " +
                "y su valor original seguirá guardado.");
        }
        if (_sinVueltaAtras.Count > 0)
        {
            var lista = new StringBuilder("Esto no lo puede devolver el programa:");
            foreach (string hecho in _sinVueltaAtras.Take(MaximoSinVueltaAtrasEnPregunta)) lista.Append("\n• ").Append(hecho);
            if (_sinVueltaAtras.Count > MaximoSinVueltaAtrasEnPregunta)
            {
                lista.Append($"\n• Y {_sinVueltaAtras.Count - MaximoSinVueltaAtrasEnPregunta} más: están al final del historial.");
            }
            lista.Append("\nLas apps se vuelven a instalar desde Microsoft Store: en «Extras», «Reinstalar desde Microsoft " +
                "Store (T)» abre la página de cada una.");
            bloques.Add(lista.ToString());
        }
        bloques.Add("Al terminar, reinicia el equipo para que todo haga efecto.");
        if (simulacion) bloques.Add(AvisoSimulacionEnPregunta);

        bool revertir = await ServiciosUi.PreguntarAsync(
            "¿Revertir todo al estado original?",
            string.Join("\n\n", bloques),
            simulacion ? "Simular" : "Revertir todo",
            "Cancelar");
        if (!revertir || VentanaPrincipal.Actual is not { } principal) return;
        await VentanaOperacion.MostrarAsync(principal, TituloRevertirTodo, () => Reversion.Deshacer(equipo, null));
    }

    /// <summary>Lo que hacen los botones: si algo falla sin avisar, se apunta y se explica, sin cerrar el programa.</summary>
    private static async Task ProtegerAsync(string queSeHacia, Func<Task> trabajo)
    {
        try
        {
            await trabajo();
        }
        catch (Exception error)
        {
            Bitacora.Escribir($"Medir y revisar: fallo al {queSeHacia}: {error}");
            ServiciosUi.Avisar("Algo ha fallado", $"No se ha podido {queSeHacia}: {error.Message}",
                WpfUi.ControlAppearance.Danger, WpfUi.SymbolRegular.ErrorCircle24);
        }
    }

    // ---------------------------------------------------------------- Textos

    /// <summary>«hoy a las 14:32», «ayer a las 09:05» o «el 12/12/2026 a las 10:20».</summary>
    private static string Cuando(DateTime fecha)
    {
        if (fecha.Year < 2000) return "en una fecha que no consta";
        string hora = fecha.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (fecha.Date == DateTime.Today) return "hoy a las " + hora;
        if (fecha.Date == DateTime.Today.AddDays(-1)) return "ayer a las " + hora;
        return $"el {fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} a las {hora}";
    }

    private static string FechaCorta(DateTime fecha) =>
        fecha.Year < 2000 ? SinDato : fecha.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    private static string Contar(int cuantas, string una, string varias) => $"{cuantas} {(cuantas == 1 ? una : varias)}";

    private static string ConMayuscula(string texto) =>
        texto.Length == 0 ? texto : char.ToUpperInvariant(texto[0]) + texto[1..];

    private static WpfUi.SymbolRegular IconoDe(string titulo) =>
        titulo.StartsWith(PrefijoAppDeInicio, StringComparison.Ordinal) ? WpfUi.SymbolRegular.Apps24 : WpfUi.SymbolRegular.Options24;

    /// <summary>El número con su unidad, como en la consola pero con los separadores españoles, o «—».</summary>
    private static string Escribir(double? valor, FilaMedicion fila) =>
        valor is double numero
            ? Redondear(numero, Decimales(fila.Formato)).ToString(fila.Formato, Numeros) + fila.Unidad
            : SinDato;

    /// <summary>Redondea como se va a escribir, y sin «-0»: un valor que se queda en cero no lleva signo.</summary>
    private static double Redondear(double numero, int decimales)
    {
        double redondeado = Math.Round(numero, decimales, MidpointRounding.AwayFromZero);
        return redondeado == 0 ? 0 : redondeado;
    }

    /// <summary>Los decimales de un formato como «N0» o «N1».</summary>
    private static int Decimales(string formato) =>
        formato.Length > 1 && int.TryParse(formato.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int decimales)
            ? Math.Clamp(decimales, 0, 15)
            : 0;

    private static NumberFormatInfo FormatoEspanol()
    {
        try
        {
            return CultureInfo.GetCultureInfo("es-ES").NumberFormat;
        }
        catch (CultureNotFoundException)
        {
            // Sin los datos de idiomas (modo invariante de .NET): los mismos separadores, puestos a mano.
            var formato = (NumberFormatInfo)NumberFormatInfo.InvariantInfo.Clone();
            formato.NumberGroupSeparator = ".";
            formato.NumberDecimalSeparator = ",";
            return NumberFormatInfo.ReadOnly(formato);
        }
    }
}
