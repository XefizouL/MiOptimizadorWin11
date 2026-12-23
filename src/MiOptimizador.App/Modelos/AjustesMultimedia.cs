using MiOptimizadorWin11.Modulos;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// La parte de Multimedia (MMCSS): los dos valores tal cual están ahora y sus cuatro opciones. Cada valor se aplica por
/// separado y con una sola opción, así nunca van juntas en un plan dos opciones del mismo valor.
/// </summary>
public sealed class AjustesMultimedia : Observable
{
    /// <summary>Los botones de opción de un mismo valor se excluyen entre sí por este nombre.</summary>
    private const string BotonesReserva = "AjustesReserva";

    private const string BotonesRed = "AjustesRed";

    private readonly Func<int, Task> _aplicar;
    private bool _hayDatos;
    private string _reservaAhora = "";
    private string _aclaracionReserva = "";
    private string _redAhora = "";
    private string _aclaracionRed = "";
    private bool _simulacion;

    /// <param name="aplicar">Abre la vista previa de una opción, por su posición en Multimedia.Opciones().</param>
    /// <param name="aplicarRapida">Abre la vista previa de la configuración rápida.</param>
    /// <param name="deshacer">Pregunta y deshace un valor: true = la reserva; false = el límite de red.</param>
    internal AjustesMultimedia(Func<int, Task> aplicar, Func<Task> aplicarRapida, Func<bool, Task> deshacer)
    {
        _aplicar = aplicar;
        // El orden es el de Multimedia.Opciones(): [0] reserva 20, [1] reserva 10, [2] red 10, [3] red sin límite.
        Reserva20 = new AjustesOpcionMultimedia(0, BotonesReserva, "20 (0x14): guarda el 20 %, lo normal en Windows", AlElegir);
        Reserva10 = new AjustesOpcionMultimedia(1, BotonesReserva, "10 (0xA): guarda el 10 %, lo mínimo que acepta Windows", AlElegir);
        Red10 = new AjustesOpcionMultimedia(2, BotonesRed, "10 (0xA): lo normal en Windows (el valor de fábrica)", AlElegir);
        RedSinLimite = new AjustesOpcionMultimedia(3, BotonesRed, "Sin límite: 0xFFFFFFFF (4294967295)", AlElegir);
        AplicarReserva = new ComandoAsync(() => AplicarElegida(Reserva20, Reserva10), () => Elegida(Reserva20, Reserva10) is not null);
        AplicarRed = new ComandoAsync(() => AplicarElegida(Red10, RedSinLimite), () => Elegida(Red10, RedSinLimite) is not null);
        AplicarRapida = new ComandoAsync(aplicarRapida, () => HayDatos && !RapidaYaPuesta);
        DeshacerReserva = new ComandoAsync(() => deshacer(true), () => SePuedeDeshacerReserva);
        DeshacerRed = new ComandoAsync(() => deshacer(false), () => SePuedeDeshacerRed);
    }

    public AjustesOpcionMultimedia Reserva20 { get; }

    public AjustesOpcionMultimedia Reserva10 { get; }

    public AjustesOpcionMultimedia Red10 { get; }

    public AjustesOpcionMultimedia RedSinLimite { get; }

    /// <summary>Vista previa de la opción elegida de la reserva de procesador (la O3 de la consola).</summary>
    public ComandoAsync AplicarReserva { get; }

    /// <summary>Vista previa de la opción elegida del límite de red (la O4 de la consola).</summary>
    public ComandoAsync AplicarRed { get; }

    /// <summary>Vista previa de la configuración rápida: reserva del 20 % y red sin límite.</summary>
    public ComandoAsync AplicarRapida { get; }

    public ComandoAsync DeshacerReserva { get; }

    public ComandoAsync DeshacerRed { get; }

    public bool HayDatos { get => _hayDatos; private set => Poner(ref _hayDatos, value); }

    /// <summary>SystemResponsiveness ahora, en decimal y hexadecimal, por ejemplo «20 (0x14)».</summary>
    public string ReservaAhora { get => _reservaAhora; private set => Poner(ref _reservaAhora, value); }

    /// <summary>Lo que hace Windows de verdad con ese número si es raro (Multimedia.QueHaceWindows), o "".</summary>
    public string AclaracionReserva
    {
        get => _aclaracionReserva;
        private set
        {
            if (Poner(ref _aclaracionReserva, value)) Avisar(nameof(HayAclaracionReserva));
        }
    }

    public bool HayAclaracionReserva => AclaracionReserva.Length > 0;

    /// <summary>NetworkThrottlingIndex ahora, por ejemplo «10 (0xA)» o «4294967295 (0xFFFFFFFF)».</summary>
    public string RedAhora { get => _redAhora; private set => Poner(ref _redAhora, value); }

    public string AclaracionRed
    {
        get => _aclaracionRed;
        private set
        {
            if (Poner(ref _aclaracionRed, value)) Avisar(nameof(HayAclaracionRed));
        }
    }

    public bool HayAclaracionRed => AclaracionRed.Length > 0;

    /// <summary>Las dos opciones de un valor tocan lo mismo: basta con que el respaldo tenga guardada una.</summary>
    public bool SePuedeDeshacerReserva => Reserva20.SePuedeDeshacer || Reserva10.SePuedeDeshacer;

    public bool SePuedeDeshacerRed => Red10.SePuedeDeshacer || RedSinLimite.SePuedeDeshacer;

    /// <summary>true si ya están la reserva del 20 % y la red sin límite: la configuración rápida no cambiaría nada.</summary>
    public bool RapidaYaPuesta =>
        Reserva20.Estado == EstadoAjuste.YaAplicado && RedSinLimite.Estado == EstadoAjuste.YaAplicado;

    public string TextoAplicarValor => _simulacion ? "Simular el valor elegido" : "Aplicar el valor elegido";

    public string TextoAplicarRapida => (_simulacion ? "Simular" : "Aplicar") +
        " configuración Multimedia (SystemResponsiveness = 20 + NetworkThrottlingIndex = 0xFFFFFFFF)";

    public string AyudaDeshacer =>
        "Devuelve el valor a como estaba antes de que este programa lo cambiara. Si no se puede pulsar, es que el respaldo " +
        "no tiene nada guardado de este valor.";

    /// <summary>La opción que está en esa posición de Multimedia.Opciones(), o null.</summary>
    internal AjustesOpcionMultimedia? Opcion(int indice) => indice switch
    {
        0 => Reserva20,
        1 => Reserva10,
        2 => Red10,
        3 => RedSinLimite,
        _ => null,
    };

    /// <summary>Los dos números tal cual están, leídos en el hilo del motor. Se llama después de actualizar las opciones.</summary>
    internal void PonerValores(string reservaAhora, string? aclaracionReserva, string redAhora, string? aclaracionRed)
    {
        ReservaAhora = reservaAhora;
        AclaracionReserva = aclaracionReserva ?? "";
        RedAhora = redAhora;
        AclaracionRed = aclaracionRed ?? "";
        HayDatos = true;
        Avisar(nameof(SePuedeDeshacerReserva));
        Avisar(nameof(SePuedeDeshacerRed));
        Avisar(nameof(RapidaYaPuesta));
    }

    /// <summary>Con la simulación encendida, los botones dicen «Simular».</summary>
    internal void PonerSimulacion(bool simulacion)
    {
        _simulacion = simulacion;
        Avisar(nameof(TextoAplicarValor));
        Avisar(nameof(TextoAplicarRapida));
    }

    private static AjustesOpcionMultimedia? Elegida(AjustesOpcionMultimedia una, AjustesOpcionMultimedia otra) =>
        una.Elegida ? una : otra.Elegida ? otra : null;

    private Task AplicarElegida(AjustesOpcionMultimedia una, AjustesOpcionMultimedia otra) =>
        Elegida(una, otra) is AjustesOpcionMultimedia opcion ? _aplicar(opcion.Indice) : Task.CompletedTask;

    /// <summary>Al elegir una opción se suelta la otra del mismo valor.</summary>
    private void AlElegir(AjustesOpcionMultimedia opcion)
    {
        if (opcion.Elegida)
        {
            AjustesOpcionMultimedia hermana = opcion.Indice switch
            {
                0 => Reserva10,
                1 => Reserva20,
                2 => RedSinLimite,
                _ => Red10,
            };
            hermana.Elegida = false;
        }
        Comando.Revisar();
    }
}

/// <summary>Una de las cuatro opciones de Multimedia, con su estado en este equipo. Empieza sin elegir.</summary>
public sealed class AjustesOpcionMultimedia : Observable
{
    private readonly Action<AjustesOpcionMultimedia> _alElegir;
    private bool _elegida;
    private bool _sePuedeElegir;
    private EstadoAjuste _estado = EstadoAjuste.NoSeSabe;
    private string _textoInsignia = "";
    private string _claveInsignia = "InsigniaBase";
    private string _detalle = "";
    private bool _sePuedeDeshacer;
    private string _ubicacion = "";
    private string _fuente = "";

    /// <param name="indice">Su posición en Multimedia.Opciones().</param>
    /// <param name="grupo">El nombre de su grupo de botones de opción.</param>
    /// <param name="texto">El texto corto del botón de opción.</param>
    internal AjustesOpcionMultimedia(int indice, string grupo, string texto, Action<AjustesOpcionMultimedia> alElegir)
    {
        Indice = indice;
        Grupo = grupo;
        Texto = texto;
        _alElegir = alElegir;
    }

    internal int Indice { get; }

    /// <summary>El nombre del grupo de botones de opción: las dos opciones de un mismo valor se excluyen.</summary>
    public string Grupo { get; }

    public string Texto { get; }

    /// <summary>El botón de opción. Solo se puede elegir lo que falta por poner.</summary>
    public bool Elegida
    {
        get => _elegida;
        set
        {
            if (Poner(ref _elegida, value && SePuedeElegir)) _alElegir(this);
        }
    }

    public bool SePuedeElegir { get => _sePuedeElegir; private set => Poner(ref _sePuedeElegir, value); }

    public EstadoAjuste Estado { get => _estado; private set => Poner(ref _estado, value); }

    public string TextoInsignia { get => _textoInsignia; private set => Poner(ref _textoInsignia, value); }

    public string ClaveInsignia { get => _claveInsignia; private set => Poner(ref _claveInsignia, value); }

    /// <summary>Qué ganas, qué pierdes y, si hace falta, por qué no se puede elegir o que pide confirmación.</summary>
    public string Detalle { get => _detalle; private set => Poner(ref _detalle, value); }

    public bool SePuedeDeshacer { get => _sePuedeDeshacer; private set => Poner(ref _sePuedeDeshacer, value); }

    /// <summary>Dónde está el valor en el Registro.</summary>
    public string Ubicacion { get => _ubicacion; private set => Poner(ref _ubicacion, value); }

    /// <summary>Dónde lo explica Microsoft.</summary>
    public string Fuente { get => _fuente; private set => Poner(ref _fuente, value); }

    /// <param name="pregunta">El aviso de la vista previa, leído en el hilo del motor; o null.</param>
    internal void Actualizar(EstadoDeAjuste estado, string? pregunta)
    {
        Estado = estado.Estado;
        (TextoInsignia, ClaveInsignia) = AjustesTextos.Insignia(estado.Estado);
        SePuedeElegir = AjustesTextos.SePuedeIncluir(estado.Estado);
        if (!SePuedeElegir) Elegida = false;
        SePuedeDeshacer = estado.SePuedeDeshacer;
        Ubicacion = estado.Cambios.Count > 0 ? estado.Cambios[0].Ubicacion : "";
        Fuente = estado.Ajuste.Fuente ?? "";

        var lineas = new List<string>();
        if (estado.Ajuste.Ganas is string ganas) lineas.Add("Ganas: " + ganas);
        if (estado.Ajuste.Pierdes is string pierdes) lineas.Add("Pierdes: " + pierdes);
        string motivo = AjustesTextos.Motivo(estado);
        if (motivo.Length > 0) lineas.Add(motivo);
        if (SePuedeElegir && pregunta is not null)
            lineas.Add("Pide confirmación: en la vista previa saldrá sin marcar y con su aviso. Márcalo allí solo si estás de acuerdo.");
        Detalle = string.Join("\n", lineas);
    }
}
