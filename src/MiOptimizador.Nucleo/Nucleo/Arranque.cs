using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Uno de los sitios donde Windows mira qué tiene que abrir al encender el equipo.</summary>
/// <param name="Grupo">Carpeta del Registro donde Windows apunta si cada app está activada o no.</param>
/// <param name="Run">Dónde está la lista de apps, o null si es la carpeta Inicio.</param>
internal sealed record SitioDeInicio(bool DeUsuario, string Grupo, string? Run, string Origen);

/// <summary>Una app que se abre sola al encender el equipo.</summary>
internal sealed record AppDeInicio(string Nombre, string Origen, bool Habilitada)
{
    /// <summary>null en las apps de la Tienda: esas las guarda Windows de otra forma y aquí solo se enseñan.</summary>
    public SitioDeInicio? Sitio { get; init; }

    /// <summary>El nombre con el que la apunta Windows: el del valor del Registro o el del archivo.</summary>
    public string Entrada { get; init; } = "";

    /// <summary>Ruta del programa, o vacío si no se ha podido averiguar.</summary>
    public string Ejecutable { get; init; } = "";
}

/// <summary>Lista, en modo solo lectura, los programas que se abren solos al encender el equipo.</summary>
internal static class Arranque
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string AppsDeTienda =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    private static readonly SitioDeInicio[] Sitios =
    [
        new(true, "Run", Run, "tu usuario"),
        new(false, "Run", Run, "todo el equipo"),
        new(false, "Run32", Run32, "todo el equipo"),
        new(true, "StartupFolder", null, "carpeta Inicio"),
        new(false, "StartupFolder", null, "carpeta Inicio de todo el equipo"),
    ];

    /// <summary>La carpeta Inicio de la persona o la de todo el equipo. Solo las pruebas automáticas la cambian.</summary>
    public static Func<bool, string> CarpetaInicio { get; set; } = deUsuario => deUsuario
        ? Path.Combine(Sesion.Actual.Perfil, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup")
        : Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);

    public static List<AppDeInicio> Listar()
    {
        var apps = new List<AppDeInicio>();
        foreach (SitioDeInicio sitio in Sitios)
        {
            if (sitio.Run is null) AgregarCarpeta(apps, sitio);
            else AgregarRun(apps, sitio, sitio.Run);
        }
        AgregarTienda(apps);
        return apps
            .OrderByDescending(a => a.Habilitada)
            .ThenBy(a => a.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>true si la app sigue apuntada para abrirse al encender, esté activada o no.</summary>
    public static bool Existe(bool deUsuario, string grupo, string entrada)
    {
        SitioDeInicio? sitio = Array.Find(Sitios, s => s.DeUsuario == deUsuario && s.Grupo == grupo);
        if (sitio is null) return false;
        return sitio.Run is string ruta
            ? Plataforma.Registro.Leer(deUsuario, ruta, entrada) is not null
            : File.Exists(Path.Combine(CarpetaInicio(deUsuario), entrada));
    }

    private static void AgregarRun(List<AppDeInicio> apps, SitioDeInicio sitio, string ruta)
    {
        foreach (string nombre in Plataforma.Registro.Nombres(sitio.DeUsuario, ruta))
        {
            if (nombre.Length == 0 || Plataforma.Registro.Leer(sitio.DeUsuario, ruta, nombre)?.Dato is not string orden) continue;
            apps.Add(new AppDeInicio(nombre, sitio.Origen, EstaActivada(sitio, nombre))
            {
                Sitio = sitio,
                Entrada = nombre,
                Ejecutable = BuscarEjecutable(orden),
            });
        }
    }

    private static void AgregarCarpeta(List<AppDeInicio> apps, SitioDeInicio sitio)
    {
        string carpeta = CarpetaInicio(sitio.DeUsuario);
        if (!Directory.Exists(carpeta)) return;
        foreach (string archivo in Directory.EnumerateFiles(carpeta))
        {
            string nombre = Path.GetFileName(archivo);
            if (nombre.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            apps.Add(new AppDeInicio(Path.GetFileNameWithoutExtension(nombre), sitio.Origen, EstaActivada(sitio, nombre))
            {
                Sitio = sitio,
                Entrada = nombre,
                Ejecutable = SeguirAcceso(archivo),
            });
        }
    }

    /// <summary>
    /// Las apps de la Tienda guardan su estado aparte: 2 (activada) o 4 (activada por una norma);
    /// cualquier otro número significa desactivada.
    /// </summary>
    private static void AgregarTienda(List<AppDeInicio> apps)
    {
        foreach (string paquete in Plataforma.Registro.Subclaves(true, AppsDeTienda))
        {
            foreach (string tarea in Plataforma.Registro.Subclaves(true, $@"{AppsDeTienda}\{paquete}"))
            {
                if (Plataforma.Registro.Leer(true, $@"{AppsDeTienda}\{paquete}\{tarea}", "State")?.Dato is int estado)
                    apps.Add(new AppDeInicio(paquete.Split('_')[0], "app de la Tienda", estado is 2 or 4));
            }
        }
    }

    private static bool EstaActivada(SitioDeInicio sitio, string entrada)
    {
        object? marca = Plataforma.Registro.Leer(sitio.DeUsuario, CambioArranque.Aprobadas + sitio.Grupo, entrada)?.Dato;
        return CambioArranque.EstaActivada(marca as byte[]);
    }

    /// <summary>Saca la ruta del programa de una orden como «"C:\Apps\Correo\correo.exe" --oculto».</summary>
    public static string BuscarEjecutable(string orden)
    {
        string texto = Expandir(orden).Trim();
        if (texto.StartsWith('"')) return Completar(texto[1..].Split('"')[0]);

        // Sin comillas, una ruta con espacios es ambigua: se prueba como hace Windows, de la más corta a la más larga.
        for (int corte = texto.IndexOf(' '); corte > 0; corte = texto.IndexOf(' ', corte + 1))
        {
            string ruta = Completar(texto[..corte]);
            if (ruta.Length > 0) return ruta;
        }
        return Completar(texto);
    }

    /// <returns>La ruta completa de un programa que existe, o vacío.</returns>
    private static string Completar(string programa)
    {
        string[] candidatos = Path.IsPathFullyQualified(programa)
            ? [programa, programa + ".exe"]
            : [Path.Combine(Rutas.System32, programa), Path.Combine(Rutas.Windows, programa), Path.Combine(Rutas.System32, programa + ".exe")];
        return Array.Find(candidatos, File.Exists) ?? "";
    }

    /// <summary>
    /// %APPDATA%, %TEMP% y compañía son de cada persona. Si el permiso de administrador es de otra cuenta, Windows las
    /// cambiaría por las carpetas de esa otra.
    /// </summary>
    internal static string Expandir(string texto)
    {
        texto = CambiarLasDeLaPersona(texto);
        if (texto.Contains("%TEMP%", StringComparison.OrdinalIgnoreCase) || texto.Contains("%TMP%", StringComparison.OrdinalIgnoreCase))
        {
            // Solo se busca cuando hace falta, porque hay que leer el Registro.
            string temporal = TempDeLaPersona();
            texto = texto
                .Replace("%TEMP%", temporal, StringComparison.OrdinalIgnoreCase)
                .Replace("%TMP%", temporal, StringComparison.OrdinalIgnoreCase);
        }
        return Environment.ExpandEnvironmentVariables(texto);
    }

    /// <summary>
    /// La carpeta temporal (%TEMP%) de la persona que usa el equipo, aunque el programa tenga el permiso de administrador
    /// de otra cuenta. Windows la apunta en el Registro de cada persona, casi siempre como
    /// «%USERPROFILE%\AppData\Local\Temp». Si no está apuntada, se usa esa misma.
    /// </summary>
    public static string TempDeLaPersona()
    {
        foreach (string nombre in new[] { "TEMP", "TMP" })
        {
            object? dato;
            try
            {
                dato = Plataforma.Registro.Leer(true, "Environment", nombre)?.Dato;
            }
            catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException)
            {
                break; // Si Windows no deja leerla, se usa la de siempre.
            }
            // Se lee sin expandir, así que las variables de la persona se cambian aquí por sus carpetas.
            if (dato is string crudo && crudo.Trim().Length > 0)
                return Environment.ExpandEnvironmentVariables(CambiarLasDeLaPersona(crudo.Trim()));
        }
        return Path.Combine(Sesion.Actual.Perfil, @"AppData\Local\Temp");
    }

    /// <summary>Cambia %USERPROFILE%, %APPDATA% y %LOCALAPPDATA% por las carpetas de la persona. Lo demás lo deja.</summary>
    private static string CambiarLasDeLaPersona(string texto)
    {
        (string Nombre, string Ruta)[] personales =
        [
            ("%USERPROFILE%", Sesion.Actual.Perfil),
            ("%APPDATA%", Path.Combine(Sesion.Actual.Perfil, @"AppData\Roaming")),
            ("%LOCALAPPDATA%", Path.Combine(Sesion.Actual.Perfil, @"AppData\Local")),
        ];
        foreach ((string nombre, string ruta) in personales) texto = texto.Replace(nombre, ruta, StringComparison.OrdinalIgnoreCase);
        return texto;
    }

    /// <summary>En la carpeta Inicio suele haber accesos directos: se mira a qué programa llevan, sin abrirlo.</summary>
    private static string SeguirAcceso(string archivo)
    {
        if (!Path.GetExtension(archivo).Equals(".lnk", StringComparison.OrdinalIgnoreCase)) return archivo;
        try
        {
            if (Type.GetTypeFromProgID("WScript.Shell") is not Type tipo || Activator.CreateInstance(tipo) is not object creado) return "";
            dynamic herramienta = creado;
            string destino = herramienta.CreateShortcut(archivo).TargetPath;
            return Completar(Expandir(destino));
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }
}

/// <summary>
/// Activa o desactiva una app de inicio igual que el Administrador de tareas: cambia una marca aparte, en StartupApproved,
/// y deja la app apuntada donde estaba. Si el primer byte de la marca es par, la app se abre; si es impar, no.
/// </summary>
internal sealed class CambioArranque : CambioRegistro
{
    public const string Aprobadas = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    private readonly bool _deUsuario;
    private readonly string _grupo;
    private readonly string _entrada;
    private readonly bool _activar;

    public CambioArranque(bool deUsuario, string grupo, string entrada, bool activar)
        : base(deUsuario, Aprobadas + grupo, entrada, RegistryValueKind.Binary, CrearMarca(activar))
    {
        _deUsuario = deUsuario;
        _grupo = grupo;
        _entrada = entrada;
        _activar = activar;
    }

    public override string Objetivo => _activar ? "activada" : "desactivada";

    /// <summary>
    /// Las apps de inicio cambian en cada equipo, así que no están en el catálogo. De la entrada del respaldo solo se acepta
    /// el nombre de la app, y siempre dentro de estas tres carpetas del Registro.
    /// </summary>
    /// <returns>null si esa entrada no es de una app de inicio.</returns>
    public static CambioArranque? DeRespaldo(EntradaRespaldo entrada)
    {
        foreach (bool deUsuario in new[] { true, false })
        {
            foreach (string grupo in new[] { "Run", "Run32", "StartupFolder" })
            {
                string principio = $@"registro:{(deUsuario ? "HKCU" : "HKLM")}\{Aprobadas}{grupo}|";
                if (!entrada.Id.StartsWith(principio, StringComparison.OrdinalIgnoreCase) || entrada.Id.Length == principio.Length) continue;
                return new CambioArranque(deUsuario, grupo, entrada.Id[principio.Length..], activar: entrada.Objetivo == "activada");
            }
        }
        return null;
    }

    /// <summary>Nombre de la app para enseñarlo: sin la extensión, si es un acceso directo.</summary>
    public string App => (_grupo == "StartupFolder" ? Path.GetFileNameWithoutExtension(_entrada) : _entrada)
        + (_deUsuario ? "" : " (todo el equipo)");

    /// <summary>Si no hay marca, la app está activada.</summary>
    public static bool EstaActivada(byte[]? marca) => marca is null || marca.Length == 0 || (marca[0] & 1) == 0;

    public static bool EstaActivada(EntradaRespaldo estado) =>
        !estado.Existia || EstaActivada(LeerMarca(estado.Valor ?? ""));

    /// <returns>null si el texto del respaldo está dañado. Entonces, al revertir, esa app da error y las demás siguen.</returns>
    private static byte[]? LeerMarca(string texto)
    {
        try
        {
            return Convert.FromHexString(texto);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// false si la app se ha desinstalado o se ha quitado ella sola del inicio, y también si otro programa ha dejado una marca
    /// que no es como las de Windows.
    /// </summary>
    public override bool ExisteAqui(EntradaRespaldo actual) =>
        actual.TipoValor is null or nameof(RegistryValueKind.Binary) && Arranque.Existe(_deUsuario, _grupo, _entrada);

    public override bool DesaparecioDeWindows(EntradaRespaldo actual) => !actual.Existia && !Arranque.Existe(_deUsuario, _grupo, _entrada);

    public override bool YaAplicado(EntradaRespaldo actual) => EstaActivada(actual) == _activar;

    public override string Describir(EntradaRespaldo estado) => Explicar(EstaActivada(estado));

    public override string DescribirObjetivo(EntradaRespaldo actual) => Explicar(_activar);

    public override void Restaurar(EntradaRespaldo original)
    {
        if (original.Existia && original.TipoValor != nameof(RegistryValueKind.Binary))
            throw new InvalidDataException("el respaldo de esta app de inicio está incompleto");
        base.Restaurar(original);
    }

    private static string Explicar(bool activada) => activada ? "se abre al encender" : "no se abre al encender";

    /// <summary>Doce bytes: 02 o 03 y, si se desactiva, la fecha. Es lo mismo que escribe el Administrador de tareas.</summary>
    private static byte[] CrearMarca(bool activar)
    {
        byte[] marca = new byte[12];
        marca[0] = activar ? (byte)2 : (byte)3;
        if (!activar) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(marca, 4);
        return marca;
    }
}
