using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Servicios;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Un punto de la auditoría de seguridad tal como lo enseña la página: estado, explicación, consejo y la página de
/// Windows donde se cambia. Esta página nunca cambia nada: como mucho abre esa página oficial.
/// </summary>
public sealed class SeguridadPunto : Observable
{
    // Estos dos puntos llegan como una lista de líneas de texto: la primera explica y el resto es la lista.
    private const string TituloPuertos = "Puertos abiertos";
    private const string TituloInicio = "Programas de inicio";

    private readonly string? _enlace;
    private bool _abierto;

    internal SeguridadPunto(PuntoSeguridad punto)
    {
        Titulo = punto.Titulo;
        Resumen = punto.Resumen;
        Color = ColorDe(punto.Estado);
        Etiqueta = punto.Estado switch
        {
            Semaforo.Verde => "Bien",
            Semaforo.Amarillo => "A revisar",
            Semaforo.Rojo => "Riesgo",
            Semaforo.Info => "Información",
            _ => "Sin datos",
        };
        Icono = punto.Estado switch
        {
            Semaforo.Verde => WpfUi.SymbolRegular.CheckmarkCircle24,
            Semaforo.Amarillo => WpfUi.SymbolRegular.Warning24,
            Semaforo.Rojo => WpfUi.SymbolRegular.ErrorCircle24,
            Semaforo.Info => WpfUi.SymbolRegular.Info24,
            _ => WpfUi.SymbolRegular.QuestionCircle24,
        };

        bool esLista = (punto.Titulo == TituloPuertos || punto.Titulo == TituloInicio) && punto.Detalle.Count > 1;
        var parrafos = new List<string>();
        var lista = new List<SeguridadLinea>();
        for (int i = 0; i < punto.Detalle.Count; i++)
        {
            string linea = punto.Detalle[i];
            if (string.IsNullOrWhiteSpace(linea)) continue;
            if (esLista && i > 0) lista.Add(SeguridadLinea.Desde(linea));
            else parrafos.Add(linea);
        }
        Parrafos = parrafos;
        Lista = lista;

        Consejo = string.IsNullOrWhiteSpace(punto.Consejo) ? "" : punto.Consejo;

        // Solo se abren páginas oficiales de Windows (Configuración y Seguridad de Windows).
        if (punto.Enlace is string enlace
            && (enlace.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)
                || enlace.StartsWith("windowsdefender:", StringComparison.OrdinalIgnoreCase)))
        {
            _enlace = enlace;
            TextoEnlace = string.IsNullOrWhiteSpace(punto.TextoEnlace) ? enlace : punto.TextoEnlace;
        }
        else
        {
            TextoEnlace = "";
        }
        Abrir = new ComandoAsync(AbrirAsync, () => _enlace is not null);

        // Lo que tiene riesgo empieza desplegado: es lo primero que hay que mirar.
        _abierto = Color == SeguridadColor.Rojo;
    }

    public string Titulo { get; }

    /// <summary>La frase corta que dice cómo está.</summary>
    public string Resumen { get; }

    public SeguridadColor Color { get; }

    /// <summary>El estado en palabras («Bien», «A revisar»…), para no depender solo del color.</summary>
    public string Etiqueta { get; }

    public WpfUi.SymbolRegular Icono { get; }

    /// <summary>Lo que se ha visto, en frases.</summary>
    public IReadOnlyList<string> Parrafos { get; }

    public bool HayParrafos => Parrafos.Count > 0;

    /// <summary>Los puertos abiertos o los programas de inicio, uno por línea.</summary>
    public IReadOnlyList<SeguridadLinea> Lista { get; }

    public bool HayLista => Lista.Count > 0;

    /// <summary>Qué hacer, o vacío si no hace falta nada.</summary>
    public string Consejo { get; }

    public bool HayConsejo => Consejo.Length > 0;

    /// <summary>Dónde está en Windows, por ejemplo «Seguridad de Windows &gt; Protección antivirus y contra amenazas».</summary>
    public string TextoEnlace { get; }

    public bool HayEnlace => _enlace is not null;

    /// <summary>true si al desplegarlo no hay nada más que enseñar.</summary>
    public bool SinMasDetalles => !HayParrafos && !HayLista && !HayConsejo && !HayEnlace;

    /// <summary>Lo que lee un lector de pantalla para este punto.</summary>
    public string NombreAccesible => $"{Titulo}: {Etiqueta}. {Resumen}";

    public string NombreBotonAbrir => "Abrir en Windows: " + TextoEnlace;

    /// <summary>Si el detalle está desplegado.</summary>
    public bool Abierto
    {
        get => _abierto;
        set => Poner(ref _abierto, value);
    }

    /// <summary>Abre la página oficial de Windows de este punto, como la persona que usa el equipo.</summary>
    public ComandoAsync Abrir { get; }

    internal static SeguridadColor ColorDe(Semaforo estado) => estado switch
    {
        Semaforo.Verde => SeguridadColor.Verde,
        Semaforo.Amarillo => SeguridadColor.Amarillo,
        Semaforo.Rojo => SeguridadColor.Rojo,
        _ => SeguridadColor.Gris,
    };

    private async Task AbrirAsync()
    {
        if (_enlace is not string enlace) return;
        try
        {
            await Task.Run(() => Plataforma.Herramientas.Abrir(enlace));
        }
        catch (Exception e)
        {
            Bitacora.Escribir($"Seguridad: no se ha podido abrir {enlace}: {e.GetType().Name}: {e.Message}");
            ServiciosUi.Avisar("No se ha podido abrir la página de Windows", $"Ábrela a mano: {TextoEnlace}.",
                WpfUi.ControlAppearance.Caution, WpfUi.SymbolRegular.Warning24);
        }
    }
}

/// <summary>Una línea de una lista (un puerto abierto o un programa de inicio), con el color que le da la auditoría.</summary>
public sealed class SeguridadLinea
{
    internal SeguridadLinea(string texto, SeguridadColor color)
    {
        Texto = texto;
        Color = color;
    }

    public string Texto { get; }

    public SeguridadColor Color { get; }

    /// <summary>
    /// La auditoría marca así lo que hay que mirar: «RIESGO: …» y «REVISAR: …» en los programas de inicio, y «no es de
    /// Windows» en los puertos. Lo demás va en gris (información).
    /// </summary>
    internal static SeguridadLinea Desde(string texto)
    {
        if (texto.StartsWith(InformeSeguridad.Etiqueta(Semaforo.Rojo) + ":", StringComparison.Ordinal))
            return new SeguridadLinea(texto, SeguridadColor.Rojo);
        if (texto.StartsWith(InformeSeguridad.Etiqueta(Semaforo.Amarillo) + ":", StringComparison.Ordinal)
            || texto.Contains(": no es de Windows.", StringComparison.Ordinal))
            return new SeguridadLinea(texto, SeguridadColor.Amarillo);
        return new SeguridadLinea(texto, SeguridadColor.Gris);
    }
}
