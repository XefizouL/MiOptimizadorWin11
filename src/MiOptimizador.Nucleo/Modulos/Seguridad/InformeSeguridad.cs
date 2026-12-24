using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Cómo está cada punto de la auditoría de seguridad, como un semáforo.</summary>
internal enum Semaforo
{
    /// <summary>Bien: no hace falta hacer nada.</summary>
    Verde,

    /// <summary>Conviene revisarlo, pero no es un peligro inmediato.</summary>
    Amarillo,

    /// <summary>Un riesgo real que conviene arreglar.</summary>
    Rojo,

    /// <summary>Solo para saberlo: no cuenta en la puntuación.</summary>
    Info,

    /// <summary>No se ha podido comprobar en este equipo: no cuenta en la puntuación.</summary>
    SinDatos,
}

/// <summary>Una comprobación de la auditoría, ya explicada con palabras sencillas.</summary>
/// <param name="Area">Uno de los grupos de <see cref="Auditoria.Areas"/>, en ese orden.</param>
/// <param name="Resumen">Una frase que dice cómo está.</param>
/// <param name="Detalle">Los datos que se han leído, uno por línea.</param>
/// <param name="Consejo">Qué hacer, o null si no hace falta nada.</param>
/// <param name="Enlace">Página de Windows donde se mira o se cambia (ms-settings: o windowsdefender:), o null si no hay.</param>
/// <param name="TextoEnlace">Cómo se llega a esa página a mano, por ejemplo «Configuración › Windows Update».</param>
internal sealed record PuntoSeguridad(string Area, string Titulo, Semaforo Estado, string Resumen,
    IReadOnlyList<string> Detalle, string? Consejo, string? Enlace, string? TextoEnlace);

/// <summary>El resultado de la auditoría de seguridad. Se puede guardar sin datos personales.</summary>
/// <param name="Windows">Qué Windows es, en una línea.</param>
internal sealed record InformeSeguridad(DateTime Fecha, string Windows, IReadOnlyList<PuntoSeguridad> Puntos)
{
    private const string MarcaPerfil = "%USERPROFILE%";

    public int Verdes => Contar(Semaforo.Verde);

    public int Amarillos => Contar(Semaforo.Amarillo);

    public int Rojos => Contar(Semaforo.Rojo);

    /// <summary>Los puntos que no se han podido comprobar.</summary>
    public int SinComprobar => Contar(Semaforo.SinDatos);

    /// <summary>
    /// De 0 a 100: round(100 × (verdes + 0,5 × amarillos) / (verdes + amarillos + rojos)), con el redondeo de siempre
    /// (12,5 → 13). Los informativos y los que no se han podido comprobar no cuentan. null si no hay ninguno calificado.
    /// </summary>
    public int? Puntuacion
    {
        get
        {
            int calificados = Verdes + Amarillos + Rojos;
            if (calificados == 0) return null;
            return (int)Math.Round(100.0 * (Verdes + 0.5 * Amarillos) / calificados, MidpointRounding.AwayFromZero);
        }
    }

    /// <summary>La puntuación y la cuenta de cada color, en una línea.</summary>
    public string TextoPuntuacion()
    {
        string cuenta = $"{Verdes} bien, {Amarillos} a revisar, {Rojos} con riesgo";
        if (SinComprobar > 0) cuenta += $", {SinComprobar} sin poder comprobar";
        return Puntuacion is int puntos ? $"{puntos} de 100 ({cuenta})" : $"sin calificar ({cuenta})";
    }

    /// <summary>Cómo se llama cada color en los textos.</summary>
    public static string Etiqueta(Semaforo estado) => estado switch
    {
        Semaforo.Verde => "BIEN",
        Semaforo.Amarillo => "REVISAR",
        Semaforo.Rojo => "RIESGO",
        Semaforo.Info => "INFORMACIÓN",
        _ => "SIN DATOS",
    };

    /// <summary>El informe en texto normal, para guardarlo como .txt. Sin el nombre del equipo ni el de la cuenta.</summary>
    public string ComoTexto()
    {
        var texto = new StringBuilder();
        texto.AppendLine("AUDITORÍA DE SEGURIDAD (solo lectura: no cambia nada)");
        texto.AppendLine("Fecha: " + Fecha.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
        texto.AppendLine("Windows: " + QuitarDatosPersonales(Windows));
        texto.AppendLine("Puntuación: " + TextoPuntuacion());
        string? area = null;
        foreach (PuntoSeguridad punto in Puntos)
        {
            if (punto.Area != area)
            {
                area = punto.Area;
                texto.AppendLine();
                texto.AppendLine($"== {area.ToUpperInvariant()} ==");
            }
            texto.AppendLine();
            texto.AppendLine($"[{Etiqueta(punto.Estado)}] {QuitarDatosPersonales(punto.Titulo)}: {QuitarDatosPersonales(punto.Resumen)}");
            foreach (string linea in punto.Detalle) texto.AppendLine("   - " + QuitarDatosPersonales(linea));
            if (punto.Consejo is string consejo) texto.AppendLine("   Consejo: " + QuitarDatosPersonales(consejo));
            if (punto.Enlace is string enlace) texto.AppendLine($"   Dónde se mira: {punto.TextoEnlace ?? enlace} ({enlace})");
        }
        texto.AppendLine();
        texto.AppendLine(NotaPrivacidad);
        return texto.ToString();
    }

    /// <summary>El informe en Markdown, para guardarlo como .md. Sin el nombre del equipo ni el de la cuenta.</summary>
    public string ComoMarkdown()
    {
        var texto = new StringBuilder();
        texto.AppendLine("# Auditoría de seguridad");
        texto.AppendLine();
        texto.AppendLine("Solo lectura: no ha cambiado nada en el equipo.");
        texto.AppendLine();
        texto.AppendLine("- **Fecha:** " + Fecha.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
        texto.AppendLine("- **Windows:** " + Md(Windows));
        texto.AppendLine("- **Puntuación:** " + Md(TextoPuntuacion()));
        string? area = null;
        foreach (PuntoSeguridad punto in Puntos)
        {
            if (punto.Area != area)
            {
                area = punto.Area;
                texto.AppendLine();
                texto.AppendLine("## " + Md(area));
            }
            texto.AppendLine();
            texto.AppendLine($"### {Md(punto.Titulo)}: {Etiqueta(punto.Estado)}");
            texto.AppendLine();
            texto.AppendLine(Md(punto.Resumen));
            if (punto.Detalle.Count > 0) texto.AppendLine();
            foreach (string linea in punto.Detalle) texto.AppendLine("- " + Md(linea));
            if (punto.Consejo is string consejo)
            {
                texto.AppendLine();
                texto.AppendLine("**Consejo:** " + Md(consejo));
            }
            if (punto.Enlace is string enlace)
            {
                texto.AppendLine();
                texto.AppendLine($"**Dónde se mira:** {Md(punto.TextoEnlace ?? enlace)} (`{enlace}`)");
            }
        }
        texto.AppendLine();
        texto.AppendLine("---");
        texto.AppendLine();
        texto.AppendLine(Md(NotaPrivacidad));
        return texto.ToString();
    }

    private const string NotaPrivacidad = "Este informe no lleva el nombre del equipo ni el de tu cuenta: tu carpeta " +
        "personal aparece como " + MarcaPerfil + ".";

    /// <summary>
    /// Quita lo que identifica a la persona o al equipo: la carpeta personal pasa a ser %USERPROFILE%, las de otras
    /// cuentas «(otra cuenta)», el nombre del equipo «(este equipo)» y el de la cuenta «(tu cuenta)».
    /// </summary>
    internal static string QuitarDatosPersonales(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return texto;

        // 1. La carpeta personal, escrita entera (con cualquier mezcla de mayúsculas y minúsculas).
        foreach (string perfil in Perfiles())
        {
            texto = Regex.Replace(texto, Regex.Escape(perfil) + @"(?![\p{L}\p{N}_\-])", MarcaPerfil,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        // 2. Cualquier otra carpeta de C:\Users\<nombre> (por ejemplo, la de otra cuenta o la de nombre corto NOMBRE~1).
        texto = OtrasCuentas.Replace(texto, encontrado =>
        {
            string nombre = encontrado.Groups["nombre"].Value;
            return CarpetasComunes.Contains(nombre)
                ? encontrado.Value
                : encontrado.Groups["inicio"].Value + "(otra cuenta)";
        });

        // 3. El nombre del equipo y el de la cuenta, como palabras sueltas.
        if (NombreDelEquipo() is string equipo)
            texto = CambiarPalabra(texto, equipo, "(este equipo)", RegexOptions.IgnoreCase);
        foreach (string cuenta in NombresDeCuenta())
            texto = CambiarPalabra(texto, cuenta, "(tu cuenta)", RegexOptions.None);
        return texto;
    }

    private static readonly Regex OtrasCuentas = new(
        @"(?<inicio>\b[A-Za-z]:\\Users\\)(?<nombre>[^\\/:*?""<>|\r\n]+(?=\\)|[^\\/:*?""<>|\r\n\s]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Carpetas de C:\Users que no son de nadie en concreto.</summary>
    private static readonly HashSet<string> CarpetasComunes =
        new(["Public", "Default", "Default User", "All Users"], StringComparer.OrdinalIgnoreCase);

    private static int Contar(IReadOnlyList<PuntoSeguridad> puntos, Semaforo estado) => puntos.Count(p => p.Estado == estado);

    private int Contar(Semaforo estado) => Contar(Puntos, estado);

    /// <summary>Solo palabras enteras, para no estropear otras que la contengan. Los nombres muy cortos no se tocan.</summary>
    private static string CambiarPalabra(string texto, string palabra, string cambio, RegexOptions opciones)
    {
        if (palabra.Length < 3) return texto;
        return Regex.Replace(texto, @"(?<![\p{L}\p{N}_\-])" + Regex.Escape(palabra) + @"(?![\p{L}\p{N}_\-])", cambio,
            opciones | RegexOptions.CultureInvariant);
    }

    /// <summary>La carpeta personal de la persona y la de la cuenta con la que corre el programa, de la más larga a la más corta.</summary>
    private static List<string> Perfiles()
    {
        var perfiles = new List<string>();
        try
        {
            perfiles.Add(Sesion.Actual.Perfil);
        }
        catch (Exception)
        {
            // Sin saber quién es la persona, queda la carpeta de la cuenta con la que corre el programa.
        }
        perfiles.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        return perfiles
            .Select(p => Path.TrimEndingDirectorySeparator(p.Trim()))
            .Where(p => p.Length > 3)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(p => p.Length)
            .ToList();
    }

    private static string? NombreDelEquipo()
    {
        try
        {
            return Environment.MachineName;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>El nombre corto de la cuenta: el de la persona y el de la cuenta con la que corre el programa.</summary>
    private static List<string> NombresDeCuenta()
    {
        var nombres = new List<string> { Environment.UserName };
        try
        {
            string completo = Sesion.Actual.Nombre;
            nombres.Add(completo[(completo.LastIndexOf('\\') + 1)..]);
            nombres.Add(Path.GetFileName(Path.TrimEndingDirectorySeparator(Sesion.Actual.Perfil)));
        }
        catch (Exception)
        {
            // Queda el nombre de la cuenta con la que corre el programa.
        }
        return nombres.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal)
            .OrderByDescending(n => n.Length).ToList();
    }

    /// <summary>Quita los datos personales y escapa lo que en Markdown cambiaría el formato.</summary>
    private static string Md(string texto)
    {
        texto = QuitarDatosPersonales(texto);
        const string Puntuaciones = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";
        var escapado = new StringBuilder(texto.Length + 8);
        for (int i = 0; i < texto.Length; i++)
        {
            char letra = texto[i];
            if (letra == '\\')
            {
                // Una barra solo es especial delante de un signo; si no, se deja tal cual (así las rutas se leen bien).
                bool especial = i + 1 >= texto.Length || Puntuaciones.Contains(texto[i + 1]);
                escapado.Append(especial ? @"\\" : @"\");
            }
            else if ("*_`<>[]|~".Contains(letra))
            {
                escapado.Append('\\').Append(letra);
            }
            else
            {
                escapado.Append(letra);
            }
        }
        return escapado.ToString();
    }
}
