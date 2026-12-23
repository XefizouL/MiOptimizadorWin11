using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Una tarjeta de la página de ajustes: un ajuste del catálogo, cómo está ahora en este equipo y si la persona lo incluye en
/// lo que se va a aplicar. Al volver a leer se actualiza en su sitio, así no se cierran los detalles que estaban abiertos.
/// </summary>
public sealed class AjustesTarjeta : Observable
{
    private readonly Action<AjustesTarjeta> _alCambiarIncluido;
    private EstadoAjuste _estado = EstadoAjuste.NoSeSabe;
    private string _textoInsignia = "";
    private string _claveInsignia = "InsigniaBase";
    private string _textoMotivo = "";
    private bool _motivoEsAviso;
    private bool _sePuedeIncluir;
    private bool _incluido;
    private string _textoPregunta = "";
    private bool _sePuedeDeshacer;
    private IReadOnlyList<AjustesCambio> _cambios = [];

    /// <param name="ajuste">De él solo se copian los textos: para aplicar se vuelve a sacar del catálogo.</param>
    /// <param name="alCambiarIncluido">Avisa a la página cuando la persona cambia «Incluir».</param>
    /// <param name="deshacer">Lo que hace «Deshacer (H)»: pregunta y abre la ventana de operación.</param>
    internal AjustesTarjeta(Ajuste ajuste, Action<AjustesTarjeta> alCambiarIncluido, Func<AjustesTarjeta, Task> deshacer)
    {
        Titulo = ajuste.Titulo;
        Explicacion = ajuste.Explicacion;
        Ganas = ajuste.Ganas ?? "";
        Pierdes = ajuste.Pierdes ?? "";
        Fuente = ajuste.Fuente ?? "";
        Grupo = ajuste.Grupo ?? ajuste.Titulo;
        Reinicio = ajuste.Reinicio;
        _alCambiarIncluido = alCambiarIncluido;
        DeshacerComando = new ComandoAsync(() => deshacer(this), () => SePuedeDeshacer);
    }

    public string Titulo { get; }

    /// <summary>Qué hace, con las palabras del catálogo. Va en el detalle: la tarjeta ya dice qué ganas y qué pierdes.</summary>
    public string Explicacion { get; }

    public string Ganas { get; }

    public bool HayGanas => Ganas.Length > 0;

    public string Pierdes { get; }

    public bool HayPierdes => Pierdes.Length > 0;

    /// <summary>Dónde lo explica Microsoft, en corto.</summary>
    public string Fuente { get; }

    public bool HayFuente => Fuente.Length > 0;

    /// <summary>El nombre con el que se deshace: el grupo del ajuste, o su título si va solo (como la opción H).</summary>
    public string Grupo { get; }

    /// <summary>true si no hace efecto hasta reiniciar o volver a iniciar sesión.</summary>
    public bool Reinicio { get; }

    public EstadoAjuste Estado { get => _estado; private set => Poner(ref _estado, value); }

    public string TextoInsignia { get => _textoInsignia; private set => Poner(ref _textoInsignia, value); }

    /// <summary>La clave del estilo de la insignia en Recursos/Estilos.xaml.</summary>
    public string ClaveInsignia { get => _claveInsignia; private set => Poner(ref _claveInsignia, value); }

    /// <summary>Por qué está así (protegido, no disponible, a medias…), o "".</summary>
    public string TextoMotivo
    {
        get => _textoMotivo;
        private set
        {
            if (Poner(ref _textoMotivo, value)) Avisar(nameof(HayMotivo));
        }
    }

    public bool HayMotivo => TextoMotivo.Length > 0;

    /// <summary>true si el motivo es un aviso (icono amarillo) y no solo una aclaración.</summary>
    public bool MotivoEsAviso
    {
        get => _motivoEsAviso;
        private set
        {
            if (Poner(ref _motivoEsAviso, value)) Avisar(nameof(IconoMotivo));
        }
    }

    public WpfUi.SymbolRegular IconoMotivo => MotivoEsAviso ? WpfUi.SymbolRegular.Warning24 : WpfUi.SymbolRegular.Info24;

    /// <summary>Solo lo que está pendiente o a medias se puede incluir.</summary>
    public bool SePuedeIncluir { get => _sePuedeIncluir; private set => Poner(ref _sePuedeIncluir, value); }

    /// <summary>El interruptor «Incluir». Siempre empieza apagado: lo enciende la persona.</summary>
    public bool Incluido
    {
        get => _incluido;
        set
        {
            if (Poner(ref _incluido, value && SePuedeIncluir)) _alCambiarIncluido(this);
        }
    }

    /// <summary>El aviso que la vista previa enseña antes de incluirlo, o "".</summary>
    public string TextoPregunta
    {
        get => _textoPregunta;
        private set
        {
            if (Poner(ref _textoPregunta, value)) Avisar(nameof(TienePregunta));
        }
    }

    /// <summary>true si en la vista previa saldrá sin marcar y con su aviso.</summary>
    public bool TienePregunta => TextoPregunta.Length > 0;

    /// <summary>true si el respaldo tiene guardado cómo estaba alguno de sus cambios.</summary>
    public bool SePuedeDeshacer
    {
        get => _sePuedeDeshacer;
        private set
        {
            if (Poner(ref _sePuedeDeshacer, value)) Avisar(nameof(AyudaDeshacer));
        }
    }

    public string AyudaDeshacer => SePuedeDeshacer
        ? "Lo devuelve a como estaba antes de que este programa lo cambiara, con lo que guarda el respaldo."
        : "No hay nada guardado de este ajuste en el respaldo: este programa no lo ha cambiado, o ya se deshizo.";

    /// <summary>Cada cambio técnico, para «Ver detalle técnico».</summary>
    public IReadOnlyList<AjustesCambio> Cambios { get => _cambios; private set => Poner(ref _cambios, value); }

    /// <summary>«Deshacer (H)»: solo se puede pulsar si el respaldo tiene algo guardado de este ajuste.</summary>
    public ComandoAsync DeshacerComando { get; }

    public string NombreAccesibleIncluir => $"Incluir «{Titulo}»";

    public string NombreAccesibleDeshacer => $"Deshacer «{Titulo}»";

    public string NombreAccesibleDetalle => $"Ver detalle técnico de «{Titulo}»";

    public string TextoComoDeshacer => Grupo == Titulo
        ? "Con «Deshacer (H)», aquí mismo, o con la opción H de la consola. «Revertir todo (R)» lo deshace junto con todo lo demás."
        : $"Va en el grupo «{Grupo}»: se deshace junto con los demás ajustes del grupo, porque por separado podrían dar " +
          "problemas. Con «Deshacer (H)», aquí mismo, o con la opción H de la consola.";

    /// <summary>Los identificadores de sus cambios: dos ajustes con uno en común no pueden ir juntos en un plan.</summary>
    internal HashSet<string> Ids { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Pone lo que se acaba de leer. Si ya no se puede incluir, se quita de lo elegido.</summary>
    /// <param name="pregunta">El aviso de la vista previa (Ajuste.Pregunta), leído en el hilo del motor; o null.</param>
    internal void Actualizar(EstadoDeAjuste estado, string? pregunta)
    {
        Estado = estado.Estado;
        (TextoInsignia, ClaveInsignia) = AjustesTextos.Insignia(estado.Estado);
        TextoMotivo = AjustesTextos.Motivo(estado);
        MotivoEsAviso = AjustesTextos.EsAviso(estado.Estado);
        SePuedeIncluir = AjustesTextos.SePuedeIncluir(estado.Estado);
        if (!SePuedeIncluir) PonerSinAvisar(false);
        TextoPregunta = SePuedeIncluir ? pregunta ?? "" : "";
        SePuedeDeshacer = estado.SePuedeDeshacer;
        Ids = new HashSet<string>(estado.Cambios.Select(cambio => cambio.Id), StringComparer.OrdinalIgnoreCase);
        Cambios = estado.Cambios.Select(cambio => new AjustesCambio(cambio)).ToList();
    }

    /// <summary>Cambia «Incluir» sin avisar a la página (al volver a leer o al quitar toda la selección).</summary>
    internal void PonerSinAvisar(bool incluido) => Poner(ref _incluido, incluido && SePuedeIncluir, nameof(Incluido));
}

/// <summary>Una línea de «Ver detalle técnico»: un cambio concreto, dónde está, cómo está y cómo quedará.</summary>
public sealed class AjustesCambio
{
    internal AjustesCambio(EstadoDeCambio cambio)
    {
        Ubicacion = cambio.Ubicacion;
        Alcance = cambio.EsDeUsuario ? "Ajuste de tu cuenta." : "Ajuste de todo el equipo.";
        Estado = cambio.Error is string error ? "No se ha podido leer: " + AjustesTextos.Frase(error, mayuscula: false)
            : !cambio.Existe ? "No existe en este equipo: no se toca."
            : cambio.Puesto ? "Ya está así: " + (cambio.Ahora ?? cambio.Objetivo)
            : $"Ahora: {cambio.Ahora ?? "(no se sabe)"}   →   Quedará: {cambio.Quedara ?? cambio.Objetivo}";
        Proteccion = cambio.Proteccion is string proteccion ? AjustesTextos.Frase(proteccion) : "";
        TextoRespaldo = cambio.Guardada is { } guardada
            ? $"El respaldo guarda cómo estaba antes (desde el {guardada.Fecha:d}): se puede deshacer."
            : "";
    }

    /// <summary>Dónde está, por ejemplo «HKLM\…\SystemProfile → SystemResponsiveness» o «Servicio SysMain».</summary>
    public string Ubicacion { get; }

    public string Alcance { get; }

    /// <summary>«Ahora: … → Quedará: …», «Ya está así: …» o por qué no se toca.</summary>
    public string Estado { get; }

    /// <summary>Por qué Windows no deja cambiarlo, o "".</summary>
    public string Proteccion { get; }

    public bool HayProteccion => Proteccion.Length > 0;

    public string TextoRespaldo { get; }

    public bool HayRespaldo => TextoRespaldo.Length > 0;
}
