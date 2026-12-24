using System.Windows.Input;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>Cómo va una tarjeta de la página Limpieza.</summary>
internal enum LimpiarFase
{
    /// <summary>Se está midiendo (o, en la de DISM, analizando).</summary>
    Midiendo,

    /// <summary>Hay algo que limpiar.</summary>
    ConAlgo,

    /// <summary>No hay nada que limpiar.</summary>
    Nada,

    /// <summary>No se ha podido medir; el motivo va en el aviso.</summary>
    NoSePuede,

    /// <summary>Todavía no se ha mirado. Solo la de DISM, que tarda minutos y se analiza solo si se pide.</summary>
    SinAnalizar,
}

/// <summary>El color del punto de la insignia de estado de una tarjeta.</summary>
public enum LimpiarTono
{
    Gris,
    Verde,
    Amarillo,
    Azul,
}

/// <summary>
/// Una limpieza de la página: qué es, cuánto se puede liberar, qué se gana y qué se pierde, lo que se ha encontrado y su
/// casilla. Solo enseña: medir y limpiar lo hace la página, a través del motor.
/// </summary>
public sealed class LimpiarTarjeta : Observable
{
    private const string AvisoSinAnalizar =
        "Mirarlo tarda unos minutos, así que solo se hace si pulsas «Analizar». Mirar no cambia nada.";

    private const string AvisoAnalizando =
        "Puede tardar varios minutos. Mientras tanto, las demás secciones esperan su turno para leer el equipo.";

    /// <summary>Lo que hay que volver a dibujar cuando cambia la fase.</summary>
    private static readonly string[] Calculados =
    [
        nameof(Midiendo), nameof(SePuedeElegir), nameof(VerTamano), nameof(TextoTamano), nameof(VerEstado),
        nameof(TextoEstado), nameof(Tono), nameof(TextoAviso), nameof(VerAviso), nameof(AvisoEsProblema),
        nameof(AvisoEsNota), nameof(Detalle), nameof(VerDetalle), nameof(VerAnalizar), nameof(TextoAnalizar),
    ];

    private readonly Action _alCambiarEleccion;
    private readonly bool _marcadaDeEntrada;
    private LimpiarFase _fase;
    private bool _elegida;
    private bool _yaMedida;
    private long? _bytes;
    private IReadOnlyList<string> _detalle = [];
    private string _textoAviso = "";
    private bool _avisoEsProblema;

    /// <param name="marcadaDeEntrada">Se marca sola la primera vez que se encuentra algo que limpiar.</param>
    /// <param name="alCambiarEleccion">Se llama cuando la casilla cambia, para recalcular lo marcado.</param>
    internal LimpiarTarjeta(LimpiarTipo tipo, string titulo, string descripcion, string ganas, string pierdes,
        WpfUi.SymbolRegular icono, bool marcadaDeEntrada, Action alCambiarEleccion)
    {
        Tipo = tipo;
        Titulo = titulo;
        Descripcion = descripcion;
        Ganas = ganas;
        Pierdes = pierdes;
        Icono = icono;
        _marcadaDeEntrada = marcadaDeEntrada;
        _alCambiarEleccion = alCambiarEleccion ?? throw new ArgumentNullException(nameof(alCambiarEleccion));
        if (tipo == LimpiarTipo.Componentes)
        {
            _fase = LimpiarFase.SinAnalizar;
            _textoAviso = AvisoSinAnalizar;
        }
        else
        {
            _fase = LimpiarFase.Midiendo;
        }
    }

    internal LimpiarTipo Tipo { get; }

    public string Titulo { get; }

    public string Descripcion { get; }

    /// <summary>Lo que se gana al limpiarlo.</summary>
    public string Ganas { get; }

    /// <summary>Lo que se pierde: lo que se borra no vuelve.</summary>
    public string Pierdes { get; }

    public WpfUi.SymbolRegular Icono { get; }

    /// <summary>Lo que dice el lector de pantalla en la casilla.</summary>
    public string NombreParaLectores => "Incluir en la limpieza: " + Titulo;

    /// <summary>true en la tarjeta de DISM (versiones antiguas de las piezas de Windows).</summary>
    public bool EsDeComponentes => Tipo == LimpiarTipo.Componentes;

    /// <summary>La casilla. Solo cuenta si hay algo que limpiar (ver <see cref="ElegidaDeVerdad"/>).</summary>
    public bool Elegida
    {
        get => _elegida;
        set
        {
            if (Poner(ref _elegida, value)) _alCambiarEleccion();
        }
    }

    /// <summary>La casilla solo se puede marcar cuando hay algo que limpiar.</summary>
    public bool SePuedeElegir => _fase == LimpiarFase.ConAlgo;

    public bool Midiendo => _fase == LimpiarFase.Midiendo;

    public string TextoMidiendo => EsDeComponentes ? "Analizando…" : "Midiendo…";

    public bool VerTamano => _fase == LimpiarFase.ConAlgo && _bytes is not null;

    /// <summary>Por ejemplo, «Hasta 459 MB»: lo que esté en uso al limpiar se deja.</summary>
    public string TextoTamano => _bytes switch
    {
        null => "",
        < 1024 * 1024 => "Menos de 1 MB",
        long bytes => "Hasta " + LimpiarAcciones.Tamano(bytes),
    };

    public bool VerEstado => !Midiendo && !VerTamano;

    public string TextoEstado => _fase switch
    {
        LimpiarFase.ConAlgo => EsDeComponentes ? "Recomendada" : "Se puede limpiar",
        LimpiarFase.Nada => EsDeComponentes ? "No hace falta" : "Nada que limpiar",
        LimpiarFase.NoSePuede => EsDeComponentes ? "No se ha podido analizar" : "Ahora no se puede",
        LimpiarFase.SinAnalizar => "Sin analizar",
        _ => "",
    };

    public LimpiarTono Tono => _fase switch
    {
        LimpiarFase.ConAlgo => LimpiarTono.Azul,
        LimpiarFase.Nada => LimpiarTono.Verde,
        LimpiarFase.NoSePuede => LimpiarTono.Amarillo,
        _ => LimpiarTono.Gris,
    };

    public string TextoAviso => _textoAviso;

    public bool VerAviso => _textoAviso.Length > 0;

    /// <summary>El aviso explica por qué no se ha podido medir (va con un icono de advertencia).</summary>
    public bool AvisoEsProblema => VerAviso && _avisoEsProblema;

    /// <summary>El aviso es solo una nota (va con un icono de información).</summary>
    public bool AvisoEsNota => VerAviso && !_avisoEsProblema;

    /// <summary>Lo que se ha encontrado: las mismas líneas que la vista previa de la consola.</summary>
    public IReadOnlyList<string> Detalle => _detalle;

    public bool VerDetalle => _detalle.Count > 0;

    /// <summary>El botón «Analizar» de la tarjeta de DISM. null en las demás.</summary>
    public ICommand? Analizar { get; internal set; }

    public bool VerAnalizar => EsDeComponentes && !Midiendo;

    public string TextoAnalizar => _fase == LimpiarFase.SinAnalizar ? "Analizar" : "Analizar de nuevo";

    /// <summary>Marcada y con algo que limpiar: entra en la operación.</summary>
    internal bool ElegidaDeVerdad => _elegida && _fase == LimpiarFase.ConAlgo;

    /// <summary>Lo que se podría liberar, si se sabe y hay algo que limpiar.</summary>
    internal long? Bytes => _fase == LimpiarFase.ConAlgo ? _bytes : null;

    /// <summary>En la de DISM: lo que vio el último análisis, para no repetirlo al limpiar. null si no hay nada que limpiar.</summary>
    internal IReadOnlyList<string>? Analisis => EsDeComponentes && _fase == LimpiarFase.ConAlgo ? _detalle : null;

    /// <summary>Empieza una medida: se borra lo de la anterior. La casilla se queda como estaba, pero sin poder tocarla.</summary>
    internal void EmpezarAMedir()
    {
        _fase = LimpiarFase.Midiendo;
        _bytes = null;
        _detalle = [];
        PonerAviso(EsDeComponentes ? AvisoAnalizando : "", esProblema: false);
        AvisarTodo();
    }

    /// <summary>Enseña lo medido. La casilla sigue marcada solo si sigue habiendo algo que limpiar.</summary>
    internal void Mostrar(LimpiarMedida medida)
    {
        ArgumentNullException.ThrowIfNull(medida);
        _bytes = medida.Bytes;
        _detalle = medida.Detalle;
        string hora = DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture);
        if (medida.Problema is { } problema)
        {
            _fase = LimpiarFase.NoSePuede;
            _detalle = [];
            PonerAviso(problema, esProblema: true);
        }
        else if (medida.Detalle.Count > 0)
        {
            _fase = LimpiarFase.ConAlgo;
            PonerAviso(EsDeComponentes ? $"Windows recomienda esta limpieza. Analizado a las {hora}." : "", esProblema: false);
        }
        else
        {
            _fase = LimpiarFase.Nada;
            PonerAviso(EsDeComponentes ? $"Windows dice que ahora no hace falta. Analizado a las {hora}." : "", esProblema: false);
        }

        bool marcar = _fase == LimpiarFase.ConAlgo && (_elegida || (!_yaMedida && _marcadaDeEntrada));
        _yaMedida = true;
        AvisarTodo();
        Elegida = marcar;
    }

    /// <summary>Solo DISM: lo analizado ya no vale (por ejemplo, después de limpiar). Vuelve a «Sin analizar».</summary>
    internal void Olvidar(string aviso)
    {
        _fase = LimpiarFase.SinAnalizar;
        _bytes = null;
        _detalle = [];
        PonerAviso(aviso, esProblema: false);
        AvisarTodo();
        Elegida = false;
    }

    private void PonerAviso(string texto, bool esProblema)
    {
        _textoAviso = texto;
        _avisoEsProblema = esProblema;
    }

    private void AvisarTodo()
    {
        foreach (string nombre in Calculados) Avisar(nombre);
        Comando.Revisar();
    }
}
