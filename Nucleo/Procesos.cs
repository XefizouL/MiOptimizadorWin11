using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Un programa abierto, tal como lo ve Windows en este momento.</summary>
internal sealed class ProcesoInfo
{
    public required uint Pid { get; init; }
    public required uint PidPadre { get; init; }
    public required string Nombre { get; init; }
    public bool TieneVentana { get; init; }
    public string Ruta { get; set; } = "";
    public string LineaDeComandos { get; set; } = "";
    public long Creacion { get; set; }

    /// <summary>RAM que usa solo este proceso, sin contar la compartida (lo mismo que enseña el Administrador de tareas).</summary>
    public long Bytes { get; set; }

    public bool EsWebView2 => Nombre.Equals(Procesos.WebView2, StringComparison.OrdinalIgnoreCase);

    /// <summary>Está en la carpeta de Windows, es su antivirus o es un proceso interno, de los que no tienen archivo.</summary>
    public bool EsDeWindows => Ruta.Length == 0
        || Ruta.StartsWith(Rutas.Windows + @"\", StringComparison.OrdinalIgnoreCase)
        || Ruta.Contains(@"\Windows Defender\", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Una aplicación con todos los procesos que cuelgan de ella.</summary>
internal sealed class GrupoApp(string ejecutable)
{
    public string Ejecutable { get; } = ejecutable;
    public List<ProcesoInfo> Miembros { get; } = [];

    public long Bytes => Miembros.Sum(p => p.Bytes);
    public int CuantosWebView2 => Miembros.Count(p => p.EsWebView2);
    public long BytesWebView2 => Miembros.Where(p => p.EsWebView2).Sum(p => p.Bytes);
    public bool TieneVentana => Miembros.Any(p => p.TieneVentana);
    public bool EsDeWindows => Principal is { EsWebView2: false, EsDeWindows: true };

    private ProcesoInfo? Principal =>
        Miembros.FirstOrDefault(p => p.Nombre.Equals(Ejecutable, StringComparison.OrdinalIgnoreCase));

    /// <summary>Nombre para personas, sacado del propio programa: «Bloc de notas (notepad.exe)».</summary>
    public string NombreVisible()
    {
        string ruta = Principal?.Ruta ?? "";
        if (ruta.Length == 0) return Ejecutable;
        try
        {
            string descripcion = FileVersionInfo.GetVersionInfo(ruta).FileDescription?.Trim() ?? "";
            return descripcion.Length is > 0 and <= 60 ? $"{descripcion} ({Ejecutable})" : Ejecutable;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return Ejecutable;
        }
    }

    /// <summary>Qué hay dentro del grupo: «principal.exe ×1, ayudante.exe ×6».</summary>
    public string Contenido() => string.Join(", ", Miembros
        .GroupBy(p => p.Nombre, StringComparer.OrdinalIgnoreCase)
        .OrderByDescending(g => g.Sum(p => p.Bytes))
        .Take(4)
        .Select(g => $"{g.Key} ×{g.Count()}"));
}

/// <summary>
/// Escáner universal: no conoce nombres de aplicaciones. Agrupa cada proceso con la aplicación que lo abrió
/// siguiendo la cadena de procesos padre, y reparte los de WebView2 entre las apps que los usan.
/// </summary>
internal static class Procesos
{
    public const string WebView2 = "msedgewebview2.exe";

    /// <returns>Las aplicaciones, de la que más RAM usa a la que menos.</returns>
    public static List<GrupoApp> Agrupar() => Agrupar(LeerTodos());

    /// <summary>
    /// La memoria que usa ahora una app de inicio, con todo lo que abre: también sus WebView2. Se busca por la carpeta del
    /// programa y no solo por su archivo, porque muchas se abren con un ayudante que luego se cierra.
    /// </summary>
    public static List<GrupoApp> DeUnaApp(string ejecutable, List<GrupoApp> grupos)
    {
        if (ejecutable.Length == 0) return [];
        string carpeta = Path.GetDirectoryName(ejecutable) ?? "";
        bool sirveLaCarpeta = !AppsIntocables.EsCarpetaComun(carpeta) && !AppsIntocables.EstaDentro(ejecutable, Rutas.Windows);
        return grupos.Where(grupo => grupo.Miembros.Exists(p =>
            p.Ruta.Equals(ejecutable, StringComparison.OrdinalIgnoreCase)
            || (sirveLaCarpeta && AppsIntocables.EstaDentro(p.Ruta, carpeta)))).ToList();
    }

    public static List<GrupoApp> Agrupar(List<ProcesoInfo> procesos)
    {
        var porPid = new Dictionary<uint, ProcesoInfo>();
        foreach (ProcesoInfo proceso in procesos) porPid[proceso.Pid] = proceso;

        var grupos = new Dictionary<string, GrupoApp>(StringComparer.OrdinalIgnoreCase);
        foreach (ProcesoInfo proceso in procesos)
        {
            if (proceso.Pid == (uint)Environment.ProcessId) continue;
            string app = BuscarApp(proceso, porPid);
            if (!grupos.TryGetValue(app, out GrupoApp? grupo))
            {
                grupo = new GrupoApp(app);
                grupos.Add(app, grupo);
            }
            grupo.Miembros.Add(proceso);
        }
        return grupos.Values.OrderByDescending(g => g.Bytes).ToList();
    }

    /// <summary>Sube por los procesos padre hasta la aplicación principal.</summary>
    private static string BuscarApp(ProcesoInfo proceso, Dictionary<uint, ProcesoInfo> porPid)
    {
        ProcesoInfo actual = proceso;
        string anfitrion = NombreDelAnfitrion(actual);
        for (int salto = 0; salto < 32; salto++)
        {
            ProcesoInfo? padre = BuscarPadre(actual, porPid);
            if (padre is null) break;

            if (actual.EsWebView2)
            {
                if (padre.EsWebView2)
                {
                    string declarado = NombreDelAnfitrion(padre);
                    if (declarado.Length > 0) anfitrion = declarado;
                }
                else if (padre.EsDeWindows)
                {
                    // O la app es una pieza de Windows, o Windows abrió WebView2 en nombre de otra app.
                    return anfitrion.Length > 0 ? anfitrion : padre.Nombre;
                }
            }
            else if (padre.EsDeWindows)
            {
                break; // Lo abrió el propio Windows (el Explorador, un servicio...): aquí empieza la aplicación.
            }
            actual = padre;
        }

        if (!actual.EsWebView2) return actual.Nombre;
        return anfitrion.Length > 0 ? anfitrion : WebView2;
    }

    private static ProcesoInfo? BuscarPadre(ProcesoInfo hijo, Dictionary<uint, ProcesoInfo> porPid)
    {
        if (!porPid.TryGetValue(hijo.PidPadre, out ProcesoInfo? padre)) return null;
        // Windows reutiliza los números de proceso: un padre de verdad es más antiguo que su hijo.
        bool esDeVerdad = padre.Pid != hijo.Pid && padre.Creacion != 0 && padre.Creacion <= hijo.Creacion;
        return esDeVerdad ? padre : null;
    }

    /// <summary>WebView2 lleva escrito en su línea de comandos el nombre de la app que lo usa.</summary>
    private static string NombreDelAnfitrion(ProcesoInfo proceso)
    {
        const string marca = "--webview-exe-name=";
        if (!proceso.EsWebView2) return "";
        string linea = proceso.LineaDeComandos;
        int inicio = linea.IndexOf(marca, StringComparison.OrdinalIgnoreCase);
        if (inicio < 0) return "";

        string resto = linea[(inicio + marca.Length)..];
        bool todoEntreComillas = inicio > 0 && linea[inicio - 1] == '"';
        if (resto.StartsWith('"')) return resto[1..].Split('"')[0].Trim();
        return resto.Split(todoEntreComillas ? '"' : ' ')[0].Trim();
    }

    public static List<ProcesoInfo> LeerTodos()
    {
        HashSet<uint> conVentana = BuscarProcesosConVentana();
        var procesos = new List<ProcesoInfo>();
        IntPtr foto = Nativo.CreateToolhelp32Snapshot(Nativo.TH32CS_SNAPPROCESS, 0);
        if (foto == Nativo.INVALID_HANDLE_VALUE) throw new Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            var entrada = new Nativo.PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<Nativo.PROCESSENTRY32W>() };
            bool hayMas = Nativo.Process32FirstW(foto, ref entrada);
            while (hayMas)
            {
                // 0 y 4 son el propio núcleo de Windows.
                if (entrada.th32ProcessID is not (0 or 4))
                {
                    var proceso = new ProcesoInfo
                    {
                        Pid = entrada.th32ProcessID,
                        PidPadre = entrada.th32ParentProcessID,
                        Nombre = entrada.szExeFile,
                        TieneVentana = conVentana.Contains(entrada.th32ProcessID),
                    };
                    CompletarDatos(proceso);
                    procesos.Add(proceso);
                }
                hayMas = Nativo.Process32NextW(foto, ref entrada);
            }
        }
        finally
        {
            Nativo.CloseHandle(foto);
        }
        return procesos;
    }

    private static void CompletarDatos(ProcesoInfo proceso)
    {
        IntPtr abierto = Nativo.OpenProcess(Nativo.PROCESS_QUERY_LIMITED_INFORMATION, false, proceso.Pid);
        if (abierto == IntPtr.Zero) return; // Windows protege algunos procesos suyos: se dejan sin datos.
        try
        {
            proceso.Ruta = LeerRuta(abierto);
            proceso.Bytes = LeerMemoria(abierto);
            if (Nativo.GetProcessTimes(abierto, out long creacion, out _, out _, out _)) proceso.Creacion = creacion;
            if (proceso.EsWebView2) proceso.LineaDeComandos = LeerLineaDeComandos(abierto);
        }
        finally
        {
            Nativo.CloseHandle(abierto);
        }
    }

    private static string LeerRuta(IntPtr proceso)
    {
        char[] texto = new char[1024];
        uint caracteres = (uint)texto.Length;
        return Nativo.QueryFullProcessImageNameW(proceso, 0, texto, ref caracteres)
            ? new string(texto, 0, (int)caracteres)
            : "";
    }

    private static long LeerMemoria(IntPtr proceso)
    {
        uint completo = (uint)Marshal.SizeOf<Nativo.PROCESS_MEMORY_COUNTERS_EX2>();
        var memoria = new Nativo.PROCESS_MEMORY_COUNTERS_EX2 { cb = completo };
        bool leida = Nativo.K32GetProcessMemoryInfo(proceso, ref memoria, completo);
        if (leida && memoria.PrivateWorkingSetSize != UIntPtr.Zero)
            return (long)memoria.PrivateWorkingSetSize.ToUInt64();

        // Un Windows 11 sin actualizar no conoce los dos últimos campos (16 bytes): falla o los deja a cero.
        // Entonces se pide la versión corta.
        uint corto = completo - 16;
        memoria.cb = corto;
        return Nativo.K32GetProcessMemoryInfo(proceso, ref memoria, corto)
            ? (long)memoria.PrivateUsage.ToUInt64()
            : 0;
    }

    private static string LeerLineaDeComandos(IntPtr proceso)
    {
        // La primera llamada solo averigua cuánto ocupa el texto.
        Nativo.NtQueryInformationProcess(proceso, Nativo.ProcessCommandLineInformation, IntPtr.Zero, 0, out int bytes);
        if (bytes <= 0) return "";
        IntPtr memoria = Marshal.AllocHGlobal(bytes);
        try
        {
            int estado = Nativo.NtQueryInformationProcess(
                proceso, Nativo.ProcessCommandLineInformation, memoria, bytes, out _);
            if (estado != 0) return "";
            // Windows devuelve la longitud en bytes (posición 0) y la dirección del texto (posición 8).
            int longitud = (ushort)Marshal.ReadInt16(memoria, 0);
            IntPtr texto = Marshal.ReadIntPtr(memoria, 8);
            return longitud == 0 || texto == IntPtr.Zero ? "" : Marshal.PtrToStringUni(texto, longitud / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(memoria);
        }
    }

    private static HashSet<uint> BuscarProcesosConVentana()
    {
        var pids = new HashSet<uint>();
        Nativo.VisitarVentana visitar = (ventana, _) =>
        {
            if (Nativo.IsWindowVisible(ventana) && Nativo.GetWindowTextLengthW(ventana) > 0)
            {
                Nativo.GetWindowThreadProcessId(ventana, out uint pid);
                pids.Add(pid);
            }
            return true;
        };
        Nativo.EnumWindows(visitar, IntPtr.Zero);
        return pids;
    }
}
