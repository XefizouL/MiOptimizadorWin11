using System.Diagnostics;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// Decide qué apps de inicio no se pueden apagar desde aquí: las de Windows, la seguridad del equipo y los programas de los
/// controladores (audio, gráfica, ratón...). No lleva una lista de marcas: lo averigua preguntando a este Windows.
/// </summary>
internal sealed class AppsIntocables
{
    /// <summary>Clases de dispositivos sin las que el equipo se usa mal: teclado, ratón, panel táctil, pantalla y sonido.</summary>
    private static readonly string[] ClasesImportantes =
    [
        "{4d36e96b-e325-11ce-bfc1-08002be10318}", // Keyboard
        "{4d36e96f-e325-11ce-bfc1-08002be10318}", // Mouse
        "{745a17a0-74d3-11d0-b6fe-00a0c90f57da}", // HIDClass
        "{4d36e968-e325-11ce-bfc1-08002be10318}", // Display
        "{4d36e96c-e325-11ce-bfc1-08002be10318}", // MEDIA
    ];

    private readonly List<string> _carpetasDeSeguridad = [];
    private readonly HashSet<string> _marcasDeSeguridad = new(StringComparer.Ordinal);
    private readonly HashSet<string> _marcasDeControladores = new(StringComparer.Ordinal);
    private readonly Func<string, string> _fabricante;

    /// <param name="programasDeSeguridad">Rutas del antivirus y del cortafuegos, o null si Windows no ha contestado.</param>
    /// <param name="fabricantesDeControladores">Quién ha hecho los controladores importantes de este equipo.</param>
    /// <param name="fabricante">Dice quién ha hecho un programa a partir de su ruta.</param>
    public AppsIntocables(IReadOnlyList<string>? programasDeSeguridad, IEnumerable<string> fabricantesDeControladores,
        Func<string, string> fabricante)
    {
        _fabricante = fabricante;
        SeSabeElAntivirus = programasDeSeguridad is { Count: > 0 };
        foreach (string programa in programasDeSeguridad ?? [])
        {
            if (Path.GetDirectoryName(programa) is string carpeta && !EsCarpetaComun(carpeta)) _carpetasDeSeguridad.Add(carpeta);
            AgregarMarca(_marcasDeSeguridad, fabricante(programa));
        }
        foreach (string empresa in fabricantesDeControladores) AgregarMarca(_marcasDeControladores, empresa);
    }

    /// <summary>Si no se sabe cuál es el antivirus, no se deja apagar nada: podría ser él.</summary>
    public bool SeSabeElAntivirus { get; }

    public static AppsIntocables Leer() => new(LeerSeguridad(), LeerControladores(), LeerFabricante);

    /// <returns>Por qué no se puede apagar esa app desde aquí, o null si se puede.</returns>
    public string? Motivo(AppDeInicio app)
    {
        if (app.Sitio is null) return "es de la Tienda: se cambia en Configuración > Aplicaciones > Inicio";
        if (!SeSabeElAntivirus) return "Windows no me dice cuál es tu antivirus, y podría ser esta";
        string ruta = app.Ejecutable;
        if (ruta.Length == 0) return "no encuentro su archivo, así que no sé qué programa es";
        if (EstaDentro(ruta, Rutas.Windows)) return "es de Windows o de un controlador, o la abre una herramienta de Windows";
        if (_carpetasDeSeguridad.Exists(carpeta => EstaDentro(ruta, carpeta))) return "es parte de la seguridad del equipo";

        string marca = Marca(_fabricante(ruta));
        if (marca.Length == 0) return null;
        if (_marcasDeSeguridad.Contains(marca)) return "es del mismo fabricante que tu antivirus";
        return _marcasDeControladores.Contains(marca)
            ? "es del mismo fabricante que un controlador de tu equipo (sonido, pantalla, teclado o ratón)"
            : null;
    }

    /// <summary>Pregunta al Centro de seguridad qué antivirus y cortafuegos hay. Los que no son de Microsoft se apuntan ahí.</summary>
    private static List<string>? LeerSeguridad()
    {
        ResultadoProceso resultado = Ejecutor.PowerShell(
            @"foreach ($clase in 'AntiVirusProduct', 'FirewallProduct') { " +
            @"foreach ($p in @(Get-CimInstance -Namespace 'root\SecurityCenter2' -ClassName $clase -ErrorAction Stop)) " +
            "{ 'RUTAS|' + $p.pathToSignedProductExe + '|' + $p.pathToSignedReportingExe } }");
        if (!resultado.Correcto)
        {
            Bitacora.Escribir("No se puede saber cuál es el antivirus: " + resultado.Motivo);
            return null;
        }
        var programas = new List<string>();
        foreach (string producto in resultado.Lineas.Where(linea => linea.StartsWith("RUTAS|", StringComparison.Ordinal)))
        {
            List<string> suyos = producto.Split('|')[1..].Select(LimpiarRuta).Where(Path.IsPathFullyQualified).ToList();
            if (suyos.Count == 0)
            {
                Bitacora.Escribir("Windows no dice dónde está uno de los programas de seguridad: " + producto);
                return null;
            }
            programas.AddRange(suyos);
        }
        return programas;
    }

    /// <summary>Algunos antivirus apuntan su ruta con comillas o con opciones detrás.</summary>
    private static string LimpiarRuta(string texto) => Arranque.BuscarEjecutable(texto) is { Length: > 0 } encontrado
        ? encontrado
        : Environment.ExpandEnvironmentVariables(texto).Trim().Trim('"');

    private static List<string> LeerControladores()
    {
        var empresas = new List<string>();
        foreach (string clase in ClasesImportantes)
        {
            string ruta = @"SYSTEM\CurrentControlSet\Control\Class\" + clase;
            foreach (string dispositivo in Plataforma.Registro.Subclaves(false, ruta).Where(n => n.Length == 4 && n.All(char.IsAsciiDigit)))
            {
                string? identificador = Plataforma.Registro.Leer(false, $@"{ruta}\{dispositivo}", "MatchingDeviceId")?.Dato as string;
                // Los dispositivos inventados por un programa, como un altavoz virtual, cuelgan de «root»: no son piezas del equipo.
                if (identificador is null || identificador.StartsWith(@"root\", StringComparison.OrdinalIgnoreCase)) continue;
                if (Plataforma.Registro.Leer(false, $@"{ruta}\{dispositivo}", "ProviderName")?.Dato is string empresa) empresas.Add(empresa);
            }
        }
        return empresas;
    }

    private static string LeerFabricante(string ruta)
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(ruta).CompanyName ?? "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return "";
        }
    }

    /// <summary>Microsoft hace controladores genéricos y también muchas apps normales: su nombre no sirve para decidir.</summary>
    private static void AgregarMarca(HashSet<string> marcas, string empresa)
    {
        string marca = Marca(empresa);
        if (marca.Length > 0 && marca != "microsoft") marcas.Add(marca);
    }

    /// <summary>
    /// La primera palabra: «Realtek Semiconductor Corp.» y «Realtek» son el mismo fabricante. Algunos controladores lo
    /// guardan como «@oem4.inf,%marca%;Realtek».
    /// </summary>
    private static string Marca(string empresa) => new string(empresa[(empresa.LastIndexOf(';') + 1)..]
        .SkipWhile(c => !char.IsLetterOrDigit(c))
        .TakeWhile(char.IsLetterOrDigit)
        .ToArray()).ToLowerInvariant();

    public static bool EstaDentro(string ruta, string carpeta) =>
        ruta.StartsWith(Path.TrimEndingDirectorySeparator(carpeta) + @"\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Carpetas donde conviven muchos programas: estar en la misma no significa ser del mismo.</summary>
    public static bool EsCarpetaComun(string carpeta)
    {
        string limpia = Path.TrimEndingDirectorySeparator(carpeta);
        string perfil = Sesion.Actual.Perfil;
        string[] comunes =
        [
            Path.GetPathRoot(limpia) ?? "",
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            perfil,
            Path.Combine(perfil, "AppData"),
            Path.Combine(perfil, @"AppData\Local"),
            Path.Combine(perfil, @"AppData\Local\Programs"),
            Path.Combine(perfil, @"AppData\Roaming"),
            Path.Combine(perfil, "Desktop"),
            Path.Combine(perfil, "Downloads"),
            Path.Combine(perfil, "Documents"),
        ];
        return limpia.Length == 0 || comunes.Any(comun =>
            Path.TrimEndingDirectorySeparator(comun).Equals(limpia, StringComparison.OrdinalIgnoreCase));
    }
}
