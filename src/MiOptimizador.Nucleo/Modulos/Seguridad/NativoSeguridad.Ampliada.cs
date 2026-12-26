using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Las funciones de Windows que añade la versión 2.1 a la auditoría. Como las demás de NativoSeguridad, solo leen:
/// ninguna cambia nada. Medidas de las estructuras comprobadas en x64.
/// </summary>
internal static partial class NativoSeguridad
{
    // ---------- Protección DMA del kernel (ntdll.dll) ----------

    /// <summary>SystemDmaGuardPolicyInformation: un BOOLEAN (1 byte). Es lo que enseña «Información del sistema».</summary>
    public const int SystemDmaGuardPolicyInformation = 202;

    [DllImport("ntdll.dll", ExactSpelling = true)]
    public static extern int NtQuerySystemInformation(int SystemInformationClass, out byte SystemInformation,
        uint SystemInformationLength, out uint ReturnLength);

    // ---------- Estilo de partición del disco (kernel32.dll) ----------

    /// <summary>
    /// CTL_CODE(IOCTL_DISK_BASE, 0x12, METHOD_BUFFERED, FILE_ANY_ACCESS): pregunta por la partición sin leer ni escribir
    /// el disco, así que basta abrirlo sin permisos de lectura ni de escritura.
    /// </summary>
    public const uint IOCTL_DISK_GET_PARTITION_INFO_EX = 0x00070048;

    /// <summary>PARTITION_INFORMATION_EX.PartitionStyle (el primer int): 0 MBR, 1 GPT, 2 RAW.</summary>
    public const int PARTITION_STYLE_MBR = 0;
    public const int PARTITION_STYLE_GPT = 1;
    public const int PARTITION_STYLE_RAW = 2;

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeviceIoControl(SafeFileHandle hDevice, uint dwIoControlCode, IntPtr lpInBuffer,
        uint nInBufferSize, [Out] byte[] lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

    // ---------- Cuentas y grupos locales (netapi32.dll) ----------

    public const int NERR_Success = 0;
    public const int MAX_PREFERRED_LENGTH = -1;
    public const int FILTER_NORMAL_ACCOUNT = 0x0002;
    public const uint UF_ACCOUNTDISABLE = 0x0002;

    /// <summary>24 bytes en x64. lgrmi2_sidusage es un SID_NAME_USE.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct LOCALGROUP_MEMBERS_INFO_2
    {
        public IntPtr lgrmi2_sid;
        public int lgrmi2_sidusage;
        public IntPtr lgrmi2_domainandname;
    }

    /// <summary>32 bytes en x64. El nombre completo y el comentario no se leen: pueden llevar el nombre real de alguien.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct USER_INFO_20
    {
        public IntPtr usri20_name;
        public IntPtr usri20_full_name;
        public IntPtr usri20_comment;
        public uint usri20_flags;
        public uint usri20_user_id;
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern int NetLocalGroupGetMembers(string? servername, string localgroupname, int level, out IntPtr bufptr,
        int prefmaxlen, out int entriesread, out int totalentries, ref nuint resumehandle);

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern int NetUserEnum(string? servername, int level, int filter, out IntPtr bufptr, int prefmaxlen,
        out int entriesread, out int totalentries, ref uint resume_handle);

    [DllImport("netapi32.dll", ExactSpelling = true)]
    public static extern int NetApiBufferFree(IntPtr Buffer);
}
