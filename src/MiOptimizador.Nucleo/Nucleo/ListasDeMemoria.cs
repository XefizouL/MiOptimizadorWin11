using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// Lo que se puede vaciar de la memoria RAM, con los números que entiende Windows. El 0 y el 1 son órdenes internas de
/// SysMain y no se mandan nunca.
/// </summary>
internal enum OrdenMemoria
{
    /// <summary>Obliga a todos los programas a soltar la memoria que están usando (sus «conjuntos de trabajo»).</summary>
    VaciarWorkingSets = 2,

    /// <summary>Escribe en el disco la memoria modificada. No deja RAM libre: esos datos pasan a «en espera».</summary>
    VolcarModificada = 3,

    /// <summary>Vacía toda la memoria en espera, la caché de Windows.</summary>
    VaciarEnEspera = 4,

    /// <summary>Vacía solo la memoria en espera de prioridad 0, la menos importante. Es la orden suave.</summary>
    VaciarEnEsperaBaja = 5,
}

/// <summary>
/// Cómo está repartida la memoria RAM en un momento dado, en bytes. En uso, modificada, en espera y libre suman el total.
/// </summary>
/// <param name="Total">Toda la RAM que puede usar Windows.</param>
/// <param name="EnUso">Lo que usan ahora los programas y el propio Windows. Incluye la memoria comprimida.</param>
/// <param name="Modificada">Datos cambiados que hay que escribir en el disco antes de poder reutilizar ese sitio.</param>
/// <param name="EnEspera">
/// Caché: lo que se ha usado hace poco, guardado por si vuelve a hacer falta. Windows la suelta sola cuando otro la necesita.
/// </param>
/// <param name="EnEsperaBaja">La parte de «en espera» de prioridad 0, la menos importante. Ya está contada en EnEspera.</param>
/// <param name="Libre">Sin usar, contando la que Windows ya ha puesto a cero.</param>
/// <param name="Comprimida">
/// RAM que ocupa la memoria comprimida (ya contada en EnUso), o -1 si no se sabe: pasa cuando la compresión está apagada.
/// </param>
/// <param name="Leido">Cuándo se ha leído.</param>
internal sealed record EstadoMemoria(long Total, long EnUso, long Modificada, long EnEspera, long EnEsperaBaja, long Libre,
    long Comprimida, DateTime Leido);

/// <summary>Las listas de memoria de Windows: leerlas y vaciarlas. Las pruebas automáticas usan unas de mentira.</summary>
internal interface IListasDeMemoria
{
    /// <summary>Cómo está repartida la memoria ahora. Solo lee.</summary>
    /// <exception cref="ErrorDeMemoria">Windows no lo ha dicho.</exception>
    EstadoMemoria Leer();

    /// <summary>Vacía esa lista una sola vez. Puede tardar unos segundos.</summary>
    /// <exception cref="ErrorDeMemoria">Windows no lo ha permitido o no ha podido hacerlo.</exception>
    void Ejecutar(OrdenMemoria orden);
}

/// <summary>No se ha podido leer o vaciar la memoria.</summary>
/// <param name="mensaje">Qué ha pasado, con palabras sencillas.</param>
/// <param name="estado">
/// El código de Windows (NTSTATUS), por ejemplo 0xC0000061 cuando falta un privilegio. 0 si el fallo no trae código.
/// </param>
internal sealed class ErrorDeMemoria(string mensaje, int estado) : Exception(mensaje)
{
    public int Estado { get; } = estado;
}

/// <summary>
/// Las listas de memoria de verdad. Leer no necesita nada especial. Vaciar necesita un privilegio que los administradores
/// tienen, pero apagado: se enciende justo antes de cada orden y se vuelve a apagar al acabar. No repite nada solo.
/// </summary>
internal sealed class ListasDeMemoriaDeWindows : IListasDeMemoria
{
    /// <summary>El proceso de Windows donde se guarda la memoria comprimida. Si la compresión está apagada, no existe.</summary>
    private const string ProcesoDeCompresion = "Memory Compression";

    /// <summary>Una orden cada vez: así ninguna apaga el privilegio mientras otra lo está usando.</summary>
    private static readonly Lock Cerrojo = new();

    /// <summary>
    /// Lee las listas y el total de RAM. El total sale de GlobalMemoryStatusEx (ullTotalPhys), que es el número de páginas
    /// físicas por lo que ocupa cada una.
    /// </summary>
    public EstadoMemoria Leer()
    {
        int estado = NativoMemoria.NtQuerySystemInformation(NativoMemoria.SystemMemoryListInformation,
            out NativoMemoria.SYSTEM_MEMORY_LIST_INFORMATION listas,
            Marshal.SizeOf<NativoMemoria.SYSTEM_MEMORY_LIST_INFORMATION>(), out _);
        if (estado < 0)
            throw new ErrorDeMemoria("Windows no ha dicho cómo está repartida la memoria: " + Explicar(estado), estado);

        var ram = new Nativo.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Nativo.MEMORYSTATUSEX>() };
        if (!Nativo.GlobalMemoryStatusEx(ref ram))
        {
            int error = Marshal.GetLastPInvokeError();
            throw new ErrorDeMemoria("Windows no ha dicho cuánta memoria hay: " + TextoDeWindows(error), DesdeWin32(error));
        }
        return Calcular(listas, (long)ram.ullTotalPhys, Environment.SystemPageSize, LeerComprimida(), DateTime.Now);
    }

    public void Ejecutar(OrdenMemoria orden)
    {
        // Solo las cuatro órdenes de vaciar: el 0 y el 1 son de SysMain.
        if (!Enum.IsDefined(orden))
            throw new ErrorDeMemoria($"La orden {(int)orden} no existe.", NativoMemoria.STATUS_INVALID_PARAMETER);

        lock (Cerrojo)
        {
            EncenderPrivilegio();
            try
            {
                int valor = (int)orden;
                int estado = NativoMemoria.NtSetSystemInformation(NativoMemoria.SystemMemoryListInformation, ref valor,
                    sizeof(int));
                if (estado < 0) throw new ErrorDeMemoria("Windows no ha podido hacerlo: " + Explicar(estado), estado);
            }
            finally
            {
                // Los administradores lo tienen apagado mientras no hace falta: se deja igual que estaba.
                AjustarPrivilegio(encendido: false);
            }
        }
    }

    /// <summary>
    /// Solo cuentas, sin llamar a Windows, para poder probarlas. «En uso» es lo que queda al quitar del total la memoria
    /// libre, la modificada y la que está en espera, y nunca baja de 0.
    /// </summary>
    /// <param name="listas">Lo que contesta Windows, en páginas. Las dos listas de 8 tienen que estar rellenas.</param>
    /// <param name="total">Bytes de RAM.</param>
    /// <param name="pagina">Bytes que ocupa cada página: 4096 en Windows.</param>
    /// <param name="comprimida">Bytes de memoria comprimida, o -1 si no se sabe.</param>
    /// <param name="leido">Cuándo se ha leído.</param>
    public static EstadoMemoria Calcular(NativoMemoria.SYSTEM_MEMORY_LIST_INFORMATION listas, long total, long pagina,
        long comprimida, DateTime leido)
    {
        long Bytes(UIntPtr cuantas) => (long)cuantas.ToUInt64() * pagina;

        long enEspera = 0;
        foreach (UIntPtr paginas in listas.PageCountByPriority) enEspera += Bytes(paginas);
        // RepurposedPagesByPriority es un contador desde que arrancó Windows, no memoria, y la modificada que va al archivo
        // de paginación ya está dentro de ModifiedPageCount: ninguno de los dos se suma.
        long libre = Bytes(listas.ZeroPageCount) + Bytes(listas.FreePageCount);
        long modificada = Bytes(listas.ModifiedPageCount) + Bytes(listas.ModifiedNoWritePageCount);
        long enUso = Math.Max(0, total - libre - modificada - enEspera);
        return new EstadoMemoria(total, enUso, modificada, enEspera, Bytes(listas.PageCountByPriority[0]), libre, comprimida,
            leido);
    }

    /// <returns>
    /// Bytes que ocupa en la RAM la memoria comprimida, o -1 si no se sabe (con la compresión apagada no existe).
    /// </returns>
    private static long LeerComprimida()
    {
        Process[] procesos = [];
        try
        {
            // Su memoria se lee de la lista de procesos de Windows, sin abrirlo, así que vale aunque Windows lo proteja.
            // El de verdad va en la sesión 0, la de los servicios: si otro programa se llamara igual, se prefiere ese.
            procesos = Process.GetProcessesByName(ProcesoDeCompresion);
            Process? compresion = Array.Find(procesos, proceso => proceso.SessionId == 0) ?? procesos.FirstOrDefault();
            return compresion?.WorkingSet64 ?? -1;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return -1;
        }
        finally
        {
            foreach (Process abierto in procesos) abierto.Dispose();
        }
    }

    /// <exception cref="ErrorDeMemoria">Esta cuenta no tiene el privilegio, o Windows no ha dejado encenderlo.</exception>
    private static void EncenderPrivilegio()
    {
        int error = AjustarPrivilegio(encendido: true);
        if (error == NativoMemoria.ERROR_NOT_ALL_ASSIGNED)
        {
            throw new ErrorDeMemoria("Esta cuenta no tiene el privilegio de Windows que hace falta para vaciar la memoria " +
                $"({NativoMemoria.SE_PROF_SINGLE_PROCESS_NAME}).", NativoMemoria.STATUS_PRIVILEGE_NOT_HELD);
        }
        if (error != 0)
        {
            throw new ErrorDeMemoria("Windows no ha dejado encender el privilegio para vaciar la memoria: " +
                TextoDeWindows(error), DesdeWin32(error));
        }
    }

    /// <summary>Enciende o apaga, solo en este programa, el privilegio que hace falta para vaciar la memoria.</summary>
    /// <returns>0 si ha ido bien; si no, el error de Windows (1300 = esta cuenta no tiene el privilegio).</returns>
    private static int AjustarPrivilegio(bool encendido)
    {
        if (!Nativo.OpenProcessToken(NativoMemoria.GetCurrentProcess(),
                NativoMemoria.TOKEN_ADJUST_PRIVILEGES | NativoMemoria.TOKEN_QUERY, out IntPtr permiso))
            return Marshal.GetLastPInvokeError();
        try
        {
            if (!NativoMemoria.LookupPrivilegeValueW(null, NativoMemoria.SE_PROF_SINGLE_PROCESS_NAME,
                    out NativoMemoria.LUID luid))
                return Marshal.GetLastPInvokeError();
            var nuevos = new NativoMemoria.TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = encendido ? NativoMemoria.SE_PRIVILEGE_ENABLED : 0,
            };
            // Puede contestar que sí sin haber cambiado nada: por eso se mira siempre el último error (0 o 1300).
            _ = NativoMemoria.AdjustTokenPrivileges(permiso, false, ref nuevos, 0, IntPtr.Zero, IntPtr.Zero);
            return Marshal.GetLastPInvokeError();
        }
        finally
        {
            Nativo.CloseHandle(permiso);
        }
    }

    /// <summary>El código de Windows con su propia explicación, en el idioma de Windows.</summary>
    private static string Explicar(int estado)
    {
        int error = unchecked((int)NativoMemoria.RtlNtStatusToDosError(estado));
        string codigo = $"código 0x{estado:X8}";
        return error is 0 or NativoMemoria.ERROR_MR_MID_NOT_FOUND ? codigo : $"{TextoDeWindows(error)} ({codigo})";
    }

    private static string TextoDeWindows(int error) => new Win32Exception(error).Message.TrimEnd('.', ' ');

    /// <summary>
    /// Un error de Win32 escrito como NTSTATUS (NTSTATUS_FROM_WIN32), para que Estado sea siempre del mismo tipo.
    /// </summary>
    private static int DesdeWin32(int error) => unchecked((int)0xC0070000) | (error & 0xFFFF);
}

/// <summary>
/// Funciones internas de Windows (ntdll) para ver y vaciar las listas de memoria, y lo necesario para encender un
/// privilegio. Microsoft no documenta las de las listas: los números y la forma de los datos son los de las cabeceras
/// públicas que usan las herramientas de diagnóstico de memoria, comprobados en Windows 11 de 64 bits.
/// </summary>
internal static class NativoMemoria
{
    // ---------- Privilegios del propio programa ----------

    public const uint TOKEN_QUERY = 0x8;
    public const uint TOKEN_ADJUST_PRIVILEGES = 0x20;
    public const uint SE_PRIVILEGE_ENABLED = 0x2;
    public const int ERROR_NOT_ALL_ASSIGNED = 1300;

    /// <summary>Lo que devuelve RtlNtStatusToDosError cuando el código no tiene equivalente.</summary>
    public const int ERROR_MR_MID_NOT_FOUND = 317;

    /// <summary>Hace falta para vaciar las listas de memoria. Los administradores lo tienen, pero apagado.</summary>
    public const string SE_PROF_SINGLE_PROCESS_NAME = "SeProfileSingleProcessPrivilege";

    [StructLayout(LayoutKind.Sequential)]
    public struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    /// <summary>TOKEN_PRIVILEGES con un solo privilegio: el único de la lista va aquí mismo. Ocupa 16 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID Luid;
        public uint Attributes;
    }

    /// <returns>Un identificador especial (-1) del propio programa: no hace falta cerrarlo.</returns>
    [DllImport("kernel32.dll")]
    public static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool LookupPrivilegeValueW(string? equipo, string nombre, out LUID luid);

    /// <remarks>
    /// Puede devolver true sin haber cambiado nada: hay que mirar si el último error es ERROR_NOT_ALL_ASSIGNED.
    /// </remarks>
    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AdjustTokenPrivileges(IntPtr permiso, [MarshalAs(UnmanagedType.Bool)] bool quitarTodos,
        ref TOKEN_PRIVILEGES nuevos, uint bytesAnteriores, IntPtr anteriores, IntPtr bytesDevueltos);

    // ---------- Listas de memoria ----------

    /// <summary>SystemMemoryListInformation (80): leer las listas o mandar una orden de vaciar.</summary>
    public const int SystemMemoryListInformation = 0x50;

    public const int STATUS_INVALID_PARAMETER = unchecked((int)0xC000000D);
    public const int STATUS_PRIVILEGE_NOT_HELD = unchecked((int)0xC0000061);

    /// <summary>
    /// SYSTEM_MEMORY_LIST_INFORMATION: 22 números del tamaño de un puntero, 176 bytes en 64 bits. Todo en páginas.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_MEMORY_LIST_INFORMATION
    {
        /// <summary>Libres y ya puestas a cero.</summary>
        public UIntPtr ZeroPageCount;

        public UIntPtr FreePageCount;

        /// <summary>Modificadas: hay que escribirlas en el disco antes de reutilizarlas.</summary>
        public UIntPtr ModifiedPageCount;

        public UIntPtr ModifiedNoWritePageCount;

        /// <summary>Defectuosas: casi siempre 0.</summary>
        public UIntPtr BadPageCount;

        /// <summary>«En espera», separada por prioridad de 0 a 7. La 0 es la menos importante.</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public UIntPtr[] PageCountByPriority;

        /// <summary>Contadores acumulados desde que arrancó Windows, no tamaños de lista.</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public UIntPtr[] RepurposedPagesByPriority;

        /// <summary>La parte de ModifiedPageCount que va al archivo de paginación.</summary>
        public UIntPtr ModifiedPageCountPageFile;
    }

    /// <returns>NTSTATUS: 0 o positivo si ha ido bien.</returns>
    [DllImport("ntdll.dll")]
    public static extern int NtQuerySystemInformation(int clase, out SYSTEM_MEMORY_LIST_INFORMATION datos, int bytes,
        out int bytesDevueltos);

    /// <param name="orden">Uno de los números de <see cref="OrdenMemoria"/>, como número de 4 bytes.</param>
    /// <returns>NTSTATUS: 0 o positivo si ha ido bien.</returns>
    [DllImport("ntdll.dll")]
    public static extern int NtSetSystemInformation(int clase, ref int orden, int bytes);

    [DllImport("ntdll.dll")]
    public static extern uint RtlNtStatusToDosError(int estado);
}
