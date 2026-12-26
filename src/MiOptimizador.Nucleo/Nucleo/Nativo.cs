using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Las DLL de Windows se cargan solo desde System32: así nadie puede colar una DLL falsa junto al .exe.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Funciones de Windows que .NET no ofrece directamente. Nombres y tipos según la documentación de Microsoft.</summary>
internal static class Nativo
{
    // ---------- Memoria física ----------

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX estado);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetPhysicallyInstalledSystemMemory(out ulong kilobytes);

    // ---------- Energía ----------

    // Posiciones dentro de SYSTEM_POWER_CAPABILITIES (76 bytes).
    public const int PosicionModernStandby = 20;     // AoAc
    public const int PosicionHayBaterias = 30;       // SystemBatteriesPresent
    public const int PosicionBateriasDeSai = 31;     // BatteriesAreShortTerm

    [DllImport("powrprof.dll", SetLastError = true)]
    public static extern byte GetPwrCapabilities([Out] byte[] capacidades);

    [DllImport("powrprof.dll")]
    public static extern uint PowerGetActiveScheme(IntPtr claveRaiz, out IntPtr plan);

    [DllImport("powrprof.dll")]
    public static extern uint PowerSetActiveScheme(IntPtr claveRaiz, ref Guid plan);

    [DllImport("powrprof.dll")]
    public static extern uint PowerReadFriendlyName(IntPtr claveRaiz, ref Guid plan, IntPtr subgrupo, IntPtr ajuste,
        [Out] byte[] nombre, ref uint bytes);

    // El modo de energía de Configuración > Sistema > Energía, solo para cuando el equipo está enchufado (AC).
    [DllImport("powrprof.dll")]
    public static extern uint PowerGetUserConfiguredACPowerMode(out Guid modo);

    [DllImport("powrprof.dll")]
    public static extern uint PowerSetUserConfiguredACPowerMode(ref Guid modo);

    [DllImport("kernel32.dll")]
    public static extern IntPtr LocalFree(IntPtr memoria);

    // ---------- Disco ----------

    public const uint FILE_SHARE_READ = 0x1;
    public const uint FILE_SHARE_WRITE = 0x2;
    public const uint FILE_SHARE_DELETE = 0x4;
    public const uint OPEN_EXISTING = 3;
    public const uint FILE_READ_ATTRIBUTES = 0x80;
    public const uint DELETE = 0x10000;
    public const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
    public const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
    public const uint VOLUME_NAME_NT = 0x2;
    public const int FileDispositionInfo = 4;
    public const int FileDispositionInfoEx = 21;

    /// <summary>DELETE, POSIX_SEMANTICS e IGNORE_READONLY_ATTRIBUTE: se borra al momento, aunque sea de solo lectura.</summary>
    public const uint BORRAR_YA = 0x1 | 0x2 | 0x10;

    public const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
    public const int StorageDeviceSeekPenaltyProperty = 7;

    [StructLayout(LayoutKind.Sequential)]
    public struct STORAGE_PROPERTY_QUERY
    {
        public int PropertyId;
        public int QueryType;
        public byte AdditionalParameters;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DEVICE_SEEK_PENALTY_DESCRIPTOR
    {
        public uint Version;
        public uint Size;
        public byte IncursSeekPenalty;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern SafeFileHandle CreateFileW(string nombre, uint acceso, uint comparticion, IntPtr seguridad,
        uint disposicion, uint atributos, IntPtr plantilla);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern uint GetFinalPathNameByHandleW(SafeFileHandle abierto, [Out] char[] ruta, uint caracteres, uint forma);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetFileInformationByHandle(SafeFileHandle abierto, int clase, ref uint dato, int bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeviceIoControl(SafeFileHandle dispositivo, uint codigo,
        ref STORAGE_PROPERTY_QUERY entrada, int bytesEntrada,
        out DEVICE_SEEK_PENALTY_DESCRIPTOR salida, int bytesSalida,
        out uint bytesDevueltos, IntPtr superpuesto);

    /// <summary>El nombre fijo de un disco, \\?\Volume{…}\, que no cambia aunque cambie su letra. Solo lo lee.</summary>
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetVolumeNameForVolumeMountPointW(string puntoDeMontaje, [Out] char[] nombre, uint caracteres);

    // ---------- Usuario de la sesión ----------

    public const int WTS_CURRENT_SESSION = -1;
    public const int WTSUserName = 5;
    public const int WTSDomainName = 7;

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool WTSQuerySessionInformationW(IntPtr servidor, int sesion, int dato,
        out IntPtr memoria, out int bytes);

    [DllImport("wtsapi32.dll")]
    public static extern void WTSFreeMemory(IntPtr memoria);

    // ---------- Procesos ----------

    public const uint TH32CS_SNAPPROCESS = 0x2;
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    public const int ProcessCommandLineInformation = 60;
    public static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public UIntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_MEMORY_COUNTERS_EX2
    {
        public uint cb;
        public uint PageFaultCount;
        public UIntPtr PeakWorkingSetSize;
        public UIntPtr WorkingSetSize;
        public UIntPtr QuotaPeakPagedPoolUsage;
        public UIntPtr QuotaPagedPoolUsage;
        public UIntPtr QuotaPeakNonPagedPoolUsage;
        public UIntPtr QuotaNonPagedPoolUsage;
        public UIntPtr PagefileUsage;
        public UIntPtr PeakPagefileUsage;
        public UIntPtr PrivateUsage;
        public UIntPtr PrivateWorkingSetSize;
        public ulong SharedCommitUsage;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr CreateToolhelp32Snapshot(uint opciones, uint proceso);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool Process32FirstW(IntPtr foto, ref PROCESSENTRY32W entrada);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool Process32NextW(IntPtr foto, ref PROCESSENTRY32W entrada);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr OpenProcess(uint acceso, [MarshalAs(UnmanagedType.Bool)] bool heredable, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(IntPtr identificador);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool K32GetProcessMemoryInfo(IntPtr proceso, ref PROCESS_MEMORY_COUNTERS_EX2 memoria, uint bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetProcessTimes(IntPtr proceso, out long creacion, out long salida, out long nucleo, out long usuario);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryFullProcessImageNameW(IntPtr proceso, uint opciones, [Out] char[] ruta, ref uint caracteres);

    [DllImport("ntdll.dll")]
    public static extern int NtQueryInformationProcess(IntPtr proceso, int clase, IntPtr memoria, int bytes, out int bytesDevueltos);

    // ---------- Abrir algo con el permiso normal de la persona ----------

    public const uint TOKEN_DUPLICATE = 0x2;
    public const int SecurityImpersonation = 2;
    public const int TokenPrimary = 1;

    /// <summary>Los que pide CreateProcessWithTokenW: ASSIGN_PRIMARY, DUPLICATE, QUERY, ADJUST_DEFAULT y ADJUST_SESSIONID.</summary>
    public const uint PERMISOS_PARA_ABRIR = 0x1 | 0x2 | 0x8 | 0x80 | 0x100;

    [StructLayout(LayoutKind.Sequential)]
    public struct STARTUPINFOW
    {
        public int cb;
        public IntPtr lpReserved;
        public IntPtr lpDesktop;
        public IntPtr lpTitle;
        public uint dwX;
        public uint dwY;
        public uint dwXSize;
        public uint dwYSize;
        public uint dwXCountChars;
        public uint dwYCountChars;
        public uint dwFillAttribute;
        public uint dwFlags;
        public ushort wShowWindow;
        public ushort cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_INFORMATION
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    /// <returns>La ventana del escritorio, o cero si el Explorador no está en marcha.</returns>
    [DllImport("user32.dll")]
    public static extern IntPtr GetShellWindow();

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool OpenProcessToken(IntPtr proceso, uint acceso, out IntPtr permiso);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DuplicateTokenEx(IntPtr permiso, uint acceso, IntPtr seguridad, int nivel, int tipo, out IntPtr copia);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CreateProcessWithTokenW(IntPtr permiso, uint perfil, string programa, [In, Out] char[] orden,
        uint opciones, IntPtr entorno, string? carpeta, ref STARTUPINFOW inicio, out PROCESS_INFORMATION abierto);

    // ---------- Ventanas ----------

    [return: MarshalAs(UnmanagedType.Bool)]
    public delegate bool VisitarVentana(IntPtr ventana, IntPtr dato);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumWindows(VisitarVentana visitar, IntPtr dato);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(IntPtr ventana);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowTextLengthW(IntPtr ventana);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr ventana, out uint pid);

    // ---------- Servicios ----------

    public const uint SC_MANAGER_CONNECT = 0x0001;
    public const uint SERVICE_CHANGE_CONFIG = 0x0002;
    public const uint SERVICE_QUERY_STATUS = 0x0004;
    public const uint SERVICE_START = 0x0010;
    public const uint SERVICE_STOP = 0x0020;
    public const uint SERVICE_CONTROL_STOP = 1;
    public const uint SERVICE_STOPPED = 1;
    public const uint SERVICE_START_PENDING = 2;
    public const uint SERVICE_STOP_PENDING = 3;
    public const uint SERVICE_RUNNING = 4;
    public const uint SERVICE_NO_CHANGE = 0xFFFFFFFF;
    public const uint SERVICE_CONFIG_DELAYED_AUTO_START_INFO = 3;

    [StructLayout(LayoutKind.Sequential)]
    public struct SERVICE_STATUS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SERVICE_DELAYED_AUTO_START_INFO
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool fDelayedAutostart;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr OpenSCManagerW(string? equipo, string? baseDatos, uint acceso);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr OpenServiceW(IntPtr gestor, string servicio, uint acceso);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseServiceHandle(IntPtr identificador);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryServiceStatus(IntPtr servicio, out SERVICE_STATUS estado);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ControlService(IntPtr servicio, uint orden, out SERVICE_STATUS estado);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool StartServiceW(IntPtr servicio, uint cuantosArgumentos, IntPtr argumentos);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ChangeServiceConfigW(IntPtr servicio, uint tipo, uint inicio, uint controlErrores,
        string? ruta, string? grupo, IntPtr etiqueta, string? dependencias, string? cuenta, string? clave, string? nombreVisible);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ChangeServiceConfig2W(IntPtr servicio, uint nivel, ref SERVICE_DELAYED_AUTO_START_INFO informacion);
}
