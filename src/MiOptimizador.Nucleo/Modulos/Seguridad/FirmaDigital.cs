using System.Runtime.InteropServices;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Comprueba la firma digital (Authenticode) de un programa sin usar Internet y sin abrirlo: primero la que lleva dentro
/// y, si no lleva, los catálogos de Windows (así van firmados muchos programas de System32).
/// </summary>
internal static class FirmaDigital
{
    public const int TRUST_E_PROVIDER_UNKNOWN = unchecked((int)0x800B0001);
    public const int TRUST_E_SUBJECT_FORM_UNKNOWN = unchecked((int)0x800B0003);
    public const int TRUST_E_NOSIGNATURE = unchecked((int)0x800B0100);
    public const int CERT_E_EXPIRED = unchecked((int)0x800B0101);
    public const int CERT_E_UNTRUSTEDROOT = unchecked((int)0x800B0109);
    public const int CERT_E_CHAINING = unchecked((int)0x800B010A);
    public const int CERT_E_REVOKED = unchecked((int)0x800B010C);
    public const int TRUST_E_EXPLICIT_DISTRUST = unchecked((int)0x800B0111);
    public const int TRUST_E_NO_SIGNER_CERT = unchecked((int)0x80096002);
    public const int TRUST_E_CERT_SIGNATURE = unchecked((int)0x80096004);
    public const int TRUST_E_BAD_DIGEST = unchecked((int)0x80096010);
    public const int CRYPT_E_REVOKED = unchecked((int)0x80092010);

    /// <summary>El de ERROR_FILE_NOT_FOUND: lo pone este programa cuando el archivo ya no existe.</summary>
    public const int ARCHIVO_NO_ENCONTRADO = unchecked((int)0x80070002);

    private static readonly Guid AccionGenerica = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");  // WINTRUST_ACTION_GENERIC_VERIFY_V2
    private static readonly Guid ComprobarDriver = new("F750E6C3-38EE-11d1-85E5-00C04FC295EE"); // DRIVER_ACTION_VERIFY

    /// <summary>Cómo de grave es cada respuesta: sin firma, amarillo; firma rota o falsa, rojo; otro error, sin datos.</summary>
    public static Semaforo Calificar(int codigo) => codigo switch
    {
        0 => Semaforo.Verde,
        TRUST_E_NOSIGNATURE or TRUST_E_SUBJECT_FORM_UNKNOWN or TRUST_E_PROVIDER_UNKNOWN or CERT_E_EXPIRED
            or ARCHIVO_NO_ENCONTRADO => Semaforo.Amarillo,
        TRUST_E_BAD_DIGEST or TRUST_E_EXPLICIT_DISTRUST or CERT_E_REVOKED or CRYPT_E_REVOKED or CERT_E_UNTRUSTEDROOT
            or CERT_E_CHAINING or TRUST_E_CERT_SIGNATURE or TRUST_E_NO_SIGNER_CERT => Semaforo.Rojo,
        _ => Semaforo.SinDatos,
    };

    /// <summary>La respuesta de Windows, en palabras sencillas.</summary>
    public static string Explicar(int codigo) => codigo switch
    {
        0 => "tiene firma digital válida",
        TRUST_E_NOSIGNATURE or TRUST_E_SUBJECT_FORM_UNKNOWN or TRUST_E_PROVIDER_UNKNOWN => "no tiene firma digital",
        CERT_E_EXPIRED => "su firma digital ha caducado",
        ARCHIVO_NO_ENCONTRADO => "el archivo ya no existe",
        TRUST_E_BAD_DIGEST => "su firma digital no coincide con el archivo: lo han modificado después de firmarlo",
        TRUST_E_EXPLICIT_DISTRUST or CERT_E_REVOKED or CRYPT_E_REVOKED => "su firma digital está marcada como no fiable",
        CERT_E_UNTRUSTEDROOT or CERT_E_CHAINING or TRUST_E_CERT_SIGNATURE or TRUST_E_NO_SIGNER_CERT =>
            "su firma digital no es de confianza",
        _ => $"no se ha podido comprobar su firma (error 0x{codigo:X8})",
    };

    public static FirmaDeArchivo Comprobar(string ruta)
    {
        // WinVerifyTrust también dice «sin firma» cuando no puede abrir el archivo: por eso se mira antes si existe.
        if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta)) return new FirmaDeArchivo(ARCHIVO_NO_ENCONTRADO, "");
        FirmaDeArchivo dentro = ComprobarArchivo(ruta);
        if (dentro.Codigo is not (TRUST_E_NOSIGNATURE or TRUST_E_SUBJECT_FORM_UNKNOWN or TRUST_E_PROVIDER_UNKNOWN))
            return dentro;
        return ComprobarCatalogo(ruta, "SHA256") ?? ComprobarCatalogo(ruta, "SHA1") ?? dentro;
    }

    private static FirmaDeArchivo ComprobarArchivo(string ruta)
    {
        IntPtr textoRuta = Marshal.StringToHGlobalUni(ruta);
        IntPtr datos = Marshal.AllocHGlobal(Marshal.SizeOf<NativoSeguridad.WINTRUST_FILE_INFO>());
        try
        {
            var archivo = new NativoSeguridad.WINTRUST_FILE_INFO
            {
                cbStruct = (uint)Marshal.SizeOf<NativoSeguridad.WINTRUST_FILE_INFO>(),
                pcwszFilePath = textoRuta,
            };
            Marshal.StructureToPtr(archivo, datos, false);
            (int codigo, string firmante) = Verificar(NativoSeguridad.WTD_CHOICE_FILE, datos);
            return new FirmaDeArchivo(codigo, firmante);
        }
        finally
        {
            Marshal.FreeHGlobal(datos);
            Marshal.FreeHGlobal(textoRuta);
        }
    }

    /// <returns>null si ningún catálogo de Windows contiene el archivo.</returns>
    private static FirmaDeArchivo? ComprobarCatalogo(string ruta, string algoritmo)
    {
        Guid subsistema = ComprobarDriver;
        if (!NativoSeguridad.CryptCATAdminAcquireContext2(out IntPtr admin, ref subsistema, algoritmo, IntPtr.Zero, 0))
            return null;
        try
        {
            using var archivo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            uint bytes = 0;
            NativoSeguridad.CryptCATAdminCalcHashFromFileHandle2(admin, archivo.SafeFileHandle, ref bytes, null, 0);
            if (bytes == 0 || bytes > 1024) return null;
            byte[] huella = new byte[bytes];
            if (!NativoSeguridad.CryptCATAdminCalcHashFromFileHandle2(admin, archivo.SafeFileHandle, ref bytes, huella, 0))
                return null;

            IntPtr catalogo = NativoSeguridad.CryptCATAdminEnumCatalogFromHash(admin, huella, bytes, 0, IntPtr.Zero);
            if (catalogo == IntPtr.Zero) return null; // No está en ningún catálogo.
            try
            {
                var info = new NativoSeguridad.CATALOG_INFO
                {
                    cbStruct = (uint)Marshal.SizeOf<NativoSeguridad.CATALOG_INFO>(),
                    wszCatalogFile = "",
                };
                if (!NativoSeguridad.CryptCATCatalogInfoFromContext(catalogo, ref info, 0)) return null;
                return VerificarEnCatalogo(ruta, archivo, admin, huella, info.wszCatalogFile);
            }
            finally
            {
                NativoSeguridad.CryptCATAdminReleaseCatalogContext(admin, catalogo, 0);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            NativoSeguridad.CryptCATAdminReleaseContext(admin, 0);
        }
    }

    private static FirmaDeArchivo VerificarEnCatalogo(string ruta, FileStream archivo, IntPtr admin, byte[] huella,
        string catalogo)
    {
        IntPtr textoCatalogo = Marshal.StringToHGlobalUni(catalogo);
        IntPtr textoEtiqueta = Marshal.StringToHGlobalUni(Convert.ToHexString(huella)); // en mayúsculas, como pide Windows
        IntPtr textoRuta = Marshal.StringToHGlobalUni(ruta);
        GCHandle fijada = GCHandle.Alloc(huella, GCHandleType.Pinned);
        IntPtr datos = Marshal.AllocHGlobal(Marshal.SizeOf<NativoSeguridad.WINTRUST_CATALOG_INFO>());
        try
        {
            var info = new NativoSeguridad.WINTRUST_CATALOG_INFO
            {
                cbStruct = (uint)Marshal.SizeOf<NativoSeguridad.WINTRUST_CATALOG_INFO>(),
                pcwszCatalogFilePath = textoCatalogo,
                pcwszMemberTag = textoEtiqueta,
                pcwszMemberFilePath = textoRuta,
                hMemberFile = archivo.SafeFileHandle.DangerousGetHandle(), // el archivo sigue abierto hasta el final
                pbCalculatedFileHash = fijada.AddrOfPinnedObject(),
                cbCalculatedFileHash = (uint)huella.Length,
                hCatAdmin = admin, // obligatorio con SHA256
            };
            Marshal.StructureToPtr(info, datos, false);
            (int codigo, string firmante) = Verificar(NativoSeguridad.WTD_CHOICE_CATALOG, datos);
            return new FirmaDeArchivo(codigo, firmante);
        }
        finally
        {
            Marshal.FreeHGlobal(datos);
            fijada.Free();
            Marshal.FreeHGlobal(textoRuta);
            Marshal.FreeHGlobal(textoEtiqueta);
            Marshal.FreeHGlobal(textoCatalogo);
        }
    }

    /// <summary>Comprueba, lee el firmante si la firma es válida y siempre cierra, para liberar lo que reservó Windows.</summary>
    private static (int Codigo, string Firmante) Verificar(uint tipo, IntPtr datos)
    {
        var peticion = new NativoSeguridad.WINTRUST_DATA
        {
            cbStruct = (uint)Marshal.SizeOf<NativoSeguridad.WINTRUST_DATA>(),
            dwUIChoice = NativoSeguridad.WTD_UI_NONE,
            fdwRevocationChecks = NativoSeguridad.WTD_REVOKE_NONE,
            dwUnionChoice = tipo,
            pUnion = datos,
            dwStateAction = NativoSeguridad.WTD_STATEACTION_VERIFY,
            // Sin red: no mira si el certificado se ha anulado ni descarga nada.
            dwProvFlags = NativoSeguridad.WTD_REVOCATION_CHECK_NONE | NativoSeguridad.WTD_CACHE_ONLY_URL_RETRIEVAL,
        };
        Guid accion = AccionGenerica; // Un static readonly no se puede pasar por ref.
        int codigo = NativoSeguridad.WinVerifyTrust(Nativo.INVALID_HANDLE_VALUE, ref accion, ref peticion);
        try
        {
            return (codigo, codigo == 0 ? Firmante(peticion.hWVTStateData) : "");
        }
        finally
        {
            peticion.dwStateAction = NativoSeguridad.WTD_STATEACTION_CLOSE;
            NativoSeguridad.WinVerifyTrust(Nativo.INVALID_HANDLE_VALUE, ref accion, ref peticion);
        }
    }

    private static string Firmante(IntPtr estado)
    {
        if (estado == IntPtr.Zero) return "";
        IntPtr datos = NativoSeguridad.WTHelperProvDataFromStateData(estado);
        IntPtr firmante = datos == IntPtr.Zero ? IntPtr.Zero : NativoSeguridad.WTHelperGetProvSignerFromChain(datos, 0, false, 0);
        IntPtr certificado = firmante == IntPtr.Zero ? IntPtr.Zero : NativoSeguridad.WTHelperGetProvCertFromChain(firmante, 0);
        // CRYPT_PROVIDER_CERT: un DWORD (con 4 bytes de relleno) y luego el puntero al certificado, en el byte 8 en x64.
        IntPtr contexto = certificado == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(certificado, IntPtr.Size);
        if (contexto == IntPtr.Zero) return "";
        char[] nombre = new char[256];
        uint escritos = NativoSeguridad.CertGetNameStringW(contexto, NativoSeguridad.CERT_NAME_SIMPLE_DISPLAY_TYPE, 0,
            IntPtr.Zero, nombre, (uint)nombre.Length);
        return escritos > 1 ? new string(nombre, 0, (int)escritos - 1) : ""; // «escritos» cuenta el nulo del final
    }
}
