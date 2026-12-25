using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using MiOptimizadorWin11.Nucleo;
using OpcionesDeConsulta = System.Management.EnumerationOptions; // System.IO también tiene un EnumerationOptions.

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Lo que la auditoría pregunta a Windows fuera del Registro y de los servicios: WMI, COM y funciones nativas. Solo lee.
/// Las pruebas automáticas ponen otra en <see cref="Auditoria.Fuentes"/>.
/// </summary>
internal partial interface IFuentesSeguridad
{
    /// <summary>Lo que dice Microsoft Defender de sí mismo.</summary>
    LecturaDefender LeerDefender();

    /// <returns>Los antivirus o cortafuegos que conoce Seguridad de Windows; null si no se ha podido preguntar (Windows Server).</returns>
    IReadOnlyList<ProteccionInstalada>? LeerProtecciones(TipoProteccion tipo);

    /// <returns>Perfiles de red en uso (1 dominio, 2 privada, 4 pública), o null si no se ha podido saber.</returns>
    int? LeerPerfilesDeRedActivos();

    AislamientoDelNucleo LeerAislamientoDelNucleo();

    /// <returns>0 no se sabe, 1 BIOS antigua, 2 UEFI.</returns>
    int LeerTipoDeFirmware();

    LecturaTpm LeerTpm();

    /// <param name="unidad">Con la barra final, por ejemplo «C:\».</param>
    CifradoBitLocker LeerCifrado(string unidad);

    /// <returns>Estado de cada característica SMB1Protocol* (1 activada, 2 desactivada, 3 quitada), o null si no se ha podido leer.</returns>
    IReadOnlyDictionary<string, uint>? LeerCaracteristicasSmb1();

    /// <returns>Todos los puertos donde algún programa espera conexiones (TCP) o datos (UDP).</returns>
    IReadOnlyList<PuertoEnEscucha> LeerPuertos();

    /// <summary>La actualización de Windows instalada más reciente.</summary>
    UltimoParche LeerUltimoParche();

    /// <summary>Comprueba la firma digital de un archivo, sin usar Internet.</summary>
    FirmaDeArchivo ComprobarFirma(string ruta);

    /// <returns>true si la persona usa la cuenta Administrador que trae Windows (la que no pide permiso).</returns>
    bool EsAdministradorIntegrado();

    /// <returns>true si la ruta (completa) está en una carpeta temporal de Windows o de alguna cuenta.</returns>
    bool EstaEnCarpetaTemporalDelSistema(string rutaCompleta);

    /// <returns>La ruta con los nombres largos (C:\Users\NOMBRE~1 → C:\Users\Nombre), o la misma si no se puede.</returns>
    string RutaLarga(string ruta);
}

/// <summary>Microsoft Defender según WMI (MSFT_MpComputerStatus). null en cada dato = este Windows no lo da.</summary>
/// <param name="ModoEjecucion">AMRunningMode tal cual: «Normal», «Passive Mode», «EDR Block Mode»…</param>
/// <param name="DiasDeFirmas">Antigüedad de las definiciones de virus, en días.</param>
internal sealed record DatosDefender(
    string? ModoEjecucion, bool? MotorActivo, bool? AntivirusActivo, bool? TiempoReal, bool? ProteccionContraAlteraciones,
    uint? DiasDeFirmas, bool FirmasNuncaActualizadas, bool? FirmasCaducadas, string? SmartAppControl);

/// <param name="Datos">null si no se ha podido leer.</param>
/// <param name="Motivo">Por qué no se ha podido leer, en palabras sencillas; vacío si se ha leído.</param>
internal sealed record LecturaDefender(DatosDefender? Datos, string Motivo);

/// <summary>Los tipos de protección que vigila Seguridad de Windows (WSC_SECURITY_PROVIDER).</summary>
internal enum TipoProteccion : uint
{
    Cortafuegos = 0x1,
    Antivirus = 0x4,
}

/// <summary>WSC_SECURITY_PRODUCT_STATE, más «no se sabe».</summary>
internal enum EstadoProteccion
{
    Desconocido = -1,
    Activa = 0,
    Apagada = 1,
    Pausada = 2,
    Caducada = 3,
}

/// <summary>Un antivirus o cortafuegos que conoce Seguridad de Windows (puede ser el de Windows u otro).</summary>
/// <param name="AlDia">true si sus definiciones están al día; null si no se sabe (los cortafuegos no lo dicen).</param>
internal sealed record ProteccionInstalada(string Nombre, EstadoProteccion Estado, bool? AlDia);

/// <param name="Vbs">Seguridad basada en virtualización: 0 desactivada, 1 activada sin arrancar, 2 en marcha, -1 no se sabe.</param>
/// <param name="IntegridadEnMarcha">Integridad de memoria funcionando ahora; null si no se sabe.</param>
internal sealed record AislamientoDelNucleo(int Vbs, bool? IntegridadEnMarcha);

internal enum ChipTpm
{
    NoSeSabe,
    NoHay,
    Version12,
    Version20,
}

/// <param name="Codigo">Lo que ha contestado Windows: 0 = bien.</param>
internal sealed record LecturaTpm(ChipTpm Chip, uint Codigo);

/// <summary>Los números son los de la propiedad System.Volume.BitLockerProtection del Explorador.</summary>
internal enum CifradoBitLocker
{
    NoSeSabe = 0,
    Activado = 1,
    Desactivado = 2,
    Cifrando = 3,
    Descifrando = 4,
    Suspendido = 5,
    Bloqueado = 6,
    NoCifrable = 7,
    EsperandoActivacion = 8,
}

/// <summary>Un programa que espera conexiones (TCP) o datos (UDP) en un puerto.</summary>
internal sealed record PuertoEnEscucha(bool EsTcp, IPAddress Direccion, int Numero, uint Pid)
{
    /// <summary>Nombre del proceso, sin «.exe».</summary>
    public string Proceso { get; init; } = "";

    /// <summary>Ruta del programa, o vacío si Windows no la da (el núcleo, por ejemplo).</summary>
    public string Ruta { get; init; } = "";

    /// <summary>0.0.0.0 o ::, es decir, desde cualquier red del equipo (wifi, cable, VPN…).</summary>
    public bool EnTodasLasRedes => Direccion.Equals(IPAddress.Any) || Direccion.Equals(IPAddress.IPv6Any);

    /// <summary>El núcleo de Windows (PID 4) o un programa de la carpeta de Windows.</summary>
    public bool EsDeWindows => Pid == 4 || Ruta.StartsWith(Rutas.Windows + @"\", StringComparison.OrdinalIgnoreCase);
}

/// <param name="Fecha">Día en que se instaló, o null si no se sabe.</param>
/// <param name="Kb">Su número, por ejemplo «KB5012345».</param>
/// <param name="Motivo">Por qué no se ha podido saber; vacío si se sabe.</param>
internal sealed record UltimoParche(DateTime? Fecha, string Kb, string Motivo);

/// <param name="Codigo">Lo que ha contestado WinVerifyTrust: 0 = firma válida.</param>
/// <param name="Firmante">Quién lo firma, solo si la firma es válida.</param>
internal sealed record FirmaDeArchivo(int Codigo, string Firmante)
{
    public bool Valida => Codigo == 0;
}

/// <summary>
/// Las fuentes de verdad. El constructor no hace nada: se crea al arrancar, también en las pruebas. Cada lectura tiene un
/// tiempo máximo, para que un Windows con WMI estropeado no deje la auditoría colgada.
/// </summary>
internal sealed partial class FuentesDeWindows : IFuentesSeguridad
{
    private static readonly TimeSpan LimiteDefender = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LimiteWmi = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LimiteCom = TimeSpan.FromSeconds(10);

    /// <summary>System.Volume.BitLockerProtection: no está en propkey.h; clave confirmada en Windows.</summary>
    private static readonly Guid FormatoBitLocker = new("2D15A9A1-A556-4189-91AD-027458F11A07");
    private static readonly Guid IidPropertyStore = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");

    public LecturaDefender LeerDefender()
    {
        // SELECT *: pedir una propiedad que este Defender no tiene haría fallar toda la consulta.
        (List<Dictionary<string, object?>>? filas, string motivo) =
            ConsultarWmi(@"root\Microsoft\Windows\Defender", "SELECT * FROM MSFT_MpComputerStatus", LimiteDefender);
        if (filas is null) return new LecturaDefender(null, motivo);
        if (filas.Count == 0) return new LecturaDefender(null, "Microsoft Defender no ha dado ningún dato.");
        Dictionary<string, object?> d = filas[0];
        uint? dias = Entero(d, "AntivirusSignatureAge");
        bool nunca = dias is 65535 or uint.MaxValue; // Así dice Defender que nunca se han actualizado.
        return new LecturaDefender(new DatosDefender(
            Texto(d, "AMRunningMode"), Booleano(d, "AMServiceEnabled"), Booleano(d, "AntivirusEnabled"),
            Booleano(d, "RealTimeProtectionEnabled"), Booleano(d, "IsTamperProtected"), nunca ? null : dias, nunca,
            Booleano(d, "DefenderSignaturesOutOfDate"), Texto(d, "SmartAppControlState")), "");
    }

    public IReadOnlyList<ProteccionInstalada>? LeerProtecciones(TipoProteccion tipo) =>
        EnHiloSta<List<ProteccionInstalada>>(() => ProductosDelCentro(tipo), LimiteCom);

    public int? LeerPerfilesDeRedActivos() => EnHiloSta<int?>(() => PerfilesActivos(), LimiteCom);

    public AislamientoDelNucleo LeerAislamientoDelNucleo()
    {
        (List<Dictionary<string, object?>>? filas, _) =
            ConsultarWmi(@"root\Microsoft\Windows\DeviceGuard", "SELECT * FROM Win32_DeviceGuard", LimiteWmi);
        if (filas is { Count: > 0 })
        {
            Dictionary<string, object?> d = filas[0];
            int vbs = Entero(d, "VirtualizationBasedSecurityStatus") is uint estado ? (int)estado : -1;
            bool? integridad = Valor(d, "SecurityServicesRunning") is uint[] servicios ? Array.IndexOf(servicios, 2u) >= 0 : null;
            if (vbs >= 0 || integridad is not null) return new AislamientoDelNucleo(vbs, integridad);
        }
        return AislamientoSegunElNucleo();
    }

    public int LeerTipoDeFirmware()
    {
        try
        {
            return NativoSeguridad.GetFirmwareType(out int tipo) ? tipo : NativoSeguridad.FirmwareTypeUnknown;
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return NativoSeguridad.FirmwareTypeUnknown;
        }
    }

    public LecturaTpm LeerTpm()
    {
        var info = new NativoSeguridad.TPM_DEVICE_INFO { structVersion = NativoSeguridad.TPM_VERSION_20 };
        uint codigo;
        try
        {
            // La medida tiene que ser exactamente 16.
            codigo = NativoSeguridad.Tbsi_GetDeviceInfo((uint)Marshal.SizeOf<NativoSeguridad.TPM_DEVICE_INFO>(), ref info);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return new LecturaTpm(ChipTpm.NoSeSabe, 0xFFFFFFFF);
        }
        if (codigo == NativoSeguridad.TBS_E_TPM_NOT_FOUND) return new LecturaTpm(ChipTpm.NoHay, codigo);
        if (codigo != NativoSeguridad.TBS_SUCCESS) return new LecturaTpm(ChipTpm.NoSeSabe, codigo);
        ChipTpm chip = info.tpmVersion switch
        {
            NativoSeguridad.TPM_VERSION_20 => ChipTpm.Version20,
            NativoSeguridad.TPM_VERSION_12 => ChipTpm.Version12,
            _ => ChipTpm.NoSeSabe,
        };
        return new LecturaTpm(chip, codigo);
    }

    /// <remarks>Si tarda o falla, NoSeSabe (el valor por defecto).</remarks>
    public CifradoBitLocker LeerCifrado(string unidad) => EnHiloSta<CifradoBitLocker>(() => CifradoDe(unidad), LimiteCom);

    public IReadOnlyDictionary<string, uint>? LeerCaracteristicasSmb1()
    {
        (List<Dictionary<string, object?>>? filas, _) = ConsultarWmi(@"root\cimv2",
            "SELECT Name, InstallState FROM Win32_OptionalFeature WHERE Name LIKE 'SMB1Protocol%'", LimiteWmi);
        if (filas is null) return null;
        var caracteristicas = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        foreach (Dictionary<string, object?> fila in filas)
        {
            if (Texto(fila, "Name") is string nombre && Entero(fila, "InstallState") is uint estado)
                caracteristicas[nombre] = estado;
        }
        return caracteristicas;
    }

    public IReadOnlyList<PuertoEnEscucha> LeerPuertos() => PuertosDeWindows.Leer();

    public UltimoParche LeerUltimoParche()
    {
        (List<Dictionary<string, object?>>? filas, string motivo) = ConsultarWmi(@"root\cimv2",
            "SELECT HotFixID, InstalledOn FROM Win32_QuickFixEngineering", LimiteWmi);
        if (filas is null) return new UltimoParche(null, "", motivo);
        DateTime? mejor = null;
        string kb = "";
        foreach (Dictionary<string, object?> fila in filas)
        {
            if (FechaDeParche(Texto(fila, "InstalledOn")) is DateTime fecha && (mejor is null || fecha > mejor))
            {
                mejor = fecha;
                kb = Texto(fila, "HotFixID") ?? "";
            }
        }
        return mejor is null
            ? new UltimoParche(null, "", "Windows no ha dado la fecha de ninguna actualización.")
            : new UltimoParche(mejor, kb, "");
    }

    public FirmaDeArchivo ComprobarFirma(string ruta) => FirmaDigital.Comprobar(ruta);

    public bool EsAdministradorIntegrado()
    {
        try
        {
            return Sesion.Actual.Sid.EndsWith("-500", StringComparison.Ordinal);
        }
        catch (Exception e) when (e is InvalidOperationException or System.Security.SecurityException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public bool EstaEnCarpetaTemporalDelSistema(string rutaCompleta)
    {
        string[] carpetas =
        [
            Path.Combine(Rutas.Windows, "Temp"),
            Path.Combine(Rutas.Windows, "SystemTemp"), // la de los servicios desde Windows 11 24H2
            Path.GetTempPath(),                         // la de la cuenta con la que corre el programa
        ];
        foreach (string carpeta in carpetas)
        {
            string completa = Path.TrimEndingDirectorySeparator(RutaLarga(carpeta)) + @"\";
            if (rutaCompleta.StartsWith(completa, StringComparison.OrdinalIgnoreCase)) return true;
        }
        // La carpeta temporal de cualquier cuenta, y la de Windows aunque esté en otro disco.
        return rutaCompleta.Contains(@"\AppData\Local\Temp\", StringComparison.OrdinalIgnoreCase)
            || rutaCompleta.Contains(@"\Windows\Temp\", StringComparison.OrdinalIgnoreCase);
    }

    public string RutaLarga(string ruta)
    {
        if (!ruta.Contains('~')) return ruta;
        try
        {
            char[] larga = new char[1024];
            uint caracteres = NativoSeguridad.GetLongPathNameW(ruta, larga, (uint)larga.Length);
            return caracteres > 0 && caracteres < larga.Length ? new string(larga, 0, (int)caracteres) : ruta;
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return ruta;
        }
    }

    /// <summary>
    /// InstalledOn llega como «9/11/2026» (mes/día/año aunque Windows esté en español), como «23-10-2013», como
    /// «20240115» o como una fecha FILETIME en hexadecimal.
    /// </summary>
    internal static DateTime? FechaDeParche(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        texto = texto.Trim();
        string[] formatos = ["M/d/yyyy", "MM/dd/yyyy", "d-M-yyyy", "dd-MM-yyyy", "yyyyMMdd"];
        if (DateTime.TryParseExact(texto, formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fecha))
            return fecha.Date;
        if (texto.Length >= 15 && long.TryParse(texto, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hora)
            && hora > 0 && hora < DateTime.MaxValue.ToFileTimeUtc())
            return DateTime.FromFileTimeUtc(hora).ToLocalTime().Date;
        return null;
    }

    // ---------- WMI ----------

    /// <summary>
    /// Todas las filas de una consulta, en un hilo aparte y sin esperar más de la cuenta: conectar con WMI puede tardar
    /// hasta dos minutos si está estropeado. Nunca lanza: si falla, devuelve el motivo.
    /// </summary>
    private static (List<Dictionary<string, object?>>? Filas, string Motivo) ConsultarWmi(string espacio, string consulta,
        TimeSpan limite)
    {
        Task<List<Dictionary<string, object?>>> tarea = Task.Run(() => LeerWmi(espacio, consulta, limite));
        try
        {
            if (tarea.Wait(limite + TimeSpan.FromSeconds(2))) return (tarea.Result, "");
            Abandonar(tarea);
            return (null, "Windows ha tardado demasiado en responder.");
        }
        catch (AggregateException e)
        {
            return (null, MotivoWmi(e.InnerException));
        }
    }

    private static List<Dictionary<string, object?>> LeerWmi(string espacio, string consulta, TimeSpan limitePorPaso)
    {
        var ambito = new ManagementScope(espacio);
        ambito.Connect();
        var opciones = new OpcionesDeConsulta
        {
            ReturnImmediately = true,
            Rewindable = false,
            BlockSize = 1,
            Timeout = limitePorPaso, // para cada paso de la lectura
        };
        var filas = new List<Dictionary<string, object?>>();
        using var buscador = new ManagementObjectSearcher(ambito, new ObjectQuery(consulta), opciones);
        using ManagementObjectCollection resultados = buscador.Get();
        foreach (ManagementBaseObject objeto in resultados)
        {
            try
            {
                var datos = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (PropertyData propiedad in objeto.Properties) datos[propiedad.Name] = propiedad.Value;
                // La clase de cada fila: en root\subscription, __EventConsumer devuelve las de todos sus tipos.
                datos["__CLASS"] = objeto.ClassPath.ClassName;
                filas.Add(datos);
            }
            finally
            {
                objeto.Dispose(); // El Dispose propio de ManagementBaseObject: el de IDisposable no lo libera.
            }
        }
        return filas;
    }

    private static string MotivoWmi(Exception? error) => error switch
    {
        ManagementException e when e.ErrorCode == ManagementStatus.InvalidNamespace => "Este Windows no tiene ese componente.",
        ManagementException e when e.ErrorCode == ManagementStatus.InvalidClass => "Este Windows no tiene ese dato.",
        ManagementException e when e.ErrorCode == ManagementStatus.AccessDenied => "Windows no deja leer ese dato.",
        ManagementException e when e.ErrorCode == ManagementStatus.Timedout => "Windows ha tardado demasiado en responder.",
        ManagementException e => $"Windows ha respondido con el error 0x{(int)e.ErrorCode:X8}.",
        UnauthorizedAccessException => "Windows no deja leer ese dato.",
        COMException e => $"Windows ha respondido con el error 0x{e.HResult:X8}.",
        PlatformNotSupportedException or TypeInitializationException or Win32Exception =>
            "La parte de Windows que da estos datos (WMI) no está disponible en este equipo.",
        null => "Error desconocido.",
        _ => $"Error inesperado ({error.GetType().Name}).",
    };

    private static object? Valor(Dictionary<string, object?> datos, string nombre) =>
        datos.TryGetValue(nombre, out object? valor) ? valor : null;

    private static bool? Booleano(Dictionary<string, object?> datos, string nombre) => Valor(datos, nombre) is bool b ? b : null;

    private static string? Texto(Dictionary<string, object?> datos, string nombre) => Valor(datos, nombre) as string;

    /// <summary>Los uint32 de WMI llegan como uint; un (int) directo daría error.</summary>
    private static uint? Entero(Dictionary<string, object?> datos, string nombre) => Valor(datos, nombre) switch
    {
        uint u => u,
        ushort s => s,
        byte b => b,
        int i when i >= 0 => (uint)i,
        _ => null,
    };

    // ---------- Integridad de memoria sin WMI ----------

    /// <summary>Plan B: lo que dice el núcleo. Si el «núcleo seguro» va, la VBS está en marcha.</summary>
    private static AislamientoDelNucleo AislamientoSegunElNucleo()
    {
        var info = new NativoSeguridad.SYSTEM_CODEINTEGRITY_INFORMATION
        {
            Length = (uint)Marshal.SizeOf<NativoSeguridad.SYSTEM_CODEINTEGRITY_INFORMATION>(),
        };
        try
        {
            if (NativoSeguridad.NtQuerySystemInformation(NativoSeguridad.SystemCodeIntegrityInformation, ref info,
                    info.Length, out _) != 0)
                return new AislamientoDelNucleo(-1, null);
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return new AislamientoDelNucleo(-1, null);
        }
        bool nucleoSeguro = (info.CodeIntegrityOptions & NativoSeguridad.CODEINTEGRITY_OPTION_HVCI_IUM_ENABLED) != 0;
        bool integridad = (info.CodeIntegrityOptions & NativoSeguridad.CODEINTEGRITY_OPTION_HVCI_KMCI_ENABLED) != 0;
        // Sin el núcleo seguro no se distingue «desactivada» de «sin arrancar»: se deja como «no se sabe».
        return new AislamientoDelNucleo(nucleoSeguro ? 2 : -1, integridad);
    }

    // ---------- COM, en un hilo STA propio, como el ejemplo oficial de Microsoft ----------

    /// <summary>
    /// Hace el trabajo en un hilo STA aparte y no espera más de la cuenta. Si se cuelga, el hilo sigue en segundo plano
    /// y no impide cerrar el programa. Si falla o tarda, devuelve el valor por defecto (null, 0…).
    /// </summary>
    private static T? EnHiloSta<T>(Func<T?> trabajo, TimeSpan limite)
    {
        T? resultado = default;
        var hilo = new Thread(() =>
        {
            try
            {
                resultado = trabajo();
            }
            catch (Exception e)
            {
                // Una auditoría nunca debe tumbar el programa.
                Bitacora.Escribir($"Auditoría de seguridad: error al preguntar a Windows: {e.GetType().Name}: {e.Message}");
            }
        })
        {
            IsBackground = true,
            Name = "Auditoría de seguridad (COM)",
        };
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        return hilo.Join(limite) ? resultado : default;
    }

    /// <returns>null si el Centro de seguridad no existe (Windows Server) o no responde.</returns>
    private static List<ProteccionInstalada>? ProductosDelCentro(TipoProteccion tipo)
    {
        Type? clase = Type.GetTypeFromCLSID(NativoSeguridad.ClaseListaDeProductos, throwOnError: false);
        if (clase is null) return null;
        object? objeto = null;
        try
        {
            objeto = Activator.CreateInstance(clase); // En Windows Server: COMException «clase no registrada».
            // Initialize solo se puede llamar una vez por objeto: por eso hay uno para cada tipo.
            if (objeto is not NativoSeguridad.IWSCProductList lista || lista.Initialize((uint)tipo) < 0
                || lista.get_Count(out int cuantos) < 0)
                return null;
            var productos = new List<ProteccionInstalada>();
            for (uint i = 0; i < (uint)Math.Max(cuantos, 0); i++)
            {
                if (lista.get_Item(i, out NativoSeguridad.IWscProduct? producto) < 0 || producto is null) continue;
                try
                {
                    string nombre = producto.get_ProductName(out string? leido) >= 0 && !string.IsNullOrWhiteSpace(leido)
                        ? leido.Trim()
                        : "(sin nombre)";
                    EstadoProteccion estado = producto.get_ProductState(out int numero) >= 0 && numero is >= 0 and <= 3
                        ? (EstadoProteccion)numero
                        : EstadoProteccion.Desconocido;
                    bool? alDia = tipo != TipoProteccion.Cortafuegos && producto.get_SignatureStatus(out int firmas) >= 0
                        ? firmas == 1
                        : null;
                    productos.Add(new ProteccionInstalada(nombre, estado, alDia));
                }
                finally
                {
                    Marshal.FinalReleaseComObject(producto);
                }
            }
            return productos;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            if (objeto is not null && Marshal.IsComObject(objeto)) Marshal.FinalReleaseComObject(objeto);
        }
    }

    private static int? PerfilesActivos()
    {
        Type? clase = Type.GetTypeFromCLSID(NativoSeguridad.ClaseFirewall, throwOnError: false);
        if (clase is null) return null;
        object? objeto = null;
        try
        {
            objeto = Activator.CreateInstance(clase);
            return objeto is NativoSeguridad.INetFwPolicy2 politica && politica.get_CurrentProfileTypes(out int perfiles) >= 0
                ? perfiles
                : null;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            if (objeto is not null && Marshal.IsComObject(objeto)) Marshal.FinalReleaseComObject(objeto);
        }
    }

    /// <summary>El mismo dato que enseña el Explorador junto al disco (el candado de BitLocker). No necesita WMI.</summary>
    private static CifradoBitLocker CifradoDe(string unidad)
    {
        Guid iid = IidPropertyStore;
        int hr = NativoSeguridad.SHGetPropertyStoreFromParsingName(unidad, IntPtr.Zero, 0, ref iid,
            out NativoSeguridad.IPropertyStore? almacen);
        if (hr != 0 || almacen is null) return CifradoBitLocker.NoSeSabe;
        try
        {
            var clave = new NativoSeguridad.PROPERTYKEY { fmtid = FormatoBitLocker, pid = 1717 };
            if (almacen.GetValue(ref clave, out NativoSeguridad.PROPVARIANT valor) != 0) return CifradoBitLocker.NoSeSabe;
            try
            {
                int numero = valor.vt is NativoSeguridad.VT_I4 or NativoSeguridad.VT_UI4 ? unchecked((int)(long)valor.p1) : 0;
                return numero is >= 1 and <= 8 ? (CifradoBitLocker)numero : CifradoBitLocker.NoSeSabe;
            }
            finally
            {
                NativoSeguridad.PropVariantClear(ref valor);
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(almacen);
        }
    }

    /// <summary>Una tarea que ya no se espera: si falla más tarde, su error se da por visto y no molesta a nadie.</summary>
    private static void Abandonar(Task tarea) =>
        tarea.ContinueWith(t => t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
}

/// <summary>Lista, solo leyendo, los puertos donde escucha cada programa (lo mismo que «netstat -ano»).</summary>
internal static class PuertosDeWindows
{
    // Cada tabla empieza con un DWORD con el número de filas; las filas van justo detrás. Medidas comprobadas en x64.
    private const int Cabecera = 4;
    private const int FilaTcp4 = 24; // MIB_TCPROW_OWNER_PID
    private const int FilaTcp6 = 56; // MIB_TCP6ROW_OWNER_PID
    private const int FilaUdp4 = 12; // MIB_UDPROW_OWNER_PID
    private const int FilaUdp6 = 28; // MIB_UDP6ROW_OWNER_PID

    /// <exception cref="Win32Exception">Si Windows no da ni la lista principal (TCP con IPv4).</exception>
    public static List<PuertoEnEscucha> Leer()
    {
        var puertos = new List<PuertoEnEscucha>();
        // Sin la lista principal no se puede decir nada; las demás pueden faltar (por ejemplo, sin IPv6).
        uint error = Agregar(puertos, tcp: true, NativoSeguridad.AF_INET);
        if (error != NativoSeguridad.NO_ERROR) throw new Win32Exception((int)error);
        Agregar(puertos, tcp: true, NativoSeguridad.AF_INET6);
        Agregar(puertos, tcp: false, NativoSeguridad.AF_INET);
        Agregar(puertos, tcp: false, NativoSeguridad.AF_INET6);
        return Completar(puertos);
    }

    /// <returns>NO_ERROR, o el error de Windows si no ha dado la lista.</returns>
    private static uint Agregar(List<PuertoEnEscucha> puertos, bool tcp, uint familia)
    {
        (byte[]? tabla, uint error) = Pedir(tcp, familia);
        if (tabla is null) return error;
        if (tabla.Length < Cabecera) return NativoSeguridad.NO_ERROR;
        bool v6 = familia == NativoSeguridad.AF_INET6;
        int medida = tcp ? (v6 ? FilaTcp6 : FilaTcp4) : (v6 ? FilaUdp6 : FilaUdp4);
        uint filas = BinaryPrimitives.ReadUInt32LittleEndian(tabla);

        // Se recorren tantas filas como dice la cabecera: al final puede haber bytes de relleno.
        for (long i = 0; i < filas; i++)
        {
            long inicio = Cabecera + i * medida;
            if (inicio + medida > tabla.Length) break;
            ReadOnlySpan<byte> fila = tabla.AsSpan((int)inicio, medida);
            (uint estado, IPAddress direccion, int numero, uint pid) = (tcp, v6) switch
            {
                (true, false) => (Dword(fila, 0), new IPAddress(fila.Slice(4, 4)), Puerto(fila, 8), Dword(fila, 20)),
                (true, true) => (Dword(fila, 48), new IPAddress(fila.Slice(0, 16)), Puerto(fila, 20), Dword(fila, 52)),
                (false, false) => (NativoSeguridad.MIB_TCP_STATE_LISTEN, new IPAddress(fila.Slice(0, 4)), Puerto(fila, 4),
                    Dword(fila, 8)),
                (false, true) => (NativoSeguridad.MIB_TCP_STATE_LISTEN, new IPAddress(fila.Slice(0, 16)), Puerto(fila, 20),
                    Dword(fila, 24)),
            };
            if (estado == NativoSeguridad.MIB_TCP_STATE_LISTEN) puertos.Add(new PuertoEnEscucha(tcp, direccion, numero, pid));
        }
        return NativoSeguridad.NO_ERROR;
    }

    private static uint Dword(ReadOnlySpan<byte> fila, int posicion) =>
        BinaryPrimitives.ReadUInt32LittleEndian(fila.Slice(posicion, 4));

    /// <summary>El puerto va en los dos primeros bytes del DWORD, en orden de red (primero el byte alto).</summary>
    private static int Puerto(ReadOnlySpan<byte> fila, int posicion) =>
        BinaryPrimitives.ReadUInt16BigEndian(fila.Slice(posicion, 2));

    /// <summary>
    /// La primera llamada, sin memoria, solo dice cuánto ocupa la tabla (error 122). Se repite porque la tabla puede
    /// crecer entre una llamada y la siguiente.
    /// </summary>
    /// <returns>La tabla tal cual, o null y el error de Windows (por ejemplo, en un equipo sin IPv6).</returns>
    private static (byte[]? Tabla, uint Error) Pedir(bool tcp, uint familia)
    {
        uint medida = 0;
        uint resultado = NativoSeguridad.ERROR_INSUFFICIENT_BUFFER;
        for (int intento = 0; intento < 5; intento++)
        {
            IntPtr memoria = medida == 0 ? IntPtr.Zero : Marshal.AllocHGlobal((int)medida);
            try
            {
                resultado = tcp
                    ? NativoSeguridad.GetExtendedTcpTable(memoria, ref medida, false, familia,
                        NativoSeguridad.TCP_TABLE_OWNER_PID_LISTENER, 0)
                    : NativoSeguridad.GetExtendedUdpTable(memoria, ref medida, false, familia,
                        NativoSeguridad.UDP_TABLE_OWNER_PID, 0);
                if (resultado == NativoSeguridad.NO_ERROR)
                {
                    if (memoria == IntPtr.Zero) return ([], resultado);
                    byte[] copia = new byte[medida];
                    Marshal.Copy(memoria, copia, 0, (int)medida);
                    return (copia, resultado);
                }
                if (resultado != NativoSeguridad.ERROR_INSUFFICIENT_BUFFER) return (null, resultado);
            }
            finally
            {
                if (memoria != IntPtr.Zero) Marshal.FreeHGlobal(memoria);
            }
        }
        return (null, resultado);
    }

    private static List<PuertoEnEscucha> Completar(List<PuertoEnEscucha> puertos)
    {
        // Process.GetProcesses no abre los procesos: da el nombre incluso de los protegidos.
        var nombres = new Dictionary<uint, string>();
        foreach (Process proceso in Process.GetProcesses())
        {
            using (proceso)
            {
                try
                {
                    nombres[(uint)proceso.Id] = proceso.ProcessName;
                }
                catch (InvalidOperationException)
                {
                    // Se ha cerrado mientras tanto.
                }
            }
        }
        var rutas = new Dictionary<uint, string>();
        var completos = new List<PuertoEnEscucha>(puertos.Count);
        foreach (PuertoEnEscucha puerto in puertos)
        {
            if (!rutas.TryGetValue(puerto.Pid, out string? ruta))
            {
                ruta = LeerRuta(puerto.Pid);
                rutas[puerto.Pid] = ruta;
            }
            completos.Add(puerto with
            {
                Proceso = puerto.Pid == 4 ? "System" : nombres.GetValueOrDefault(puerto.Pid, ""),
                Ruta = ruta,
            });
        }
        return completos;
    }

    /// <returns>La ruta del programa, o vacío (el núcleo y algunos procesos protegidos no tienen archivo).</returns>
    private static string LeerRuta(uint pid)
    {
        if (pid is 0 or 4) return "";
        IntPtr proceso = Nativo.OpenProcess(Nativo.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proceso == IntPtr.Zero) return "";
        try
        {
            char[] texto = new char[1024];
            uint caracteres = (uint)texto.Length;
            return Nativo.QueryFullProcessImageNameW(proceso, 0, texto, ref caracteres)
                ? new string(texto, 0, (int)caracteres)
                : "";
        }
        finally
        {
            Nativo.CloseHandle(proceso);
        }
    }
}
