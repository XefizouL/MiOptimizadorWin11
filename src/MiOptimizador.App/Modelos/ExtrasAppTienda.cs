using MiOptimizadorWin11.Modulos;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Una de las apps que ofrece la opción T de la consola: si la tienes o no, y los botones para abrir su página oficial
/// de Microsoft Store (o la de la web, si la Tienda no se abre).
/// </summary>
public sealed class ExtrasAppTienda : Observable
{
    private bool? _laTienes;
    private string _textoResultado = "";
    private bool _resultadoEsAviso;

    /// <param name="abrir">Abre su página en Microsoft Store.</param>
    /// <param name="abrirEnLaWeb">Abre su página en el navegador.</param>
    /// <param name="puede">Si ahora se puede pulsar «Abrir en Microsoft Store».</param>
    internal ExtrasAppTienda(AppOpcional datos, Func<ExtrasAppTienda, Task> abrir, Func<ExtrasAppTienda, Task> abrirEnLaWeb,
        Func<bool> puede)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(abrir);
        ArgumentNullException.ThrowIfNull(abrirEnLaWeb);
        Datos = datos;
        Abrir = new ComandoAsync(() => abrir(this), puede);
        AbrirEnLaWeb = new ComandoAsync(() => abrirEnLaWeb(this));
    }

    /// <summary>La app tal como la conoce el motor (nombre, paquete y número de su ficha en la Tienda).</summary>
    internal AppOpcional Datos { get; }

    /// <summary>Su página en la web de Microsoft Store: la misma que da la consola si la Tienda no se abre.</summary>
    internal string DireccionWeb => "https://apps.microsoft.com/detail/" + Datos.Ficha;

    public string Nombre => Datos.Nombre;

    /// <summary>Microsoft ya no la ofrece: su página se abre, pero puede que no deje instalarla.</summary>
    public bool Retirada => Datos.Retirada;

    /// <summary>true si la tienes, false si no, null si todavía no se sabe (o no se ha podido saber).</summary>
    public bool? LaTienes => _laTienes;

    public bool SiLaTienes => _laTienes == true;

    public bool NoLaTienes => _laTienes == false;

    /// <summary>Lo que ha pasado al pulsar el botón (por ejemplo, qué escribir en el navegador si no aparece).</summary>
    public string TextoResultado => _textoResultado;

    public bool HayResultado => _textoResultado.Length > 0;

    /// <summary>true si el resultado es un aviso (la Tienda no se ha podido abrir).</summary>
    public bool ResultadoEsAviso => _resultadoEsAviso;

    public ComandoAsync Abrir { get; }

    public ComandoAsync AbrirEnLaWeb { get; }

    internal void PonerEstado(bool? laTienes)
    {
        if (_laTienes == laTienes) return;
        _laTienes = laTienes;
        Avisar(nameof(LaTienes));
        Avisar(nameof(SiLaTienes));
        Avisar(nameof(NoLaTienes));
    }

    internal void PonerResultado(string texto, bool esAviso)
    {
        _textoResultado = texto;
        _resultadoEsAviso = esAviso;
        Avisar(nameof(TextoResultado));
        Avisar(nameof(HayResultado));
        Avisar(nameof(ResultadoEsAviso));
    }
}
