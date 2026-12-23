using MiOptimizadorWin11.Nucleo;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// La vista previa de una operación (la primera fase de la ventana de operación): lo que el motor cambiaría en este
/// equipo, agrupado por módulo, con una casilla en cada ajuste y en cada limpieza. Solo enseña y cuenta: no lee Windows
/// ni cambia nada. Se usa siempre en el hilo de la ventana.
/// </summary>
public sealed class VistaPreviaModelo : Observable
{
    private readonly List<VistaPreviaAjuste> _ajustes = [];
    private readonly List<VistaPreviaLimpieza> _limpiezas = [];
    private bool _simulacion;
    private int _elegidos;
    private string _textoTotal = "";
    private string _textoAvisoTotal = "";

    /// <param name="plan">Lo que ha leído el motor con <c>Motor.Preparar</c>.</param>
    /// <param name="nombresDeModulo">El nombre de cada módulo del plan, leído antes en el hilo del motor.</param>
    /// <param name="motivo">Por qué no se puede cambiar nada en este equipo (<c>Motor.MotivoParaNoCambiar</c>), o null.</param>
    /// <param name="simulacion">Si la simulación está encendida.</param>
    /// <param name="yaElegido">La persona ya lo ha elegido todo en su página: todo empieza marcado.</param>
    internal VistaPreviaModelo(Plan plan, IReadOnlyDictionary<int, string> nombresDeModulo, string? motivo, bool simulacion,
        bool yaElegido = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(nombresDeModulo);
        _simulacion = simulacion;
        TextoMotivo = Limpio(motivo);

        // Los ajustes siguen el orden del plan (el del catálogo). Cada módulo sale una sola vez, donde aparece primero.
        var grupos = new List<VistaPreviaGrupo>();
        var porModulo = new Dictionary<int, List<VistaPreviaAjuste>>();
        foreach (AjustePrevisto previsto in plan.Ajustes)
        {
            // Sin cambios pendientes no hay nada que elegir: cuenta como ya puesto.
            if (previsto.Cambios.Count == 0) continue;
            var ajuste = new VistaPreviaAjuste(previsto, Recalcular, yaElegido);
            _ajustes.Add(ajuste);
            int modulo = previsto.Ajuste.Modulo;
            if (!porModulo.TryGetValue(modulo, out List<VistaPreviaAjuste>? delModulo))
            {
                delModulo = new List<VistaPreviaAjuste>();
                porModulo.Add(modulo, delModulo);
                string nombre = nombresDeModulo.TryGetValue(modulo, out string? leido) && !string.IsNullOrWhiteSpace(leido)
                    ? leido.Trim()
                    : "Otros ajustes";
                grupos.Add(new VistaPreviaGrupo(nombre, delModulo));
            }
            delModulo.Add(ajuste);
        }
        Grupos = grupos;

        foreach (LimpiezaPrevista prevista in plan.Limpiezas) _limpiezas.Add(new VistaPreviaLimpieza(prevista, Recalcular, yaElegido));
        Limpiezas = _limpiezas;
        Notas = plan.Notas.Where(nota => !string.IsNullOrWhiteSpace(nota)).Select(nota => nota.Trim()).ToList();

        int cambios = _ajustes.Sum(ajuste => ajuste.Previsto.Pendientes.Count);
        int yaPuestos = plan.YaPuestos.Count + plan.Ajustes.Sum(ajuste => ajuste.YaPuestos.Count);
        Resumen = Resumir(cambios, _ajustes.Count, _limpiezas.Count);
        ResumenYaPuestos = yaPuestos > 0
            ? $"Ya estaban como los deja esta operación, y no se tocan: {Contar(yaPuestos, "cambio", "cambios")}."
            : "";
        // Solo si algo con aviso empieza de verdad sin marcar: lo ya elegido en su página sale marcado.
        HayAvisos = !yaElegido && (_ajustes.Exists(ajuste => ajuste.HayPregunta) || _limpiezas.Exists(limpieza => limpieza.HayPregunta));
        Recalcular();
    }

    /// <summary>Los ajustes con algo pendiente, agrupados por módulo.</summary>
    public IReadOnlyList<VistaPreviaGrupo> Grupos { get; }

    /// <summary>Las limpiezas que tienen algo que hacer en este equipo.</summary>
    public IReadOnlyList<VistaPreviaLimpieza> Limpiezas { get; }

    /// <summary>Lo que no hace falta tocar o no se puede en este equipo, y por qué. Se enseña en gris.</summary>
    public IReadOnlyList<string> Notas { get; }

    public bool HayLimpiezas => _limpiezas.Count > 0;

    public bool HayNotas => Notas.Count > 0;

    /// <summary>El mismo título que usa la consola para estas notas, con cuántas hay.</summary>
    public string TituloNotas => $"No hace falta tocar o no se puede en este equipo ({Notas.Count})";

    /// <summary>true si hay al menos una casilla. Si no, no queda nada por cambiar.</summary>
    public bool HayAlgoQueElegir => _ajustes.Count + _limpiezas.Count > 0;

    /// <summary>Por ejemplo, «Pendiente en tu equipo: 12 cambios en 8 ajustes y 2 limpiezas.».</summary>
    public string Resumen { get; }

    /// <summary>Cuántos cambios ya estaban como los deja la operación, o vacío si ninguno.</summary>
    public string ResumenYaPuestos { get; }

    public bool HayYaPuestos => ResumenYaPuestos.Length > 0;

    /// <summary>Algún ajuste o limpieza trae un aviso y por eso empieza sin marcar (nunca si ya se eligió en su página).</summary>
    public bool HayAvisos { get; }

    /// <summary>Qué hacer con las casillas, en una o dos frases.</summary>
    public string Indicaciones
    {
        get
        {
            string primera = Simulacion
                ? "Marca lo que quieras probar: con la simulación encendida no se cambia nada."
                : "Marca lo que quieras aplicar: hasta que pulses «Aplicar» no se cambia nada.";
            return HayAvisos ? primera + " Lo que lleva un aviso empieza sin marcar; léelo antes de elegirlo." : primera;
        }
    }

    /// <summary>Si la simulación está encendida: entonces el botón dice «Simular» y no se escribe nada.</summary>
    public bool Simulacion
    {
        get => _simulacion;
        private set
        {
            if (!Poner(ref _simulacion, value)) return;
            Avisar(nameof(Indicaciones));
            Avisar(nameof(TituloMotivo));
            Avisar(nameof(MensajeMotivo));
            Avisar(nameof(GravedadMotivo));
            Recalcular();
        }
    }

    /// <summary>Por qué no se puede cambiar nada en este equipo (por ejemplo, porque no es Windows 11), o vacío.</summary>
    public string TextoMotivo { get; }

    public bool HayMotivo => TextoMotivo.Length > 0;

    public string TituloMotivo => Simulacion ? "En este equipo solo se puede simular." : "No se puede aplicar en este equipo.";

    public string MensajeMotivo => Simulacion
        ? TextoMotivo
        : TextoMotivo + " Si quieres ver qué haría, cierra esta ventana y enciende «Modo simulación».";

    /// <summary>Con la simulación encendida es solo información: el motor termina la simulación sin llegar a ese freno.</summary>
    public WpfUi.InfoBarSeverity GravedadMotivo => Simulacion ? WpfUi.InfoBarSeverity.Informational : WpfUi.InfoBarSeverity.Error;

    /// <summary>Cuántas casillas hay marcadas (ajustes más limpiezas).</summary>
    public int Elegidos { get => _elegidos; private set => Poner(ref _elegidos, value); }

    public bool HayAlgoElegido => Elegidos > 0;

    /// <summary>
    /// Si se puede pulsar «Aplicar» o «Simular»: hay algo marcado y, sin simulación, el equipo admite cambios.
    /// </summary>
    public bool PuedeAplicar => HayAlgoElegido && (Simulacion || !HayMotivo);

    /// <summary>«Aplicar (3)» o, con la simulación encendida, «Simular (3)».</summary>
    public string TextoBotonPrincipal => (Simulacion ? "Simular" : "Aplicar") + $" ({Elegidos})";

    /// <summary>El total de lo marcado, con el mismo texto que la consola; por ejemplo, «Se aplicarán: 3 cambios y 1 limpieza.».</summary>
    public string TextoTotal { get => _textoTotal; private set => Poner(ref _textoTotal, value); }

    /// <summary>Lo que conviene saber de lo marcado: copia para deshacer, limpiezas sin vuelta atrás, reinicio.</summary>
    public string TextoAvisoTotal
    {
        get => _textoAvisoTotal;
        private set
        {
            if (Poner(ref _textoAvisoTotal, value)) Avisar(nameof(HayAvisoTotal));
        }
    }

    public bool HayAvisoTotal => TextoAvisoTotal.Length > 0;

    /// <summary>Los ajustes marcados, en el orden del plan, que es en el que el motor los aplica.</summary>
    internal List<AjustePrevisto> AjustesElegidos() =>
        _ajustes.Where(ajuste => ajuste.Incluido).Select(ajuste => ajuste.Previsto).ToList();

    /// <summary>Las limpiezas marcadas, en el orden del plan.</summary>
    internal List<LimpiezaPrevista> LimpiezasElegidas() =>
        _limpiezas.Where(limpieza => limpieza.Incluida).Select(limpieza => limpieza.Prevista).ToList();

    /// <summary>La simulación ha cambiado desde que se preparó la vista previa: se actualizan los textos y el botón.</summary>
    internal void CambiarSimulacion(bool simulacion) => Simulacion = simulacion;

    /// <summary>Vuelve a contar lo marcado. Lo llaman las casillas cada vez que cambian.</summary>
    private void Recalcular()
    {
        List<AjustePrevisto> ajustes = AjustesElegidos();
        List<LimpiezaPrevista> limpiezas = LimpiezasElegidas();
        Elegidos = ajustes.Count + limpiezas.Count;

        // Motor.Total solo cuenta lo elegido (no lee Windows), así que se puede usar aquí, en el hilo de la ventana.
        string total = Motor.Total(ajustes, limpiezas);
        TextoTotal = Elegidos == 0
            ? "No has marcado nada."
            : (Simulacion ? "Se simularán: " : "Se aplicarán: ") + total + ".";

        var avisos = new List<string>();
        if (Simulacion)
        {
            avisos.Add("Es una simulación: no se cambiará nada.");
        }
        else if (Elegidos == 0)
        {
            avisos.Add("Marca al menos una casilla para poder aplicar.");
        }
        else
        {
            if (ajustes.Count > 0) avisos.Add("Antes se guarda cómo estaba todo, para poder deshacer los ajustes.");
            if (_limpiezas.Exists(limpieza => limpieza.Incluida && limpieza.SinVueltaAtras))
                avisos.Add("Alguna limpieza marcada no se puede deshacer.");
            if (_ajustes.Exists(ajuste => ajuste.Incluido && ajuste.Reinicio))
                avisos.Add("Algún cambio necesita reiniciar el equipo.");
        }
        TextoAvisoTotal = string.Join(" ", avisos);

        Avisar(nameof(HayAlgoElegido));
        Avisar(nameof(PuedeAplicar));
        Avisar(nameof(TextoBotonPrincipal));
    }

    private static string Resumir(int cambios, int ajustes, int limpiezas)
    {
        var partes = new List<string>();
        if (ajustes > 0) partes.Add($"{Contar(cambios, "cambio", "cambios")} en {Contar(ajustes, "ajuste", "ajustes")}");
        if (limpiezas > 0) partes.Add(Contar(limpiezas, "limpieza", "limpiezas"));
        return partes.Count == 0
            ? "No queda nada por cambiar: todo está ya como lo deja esta operación."
            : "Pendiente en tu equipo: " + string.Join(" y ", partes) + ".";
    }

    private static string Contar(int cuantos, string uno, string varios) => cuantos == 1 ? $"1 {uno}" : $"{cuantos} {varios}";

    private static string Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? "" : texto.Trim();
}

/// <summary>Los ajustes de un mismo módulo dentro de la vista previa.</summary>
public sealed class VistaPreviaGrupo
{
    internal VistaPreviaGrupo(string nombre, IReadOnlyList<VistaPreviaAjuste> ajustes)
    {
        Nombre = nombre;
        Ajustes = ajustes;
    }

    /// <summary>Por ejemplo, «MÓDULO 2 · Apps sobrantes, publicidad e IA».</summary>
    public string Nombre { get; }

    public IReadOnlyList<VistaPreviaAjuste> Ajustes { get; }
}

/// <summary>Un ajuste de la vista previa, con su casilla.</summary>
public sealed class VistaPreviaAjuste : Observable
{
    private readonly Action _alCambiar;
    private bool _incluido;

    /// <param name="alCambiar">Se llama cada vez que se marca o se desmarca la casilla.</param>
    /// <param name="yaElegido">La persona ya lo ha elegido en su página: empieza marcado aunque tenga pregunta.</param>
    internal VistaPreviaAjuste(AjustePrevisto previsto, Action alCambiar, bool yaElegido = false)
    {
        Previsto = previsto;
        _alCambiar = alCambiar;
        Ajuste ajuste = previsto.Ajuste;
        Titulo = previsto.Titulo;
        Explicacion = Limpio(ajuste.Explicacion);
        Ganas = Limpio(ajuste.Ganas);
        Pierdes = Limpio(ajuste.Pierdes);
        Fuente = Limpio(ajuste.Fuente);
        Pregunta = Limpio(previsto.Pregunta);
        Reinicio = ajuste.Reinicio;
        Cambios = previsto.Cambios.Select(cambio => new VistaPreviaCambio(cambio.Ubicacion, cambio.Ahora, cambio.Quedara)).ToList();
        // Lo que la consola pregunta antes de incluir empieza sin marcar (es lo que pasa allí cuando nadie contesta), salvo
        // que la persona ya lo haya elegido en su página: entonces sale marcado y la pregunta queda como aviso.
        _incluido = yaElegido || Pregunta.Length == 0;
    }

    /// <summary>El ajuste del plan, tal como lo necesita el motor para aplicarlo.</summary>
    internal AjustePrevisto Previsto { get; }

    public string Titulo { get; }

    public string Explicacion { get; }

    /// <summary>Qué ganas con este ajuste, o vacío.</summary>
    public string Ganas { get; }

    public bool HayGanas => Ganas.Length > 0;

    /// <summary>Qué pierdes o qué riesgo tiene, o vacío.</summary>
    public string Pierdes { get; }

    public bool HayPierdes => Pierdes.Length > 0;

    /// <summary>Dónde lo explica Microsoft, o vacío.</summary>
    public string Fuente { get; }

    public bool HayFuente => Fuente.Length > 0;

    /// <summary>El aviso que la consola enseña antes de preguntar «¿Lo incluyo?», o vacío.</summary>
    public string Pregunta { get; }

    public bool HayPregunta => Pregunta.Length > 0;

    /// <summary>true si no hace efecto hasta reiniciar o volver a iniciar sesión.</summary>
    public bool Reinicio { get; }

    /// <summary>Cada cambio técnico pendiente: dónde, cómo está y cómo quedará.</summary>
    public IReadOnlyList<VistaPreviaCambio> Cambios { get; }

    public string TextoDetalle => Cambios.Count == 1
        ? "Ver detalle técnico (1 cambio)"
        : $"Ver detalle técnico ({Cambios.Count} cambios)";

    /// <summary>Si se aplica. Lo cambia la casilla.</summary>
    public bool Incluido
    {
        get => _incluido;
        set
        {
            if (Poner(ref _incluido, value)) _alCambiar();
        }
    }

    private static string Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? "" : texto.Trim();
}

/// <summary>Un cambio técnico de un ajuste, para «Ver detalle técnico».</summary>
public sealed class VistaPreviaCambio
{
    internal VistaPreviaCambio(string ubicacion, string ahora, string quedara)
    {
        Ubicacion = ubicacion;
        Ahora = ahora;
        Quedara = quedara;
    }

    /// <summary>Dónde está lo que se cambia (por ejemplo, una clave del Registro o un servicio).</summary>
    public string Ubicacion { get; }

    /// <summary>Cómo está ahora.</summary>
    public string Ahora { get; }

    /// <summary>Cómo quedará después de aplicarlo.</summary>
    public string Quedara { get; }

    /// <summary>«Ubicación: ahora → quedará», en una línea.</summary>
    public string Texto => $"{Ubicacion}: {Ahora} → {Quedara}";
}

/// <summary>Una limpieza de la vista previa, con su casilla.</summary>
public sealed class VistaPreviaLimpieza : Observable
{
    /// <summary>Con más líneas de detalle que estas, el resto va dentro de «Ver el resto».</summary>
    private const int LineasALaVista = 4;

    private readonly Action _alCambiar;
    private bool _incluida;

    /// <param name="alCambiar">Se llama cada vez que se marca o se desmarca la casilla.</param>
    /// <param name="yaElegida">La persona ya la ha elegido en la página Limpieza: empieza marcada.</param>
    internal VistaPreviaLimpieza(LimpiezaPrevista prevista, Action alCambiar, bool yaElegida = false)
    {
        Prevista = prevista;
        _alCambiar = alCambiar;
        Titulo = prevista.Titulo;
        Pregunta = Limpio(prevista.Accion.Pregunta);
        SinVueltaAtras = prevista.Accion.SinVueltaAtras;

        List<string> lineas = prevista.Detalle.Where(linea => !string.IsNullOrWhiteSpace(linea)).Select(linea => linea.Trim()).ToList();
        // Si solo sobraría una línea, se enseña entera: no merece la pena esconderla.
        bool partir = lineas.Count > LineasALaVista + 1;
        Detalle = partir ? lineas.Take(LineasALaVista).ToList() : lineas;
        MasDetalle = partir ? lineas.Skip(LineasALaVista).ToList() : new List<string>();

        // Igual que los ajustes: si la consola pregunta antes de hacerla, empieza sin marcar, salvo que ya se haya elegido.
        _incluida = yaElegida || Pregunta.Length == 0;
    }

    /// <summary>La limpieza del plan, tal como la necesita el motor.</summary>
    internal LimpiezaPrevista Prevista { get; }

    public string Titulo { get; }

    /// <summary>Lo que haría, con los tamaños: las mismas líneas que la vista previa de la consola.</summary>
    public IReadOnlyList<string> Detalle { get; }

    /// <summary>Las líneas que no caben a la vista.</summary>
    public IReadOnlyList<string> MasDetalle { get; }

    public bool HayMasDetalle => MasDetalle.Count > 0;

    public string TextoMasDetalle => $"Ver el resto ({MasDetalle.Count} más)";

    /// <summary>El aviso que la consola enseña antes de preguntar «¿Lo incluyo?», o vacío.</summary>
    public string Pregunta { get; }

    public bool HayPregunta => Pregunta.Length > 0;

    /// <summary>true si borra algo que no vuelve (la consola le pone «no se puede deshacer»).</summary>
    public bool SinVueltaAtras { get; }

    /// <summary>Si se hace. Lo cambia la casilla.</summary>
    public bool Incluida
    {
        get => _incluida;
        set
        {
            if (Poner(ref _incluida, value)) _alCambiar();
        }
    }

    private static string Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? "" : texto.Trim();
}
