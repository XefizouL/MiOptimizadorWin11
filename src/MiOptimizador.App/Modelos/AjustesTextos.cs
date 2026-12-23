using MiOptimizadorWin11.Modulos;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>Textos e insignias que comparten las tarjetas de la página de ajustes. Solo arma textos: no lee nada.</summary>
internal static class AjustesTextos
{
    /// <summary>
    /// El texto de la insignia de un estado y la clave de su estilo en Recursos/Estilos.xaml. El texto sale del motor
    /// (EstadoAjustes.Nombre), el mismo que usa --estado: así la ventana y la consola llaman igual a cada estado.
    /// </summary>
    public static (string Texto, string Clave) Insignia(EstadoAjuste estado) => (EstadoAjustes.Nombre(estado), estado switch
    {
        EstadoAjuste.YaAplicado => "InsigniaYaAplicado",
        EstadoAjuste.Pendiente => "InsigniaPendiente",
        EstadoAjuste.AMedias => "InsigniaAMedias",
        EstadoAjuste.ProtegidoPorWindows => "InsigniaProtegido",
        EstadoAjuste.NoSeOfrece or EstadoAjuste.NoDisponibleAqui => "InsigniaNoDisponible",
        _ => "InsigniaBase",
    });

    /// <summary>Solo lo que falta por poner (entero o en parte) se puede incluir en lo que se va a aplicar.</summary>
    public static bool SePuedeIncluir(EstadoAjuste estado) => estado is EstadoAjuste.Pendiente or EstadoAjuste.AMedias;

    /// <summary>true si el motivo es un aviso (icono amarillo) y no solo una aclaración.</summary>
    public static bool EsAviso(EstadoAjuste estado) =>
        estado is EstadoAjuste.ProtegidoPorWindows or EstadoAjuste.AMedias or EstadoAjuste.NoSeSabe;

    /// <summary>Por qué está así, en una o dos frases para la tarjeta. "" si no hace falta explicarlo.</summary>
    public static string Motivo(EstadoDeAjuste estado) => estado.Estado switch
    {
        EstadoAjuste.ProtegidoPorWindows => Frase(estado.Motivo ?? "Windows no deja que otros programas lo cambien"),
        EstadoAjuste.NoSeOfrece =>
            "No se ofrece en este equipo: " + Frase(estado.Motivo ?? "no conviene o no sirve aquí", mayuscula: false),
        EstadoAjuste.NoDisponibleAqui => "Este equipo no tiene lo que cambia este ajuste, así que no se toca." +
            (estado.Motivo is string error ? " Una parte no se ha podido leer: " + Frase(error, mayuscula: false) : ""),
        EstadoAjuste.NoSeSabe => "No se ha podido leer cómo está" +
            (estado.Motivo is string fallo ? ": " + Frase(fallo, mayuscula: false) : "."),
        EstadoAjuste.AMedias =>
            $"Ya están puestos {estado.Puestos} de sus {estado.Existentes} cambios. Si lo incluyes, se pone el resto.",
        _ => "",
    };

    /// <summary>La frase con mayúscula al principio (si se pide) y con punto al final.</summary>
    public static string Frase(string texto, bool mayuscula = true)
    {
        string frase = texto.Trim();
        if (frase.Length == 0) return "";
        if (mayuscula) frase = char.ToUpperInvariant(frase[0]) + frase[1..];
        return frase[^1] is '.' or '!' or '?' or '…' ? frase : frase + ".";
    }

    /// <summary>Por ejemplo, «1 pendiente» o «3 pendientes».</summary>
    public static string Contar(int cuantos, string uno, string varios) => $"{cuantos} {(cuantos == 1 ? uno : varios)}";

    /// <summary>El icono de cada módulo del catálogo, para las cabeceras de grupo.</summary>
    public static WpfUi.SymbolRegular IconoDelModulo(int modulo) => modulo switch
    {
        2 => WpfUi.SymbolRegular.Apps24,
        3 => WpfUi.SymbolRegular.Eye24,
        4 => WpfUi.SymbolRegular.Power24,
        5 => WpfUi.SymbolRegular.Games24,
        6 => WpfUi.SymbolRegular.Storage24,
        _ => WpfUi.SymbolRegular.Options24,
    };
}
