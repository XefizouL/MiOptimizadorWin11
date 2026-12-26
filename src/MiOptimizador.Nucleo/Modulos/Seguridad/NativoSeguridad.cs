using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Funciones de Windows que usa la auditoría de seguridad. Todas leen; ninguna cambia nada. Las DLL se cargan solo desde
/// System32 por el [assembly: DefaultDllImportSearchPaths] de Nativo.cs. Medidas de las estructuras comprobadas en x64.
/// </summary>
internal static partial class NativoSeguridad
{
    // ---------- Chip de seguridad TPM (tbs.dll) ----------

    public const uint TBS_SUCCESS = 0;
    public const uint TBS_E_SERVICE_NOT_RUNNING = 0x80284008;
    public const uint TBS_E_TPM_NOT_FOUND = 0x8028400F;
    public const uint TBS_E_SERVICE_DISABLED = 0x80284010;
    public const uint TPM_VERSION_12 = 1;
    public const uint TPM_VERSION_20 = 2;

    /// <summary>16 bytes. Con otra medida, Windows contesta TBS_E_BAD_PARAMETER.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TPM_DEVICE_INFO
    {
        public uint structVersion;
        public uint tpmVersion;
        public uint tpmInterfaceType;
        public uint tpmImpRevision;
    }

    [DllImport("tbs.dll", ExactSpelling = true)]
    public static extern uint Tbsi_GetDeviceInfo(uint Size, ref TPM_DEVICE_INFO Info);

    // ---------- Tipo de firmware (kernel32.dll) ----------

    public const int FirmwareTypeUnknown = 0;
    public const int FirmwareTypeBios = 1;
    public const int FirmwareTypeUefi = 2;

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetFirmwareType(out int FirmwareType);

    // ---------- Integridad de código (ntdll.dll) ----------

    public const int SystemCodeIntegrityInformation = 103;
    public const uint CODEINTEGRITY_OPTION_HVCI_KMCI_ENABLED = 0x400;
    public const uint CODEINTEGRITY_OPTION_HVCI_IUM_ENABLED = 0x2000;

    /// <summary>8 bytes. Length lo pone quien llama.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_CODEINTEGRITY_INFORMATION
    {
        public uint Length;
        public uint CodeIntegrityOptions;
    }

    [DllImport("ntdll.dll", ExactSpelling = true)]
    public static extern int NtQuerySystemInformation(int SystemInformationClass,
        ref SYSTEM_CODEINTEGRITY_INFORMATION SystemInformation, uint SystemInformationLength, out uint ReturnLength);

    // ---------- Puertos en escucha (iphlpapi.dll) ----------

    public const uint AF_INET = 2;
    public const uint AF_INET6 = 23;
    public const int TCP_TABLE_OWNER_PID_LISTENER = 3;
    public const int UDP_TABLE_OWNER_PID = 1;
    public const uint NO_ERROR = 0;
    public const uint ERROR_INSUFFICIENT_BUFFER = 122;
    public const uint MIB_TCP_STATE_LISTEN = 2;

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    public static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref uint pdwSize,
        [MarshalAs(UnmanagedType.Bool)] bool bOrder, uint ulAf, int TableClass, uint Reserved);

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    public static extern uint GetExtendedUdpTable(IntPtr pUdpTable, ref uint pdwSize,
        [MarshalAs(UnmanagedType.Bool)] bool bOrder, uint ulAf, int TableClass, uint Reserved);

    // ---------- Firma digital (wintrust.dll, crypt32.dll) ----------

    public const uint WTD_UI_NONE = 2;
    public const uint WTD_REVOKE_NONE = 0;
    public const uint WTD_CHOICE_FILE = 1;
    public const uint WTD_CHOICE_CATALOG = 2;
    public const uint WTD_STATEACTION_VERIFY = 1;
    public const uint WTD_STATEACTION_CLOSE = 2;
    public const uint WTD_REVOCATION_CHECK_NONE = 0x10;
    public const uint WTD_CACHE_ONLY_URL_RETRIEVAL = 0x1000;
    public const uint CERT_NAME_SIMPLE_DISPLAY_TYPE = 4;

    /// <summary>32 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        public IntPtr pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    /// <summary>72 bytes; hCatAdmin en el byte 64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WINTRUST_CATALOG_INFO
    {
        public uint cbStruct;
        public uint dwCatalogVersion;
        public IntPtr pcwszCatalogFilePath;
        public IntPtr pcwszMemberTag;
        public IntPtr pcwszMemberFilePath;
        public IntPtr hMemberFile;
        public IntPtr pbCalculatedFileHash;
        public uint cbCalculatedFileHash;
        public IntPtr pcCatalogContext;
        public IntPtr hCatAdmin;
    }

    /// <summary>88 bytes: pUnion 40, dwStateAction 48, hWVTStateData 56, dwProvFlags 72, pSignatureSettings 80.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WINTRUST_DATA
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pUnion;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    /// <summary>524 bytes.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct CATALOG_INFO
    {
        public uint cbStruct;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string wszCatalogFile;
    }

    /// <returns>0 si la firma es válida. Es un LONG, aunque se parezca a un HRESULT.</returns>
    [DllImport("wintrust.dll", ExactSpelling = true)]
    public static extern int WinVerifyTrust(IntPtr hwnd, ref Guid pgActionID, ref WINTRUST_DATA pWVTData);

    [DllImport("wintrust.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CryptCATAdminAcquireContext2(out IntPtr phCatAdmin, ref Guid pgSubsystem,
        string pwszHashAlgorithm, IntPtr pStrongHashPolicy, uint dwFlags);

    [DllImport("wintrust.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CryptCATAdminCalcHashFromFileHandle2(IntPtr hCatAdmin, SafeFileHandle hFile,
        ref uint pcbHash, [Out] byte[]? pbHash, uint dwFlags);

    [DllImport("wintrust.dll", SetLastError = true, ExactSpelling = true)]
    public static extern IntPtr CryptCATAdminEnumCatalogFromHash(IntPtr hCatAdmin, byte[] pbHash, uint cbHash,
        uint dwFlags, IntPtr phPrevCatInfo);

    [DllImport("wintrust.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CryptCATCatalogInfoFromContext(IntPtr hCatInfo, ref CATALOG_INFO psCatInfo, uint dwFlags);

    [DllImport("wintrust.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CryptCATAdminReleaseCatalogContext(IntPtr hCatAdmin, IntPtr hCatInfo, uint dwFlags);

    [DllImport("wintrust.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CryptCATAdminReleaseContext(IntPtr hCatAdmin, uint dwFlags);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    public static extern IntPtr WTHelperProvDataFromStateData(IntPtr hStateData);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    public static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr pProvData, uint idxSigner,
        [MarshalAs(UnmanagedType.Bool)] bool fCounterSigner, uint idxCounterSigner);

    [DllImport("wintrust.dll", ExactSpelling = true)]
    public static extern IntPtr WTHelperGetProvCertFromChain(IntPtr pSgnr, uint idxCert);

    /// <returns>Caracteres escritos, contando el nulo del final.</returns>
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern uint CertGetNameStringW(IntPtr pCertContext, uint dwType, uint dwFlags, IntPtr pvTypePara,
        [Out] char[] pszNameString, uint cchNameString);

    // ---------- Propiedades del Explorador: cifrado BitLocker (shell32, ole32) ----------

    public const ushort VT_I4 = 3;
    public const ushort VT_UI4 = 19;

    /// <summary>20 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    /// <summary>24 bytes en x64. Solo se usan vt y el número que va al principio de la unión (p1).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PROPVARIANT
    {
        public ushort vt;
        public ushort wReserved1;
        public ushort wReserved2;
        public ushort wReserved3;
        public IntPtr p1;
        public IntPtr p2;
    }

    /// <summary>Solo se declaran los huecos en su orden. SetValue y Commit no se llaman nunca: esto solo lee.</summary>
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);

        [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);

        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);

        [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT propvar);

        [PreserveSig] int Commit();
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern int SHGetPropertyStoreFromParsingName(string pszPath, IntPtr pbc, int flags,
        ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? ppv);

    [DllImport("ole32.dll", ExactSpelling = true)]
    public static extern int PropVariantClear(ref PROPVARIANT pvar);

    // ---------- Rutas ----------

    /// <summary>Cambia los nombres cortos (C:\Users\NOMBRE~1) por los largos. Solo funciona si la ruta existe.</summary>
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern uint GetLongPathNameW(string lpszShortPath, [Out] char[] lpszLongPath, uint cchBuffer);

    // ---------- Centro de seguridad de Windows (wscapi) y Firewall (FirewallAPI): COM ----------

    /// <summary>CLSID de WSCProductList (iwscapi.h). Solo existe en los Windows de escritorio, no en Windows Server.</summary>
    public static readonly Guid ClaseListaDeProductos = new("17072F7B-9ABE-4A74-A261-1EB76B55107A");

    /// <summary>CLSID de NetFwPolicy2 (netfw.h).</summary>
    public static readonly Guid ClaseFirewall = new("E2B3C97F-6AE1-41AC-817A-F6F92166D7DD");

    /// <summary>IWSCProductList (iwscapi.h). Initialize solo se puede llamar una vez por objeto.</summary>
    [ComImport, Guid("722A338C-6E8E-4E72-AC27-1417FB0C81C2"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    public interface IWSCProductList
    {
        [PreserveSig] int Initialize(uint provider);

        [PreserveSig] int get_Count(out int count);

        [PreserveSig] int get_Item(uint index, [MarshalAs(UnmanagedType.Interface)] out IWscProduct? product);
    }

    /// <summary>IWscProduct (iwscapi.h), con los huecos en su orden.</summary>
    [ComImport, Guid("8C38232E-3A45-4A27-92B0-1A16A975F669"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    public interface IWscProduct
    {
        [PreserveSig] int get_ProductName([MarshalAs(UnmanagedType.BStr)] out string? name);

        /// <summary>WSC_SECURITY_PRODUCT_STATE: 0 activo, 1 apagado, 2 en pausa, 3 caducado.</summary>
        [PreserveSig] int get_ProductState(out int state);

        /// <summary>WSC_SECURITY_SIGNATURE_STATUS: 0 sin actualizar, 1 al día.</summary>
        [PreserveSig] int get_SignatureStatus(out int status);

        [PreserveSig] int get_RemediationPath([MarshalAs(UnmanagedType.BStr)] out string? path);

        [PreserveSig] int get_ProductStateTimestamp([MarshalAs(UnmanagedType.BStr)] out string? timestamp);

        [PreserveSig] int get_ProductGuid([MarshalAs(UnmanagedType.BStr)] out string? guid);

        [PreserveSig] int get_ProductIsDefault(out int isDefault);
    }

    /// <summary>
    /// INetFwPolicy2 (netfw.h): solo los dos primeros huecos, los de leer. Los put_* que vienen detrás no se declaran
    /// para que nadie pueda llamarlos por error.
    /// </summary>
    [ComImport, Guid("98325047-C671-4174-8D81-DEFCD3F03186"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    public interface INetFwPolicy2
    {
        /// <summary>Perfiles de red en uso: 1 dominio, 2 privada, 4 pública (puede haber varios a la vez).</summary>
        [PreserveSig] int get_CurrentProfileTypes(out int profileTypesBitmask);

        [PreserveSig] int get_FirewallEnabled(int profileType, [MarshalAs(UnmanagedType.VariantBool)] out bool enabled);
    }
}
