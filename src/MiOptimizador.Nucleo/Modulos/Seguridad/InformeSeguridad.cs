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
    IReadOnlyList<string> Detalle, string? Consejo, string? Enlace, string? TextoEnlace)
{
    /// <summary>
    /// true si el detalle es una lista de cosas encontradas, cada una con su color delante («RIESGO: …»): la ventana la
    /// enseña con un color por línea.
    /// </summary>
    public bool EsLista { get; init; }
}

/// <summary>El resultado de la auditoría de seguridad. Se puede guardar sin datos personales.</summary>
/// <param name="Windows">Qué Windows es, en una línea.</param>
internal sealed record InformeSeguridad(DateTime Fecha, string Windows, IReadOnlyList<PuntoSeguridad> Puntos)
{
    private const string MarcaPerfil = "%USERPROFILE%";
    internal const string MarcaEquipo = "[EQUIPO]";
    internal const string MarcaUsuario = "[USUARIO]";
    internal const string MarcaOtraCuenta = "[OTRA CUENTA]";
    internal const string MarcaCorreo = "[CORREO]";
    internal const string MarcaSid = "[SID]";

    /// <summary>Las tres respuestas con las que se ha hecho (o null en informes antiguos o de prueba).</summary>
    public PerfilEquipo? Perfil { get; init; }

    /// <summary>Títulos de los puntos que conviene mirar primero con ese perfil, de más a menos importante.</summary>
    public IReadOnlyList<string> Prioridades { get; init; } = [];

    /// <summary>
    /// Otros nombres vistos al revisar (cuentas de otras personas, dominios) con la marca que los sustituye en un informe
    /// para compartir.
    /// </summary>
    public IReadOnlyDictionary<string, string> Privados { get; init; } = new Dictionary<string, string>();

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

    /// <summary>
    /// «Con tu perfil, mira primero: …», con el estado de cada punto. null si no hay prioridades o no está ninguno.
    /// </summary>
    public string? TextoPrioridades()
    {
        List<string> partes = Prioridades
            .Select(titulo => Puntos.FirstOrDefault(punto => punto.Titulo == titulo))
            .OfType<PuntoSeguridad>()
            .Select(punto => $"«{punto.Titulo}» ({Etiqueta(punto.Estado)})")
            .ToList();
        return partes.Count == 0 ? null : "Con tu perfil, mira primero: " + string.Join(", ", partes) + ".";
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

    /// <summary>El informe en texto normal, para guardarlo como .txt.</summary>
    /// <param name="anonimo">true (lo normal): sin el nombre del equipo ni el de las cuentas, para poder compartirlo.</param>
    public string ComoTexto(bool anonimo = true)
    {
        string Limpio(string texto) => anonimo ? QuitarNombres(texto) : texto;
        var texto = new StringBuilder();
        texto.AppendLine("AUDITORÍA DE SEGURIDAD (solo lectura: no cambia nada)");
        texto.AppendLine("Fecha: " + Fecha.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
        texto.AppendLine("Windows: " + Limpio(Windows));
        if (Perfil is PerfilEquipo perfil) texto.AppendLine("Perfil: " + perfil.Describir() + (perfil.Elegido ? "" : " (propuesto)"));
        texto.AppendLine("Puntuación: " + TextoPuntuacion());
        if (TextoPrioridades() is string prioridades) texto.AppendLine(prioridades);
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
            texto.AppendLine($"[{Etiqueta(punto.Estado)}] {Limpio(punto.Titulo)}: {Limpio(punto.Resumen)}");
            foreach (string linea in punto.Detalle) texto.AppendLine("   - " + Limpio(linea));
            if (punto.Consejo is string consejo) texto.AppendLine("   Consejo: " + Limpio(consejo));
            if (punto.Enlace is string enlace) texto.AppendLine($"   Dónde se mira: {punto.TextoEnlace ?? enlace} ({enlace})");
        }
        texto.AppendLine();
        texto.AppendLine(anonimo ? NotaAnonimo : NotaConNombres);
        return texto.ToString();
    }

    /// <summary>El informe en Markdown, para guardarlo como .md.</summary>
    /// <param name="anonimo">true (lo normal): sin el nombre del equipo ni el de las cuentas, para poder compartirlo.</param>
    public string ComoMarkdown(bool anonimo = true)
    {
        string Md(string texto) => Escapar(anonimo ? QuitarNombres(texto) : texto);
        var texto = new StringBuilder();
        texto.AppendLine("# Auditoría de seguridad");
        texto.AppendLine();
        texto.AppendLine("Solo lectura: no ha cambiado nada en el equipo.");
        texto.AppendLine();
        texto.AppendLine("- **Fecha:** " + Fecha.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
        texto.AppendLine("- **Windows:** " + Md(Windows));
        if (Perfil is PerfilEquipo perfil)
            texto.AppendLine("- **Perfil:** " + Md(perfil.Describir() + (perfil.Elegido ? "" : " (propuesto)")));
        texto.AppendLine("- **Puntuación:** " + Md(TextoPuntuacion()));
        if (TextoPrioridades() is string prioridades)
        {
            texto.AppendLine();
            texto.AppendLine(Md(prioridades));
        }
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
                texto.AppendLine($"**Dónde se mira:** {Escapar(punto.TextoEnlace ?? enlace)} (`{enlace}`)");
            }
        }
        texto.AppendLine();
        texto.AppendLine("---");
        texto.AppendLine();
        texto.AppendLine(Escapar(anonimo ? NotaAnonimo : NotaConNombres));
        return texto.ToString();
    }

    private const string NotaAnonimo = "Este informe no lleva el nombre del equipo ni el de las cuentas: se han cambiado por " +
        MarcaEquipo + ", " + MarcaUsuario + " y " + MarcaOtraCuenta + " (y los correos por " + MarcaCorreo + "). Tu carpeta " +
        "personal aparece como " + MarcaPerfil + ".";

    private const string NotaConNombres = "Este informe lleva el nombre del equipo y el de las cuentas: no lo publiques. Para " +
        "compartirlo, guárdalo con la casilla «Ocultar nombre de equipo y usuario» (o con --anonimo en la consola).";

    /// <summary>Quita de un texto todo lo que identifica a la persona o al equipo, con los nombres vistos en esta revisión.</summary>
    public string QuitarNombres(string texto) => QuitarDatosPersonales(texto, Privados);

    /// <summary>
    /// Quita lo que identifica a la persona o al equipo: los correos pasan a ser [CORREO], la carpeta personal
    /// %USERPROFILE%, las de otras cuentas [OTRA CUENTA], los identificadores de cuenta [SID], el nombre del equipo
    /// [EQUIPO], el de la cuenta [USUARIO] y los demás nombres apuntados al revisar, su marca.
    /// </summary>
    internal static string QuitarDatosPersonales(string texto, IReadOnlyDictionary<string, string>? privados = null) =>
        QuitarDatosPersonales(texto, privados, NombreDelEquipo(), NombresDeCuenta());

    /// <param name="equipo">El nombre del equipo, o null si no se sabe. Las pruebas ponen uno inventado.</param>
    /// <param name="cuentas">Los nombres de la cuenta de la persona, del más largo al más corto.</param>
    internal static string QuitarDatosPersonales(string texto, IReadOnlyDictionary<string, string>? privados, string? equipo,
        IReadOnlyList<string> cuentas)
    {
        if (string.IsNullOrEmpty(texto)) return texto;

        // 1. Los correos (por ejemplo, una cuenta Microsoft en la lista de administradores).
        texto = Correos.Replace(texto, MarcaCorreo);

        // 2. La carpeta personal, escrita entera (con cualquier mezcla de mayúsculas y minúsculas).
        foreach (string perfil in Perfiles())
        {
            texto = Regex.Replace(texto, Regex.Escape(perfil) + @"(?![\p{L}\p{N}_\-])", MarcaPerfil,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        // 3. Cualquier otra carpeta de C:\Users\<nombre> (por ejemplo, la de otra cuenta o la de nombre corto NOMBRE~1).
        texto = OtrasCuentas.Replace(texto, encontrado =>
        {
            string nombre = encontrado.Groups["nombre"].Value;
            return CarpetasComunes.Contains(nombre)
                ? encontrado.Value
                : encontrado.Groups["inicio"].Value + MarcaOtraCuenta;
        });

        // 4. Los identificadores de cuenta (S-1-5-21-…): dicen de qué equipo y de qué cuenta es algo.
        texto = Sids.Replace(texto, MarcaSid);

        // 5. Los nombres apuntados al revisar, el del equipo y el de la cuenta, como palabras sueltas; los largos primero.
        if (privados is not null)
        {
            foreach ((string nombre, string marca) in privados.OrderByDescending(par => par.Key.Length))
                texto = CambiarPalabra(texto, nombre, marca, RegexOptions.IgnoreCase);
        }
        if (equipo is not null) texto = CambiarPalabra(texto, equipo, MarcaEquipo, RegexOptions.IgnoreCase);
        foreach (string cuenta in cuentas) texto = CambiarPalabra(texto, cuenta, MarcaUsuario, RegexOptions.IgnoreCase);

        // 6. Los nombres de una o dos letras no se cambian como palabras sueltas: una cuenta «De» taparía cada «de» del
        //    texto. Sí se cambian detrás del equipo o de un dominio, como en EQUIPO\VM, sin mirar mayúsculas y minúsculas.
        return CambiarCuentasCortas(texto, privados, equipo, cuentas);
    }

    /// <summary>
    /// Las cuentas de una o dos letras que van detrás de una barra, como en [EQUIPO]\VM: el paso 5 no las cambia porque
    /// son cortas. Si el equipo o un dominio también son cortos (PC\VM), se cambian ahí, delante de la barra, aunque la
    /// cuenta sea larga; pero no dentro de una ruta (D:\Juegos\PC\…), donde lo que va antes de la barra es una carpeta.
    /// </summary>
    private static string CambiarCuentasCortas(string texto, IReadOnlyDictionary<string, string>? privados, string? equipo,
        IReadOnlyList<string> cuentas)
    {
        var delante = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (equipo is { Length: > 0 and < 3 }) delante.TryAdd(equipo, MarcaEquipo);
        var cortas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string nombre, string marca) in privados ?? new Dictionary<string, string>())
        {
            if (nombre.Length is 0 or >= 3) continue;
            if (marca is Auditoria.MarcaDominio or MarcaEquipo) delante.TryAdd(nombre, marca);
            else cortas.TryAdd(nombre, marca);
        }
        foreach (string cuenta in cuentas)
        {
            if (cuenta.Length is > 0 and < 3) cortas.TryAdd(cuenta, MarcaUsuario);
        }
        if (cortas.Count == 0 && delante.Count == 0) return texto;

        const RegexOptions Opciones = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        const string FueraDeRuta = @"(?<![\p{L}\p{N}_\-\\/:.])";
        string antesDeLaBarra = Regex.Escape(MarcaEquipo) + "|" + Regex.Escape(Auditoria.MarcaDominio) +
            (delante.Count > 0 ? "|" + FueraDeRuta + "(?:" + Alternativas(delante.Keys) + ")" : "");
        if (cortas.Count > 0)
        {
            texto = Regex.Replace(texto, $@"(?<=(?:{antesDeLaBarra})\\)(?:{Alternativas(cortas.Keys)})(?![\p{{L}}\p{{N}}_\-])",
                encontrado => cortas[encontrado.Value], Opciones);
        }
        if (delante.Count > 0)
        {
            texto = Regex.Replace(texto, $@"{FueraDeRuta}(?:{Alternativas(delante.Keys)})(?=\\[\p{{L}}\p{{N}}\[])",
                encontrado => delante[encontrado.Value], Opciones);
        }
        return texto;

        static string Alternativas(IEnumerable<string> nombres) =>
            string.Join('|', nombres.OrderByDescending(nombre => nombre.Length).Select(Regex.Escape));
    }

    private static readonly Regex Correos = new(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}",
        RegexOptions.CultureInvariant);

    private static readonly Regex Sids = new(@"\bS-1-5-21(?:-\d+){3,4}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OtrasCuentas = new(
        @"(?<inicio>\b[A-Za-z]:\\Users\\)(?<nombre>[^\\/:*?""<>|\r\n]+(?=\\)|[^\\/:*?""<>|\r\n\s]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Carpetas de C:\Users que no son de nadie en concreto.</summary>
    private static readonly HashSet<string> CarpetasComunes =
        new(["Public", "Default", "Default User", "All Users"], StringComparer.OrdinalIgnoreCase);

    private int Contar(Semaforo estado) => Puntos.Count(punto => punto.Estado == estado);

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
            .Select(perfil => Path.TrimEndingDirectorySeparator(perfil.Trim()))
            .Where(perfil => perfil.Length > 3)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(perfil => perfil.Length)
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
        return nombres.Where(nombre => !string.IsNullOrWhiteSpace(nombre)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(nombre => nombre.Length).ToList();
    }

    /// <summary>Escapa lo que en Markdown cambiaría el formato.</summary>
    private static string Escapar(string texto)
    {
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
