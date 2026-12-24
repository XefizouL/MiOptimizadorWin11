using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace MiOptimizadorWin11.Nucleo;

internal enum TipoDisco
{
    Desconocido,
    Ssd,
    Hdd,
}

/// <summary>Cuánta memoria RAM hay y cuánta está en uso en este momento.</summary>
internal sealed record UsoMemoria(double TotalGb, double LibreGb, int Porcentaje)
{
    public static UsoMemoria Leer()
    {
        var estado = new Nativo.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Nativo.MEMORYSTATUSEX>() };
        if (!Nativo.GlobalMemoryStatusEx(ref estado)) return new UsoMemoria(0, 0, 0);
        const double gb = 1024.0 * 1024 * 1024;
        return new UsoMemoria(estado.ullTotalPhys / gb, estado.ullAvailPhys / gb, (int)estado.dwMemoryLoad);
    }
}

/// <summary>Datos del ordenador, leídos en modo solo lectura.</summary>
internal sealed class Equipo
{
    public string Edicion { get; init; } = "";
    public string Version { get; init; } = "";
    public int Compilacion { get; init; }
    public int Revision { get; init; }
    public bool EsServidor { get; init; }
    public string Procesador { get; init; } = "";
    public double RamInstaladaGb { get; init; }
    public bool TieneBateria { get; init; }
    public bool ModernStandby { get; init; }
    public TipoDisco Disco { get; init; }

    /// <summary>Cuántas tareas puede llevar a la vez el procesador (hilos).</summary>
    public int Hilos { get; init; }

    /// <summary>0 = desactivada, 1 = configurada pero sin arrancar, 2 = en marcha, -1 = no se pudo leer.</summary>
    public int EstadoVbs { get; init; } = -1;

    public bool? IntegridadDeMemoria { get; init; }

    public bool EsWindows11 => Compilacion >= 22000 && !EsServidor;

    /// <summary>Windows Home no garantiza algunas normas que sí cumplen Pro, Enterprise y Education.</summary>
    public bool EsHome => Edicion.StartsWith("Home", StringComparison.Ordinal);

    /// <summary>Un equipo de 16 GB puede declarar algo menos, por eso el límite es 15,5.</summary>
    public bool Tiene16GbOMas => RamInstaladaGb >= 15.5;

    /// <summary>
    /// Ryzen X3D con dos bloques de núcleos (12 o 16 núcleos): solo uno lleva la memoria extra para juegos,
    /// y Windows elige el bueno con el plan Equilibrado. Los X3D2 la llevan en los dos, así que no cuentan.
    /// </summary>
    public bool EsX3dDeDosBloques =>
        Procesador.Contains("X3D", StringComparison.OrdinalIgnoreCase)
        && !Procesador.Contains("X3D2", StringComparison.OrdinalIgnoreCase)
        && Hilos >= 24;

    /// <summary>Recall solo existe desde Windows 11 24H2. Se consulta la primera vez que hace falta.</summary>
    public bool RecallActivado => Compilacion >= 26100 && Recall.Value;

    public Lazy<bool> Recall { private get; init; } = new(BuscarRecall);

    public static Equipo Analizar()
    {
        using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario: false);
        using RegistryKey? version = raiz.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        using RegistryKey? cpu = raiz.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");

        string tipoInstalacion = version?.GetValue("InstallationType") as string ?? "";
        _ = int.TryParse(version?.GetValue("CurrentBuildNumber") as string, out int compilacion);
        int revision = version?.GetValue("UBR") is int ubr ? ubr : 0;

        byte[] energia = new byte[256];
        bool energiaLeida = Nativo.GetPwrCapabilities(energia) != 0;

        (int estadoVbs, bool? integridad) = LeerVbs();

        return new Equipo
        {
            Edicion = NombreEdicion(version?.GetValue("EditionID") as string ?? ""),
            Version = version?.GetValue("DisplayVersion") as string ?? "",
            Compilacion = compilacion,
            Revision = revision,
            EsServidor = tipoInstalacion.StartsWith("Server", StringComparison.OrdinalIgnoreCase),
            Procesador = (cpu?.GetValue("ProcessorNameString") as string ?? "desconocido").Trim(),
            Hilos = Environment.ProcessorCount,
            RamInstaladaGb = LeerRamInstalada(),
            // Un SAI (batería de enchufe) conectado a un PC de mesa no lo convierte en portátil.
            TieneBateria = energiaLeida
                && energia[Nativo.PosicionHayBaterias] != 0
                && energia[Nativo.PosicionBateriasDeSai] == 0,
            ModernStandby = energiaLeida && energia[Nativo.PosicionModernStandby] != 0,
            Disco = LeerTipoDeDisco(Rutas.DiscoWindows),
            EstadoVbs = estadoVbs,
            IntegridadDeMemoria = integridad,
        };
    }

    private static string NombreEdicion(string edicion) => edicion switch
    {
        "Core" or "CoreN" => "Home",
        "CoreSingleLanguage" => "Home Single Language",
        "CoreCountrySpecific" => "Home China",
        "Professional" or "ProfessionalN" => "Pro",
        "ProfessionalWorkstation" => "Pro for Workstations",
        _ => edicion,
    };

    private static double LeerRamInstalada() =>
        Nativo.GetPhysicallyInstalledSystemMemory(out ulong kilobytes) && kilobytes > 0
            ? kilobytes / (1024.0 * 1024)
            : UsoMemoria.Leer().TotalGb;

    /// <summary>Pregunta al disco si le cuesta saltar de un sitio a otro: a los HDD (con plato giratorio) sí, a los SSD no.</summary>
    private static TipoDisco LeerTipoDeDisco(char letra)
    {
        using SafeFileHandle disco = Nativo.CreateFileW(@"\\.\" + letra + ":", 0,
            Nativo.FILE_SHARE_READ | Nativo.FILE_SHARE_WRITE, IntPtr.Zero, Nativo.OPEN_EXISTING, 0, IntPtr.Zero);
        if (disco.IsInvalid) return TipoDisco.Desconocido;

        var pregunta = new Nativo.STORAGE_PROPERTY_QUERY { PropertyId = Nativo.StorageDeviceSeekPenaltyProperty };
        bool contestado = Nativo.DeviceIoControl(disco, Nativo.IOCTL_STORAGE_QUERY_PROPERTY,
            ref pregunta, Marshal.SizeOf<Nativo.STORAGE_PROPERTY_QUERY>(),
            out Nativo.DEVICE_SEEK_PENALTY_DESCRIPTOR respuesta, Marshal.SizeOf<Nativo.DEVICE_SEEK_PENALTY_DESCRIPTOR>(),
            out uint bytes, IntPtr.Zero);
        if (!contestado || bytes < 9) return TipoDisco.Desconocido;
        return respuesta.IncursSeekPenalty == 0 ? TipoDisco.Ssd : TipoDisco.Hdd;
    }

    private static (int Estado, bool? Integridad) LeerVbs()
    {
        ResultadoProceso resultado = Ejecutor.PowerShell(
            @"$d = Get-CimInstance -Namespace 'root\Microsoft\Windows\DeviceGuard' -ClassName 'Win32_DeviceGuard' -ErrorAction Stop; " +
            "'VBS=' + $d.VirtualizationBasedSecurityStatus; " +
            "'HVCI=' + [int]($d.SecurityServicesRunning -contains 2)", 30);

        int estado = -1;
        bool? integridad = null;
        foreach (string linea in resultado.Lineas)
        {
            if (linea.StartsWith("VBS=", StringComparison.Ordinal) && int.TryParse(linea[4..], out int leido))
                estado = leido;
            else if (linea.StartsWith("HVCI=", StringComparison.Ordinal))
                integridad = linea == "HVCI=1";
        }
        return (estado, integridad);
    }

    private static bool BuscarRecall()
    {
        ResultadoProceso resultado = Ejecutor.PowerShell(
            "(Get-WindowsOptionalFeature -Online -FeatureName 'Recall' -ErrorAction Stop).State", 120);
        return resultado.Correcto && Array.Exists(resultado.Lineas, linea => linea == "Enabled");
    }
}
