using System.Buffers.Binary;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32.SafeHandles;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Lo que añade la versión 2.1: más preguntas a Windows, todas de solo lectura y sin depender del idioma (nada de leer
/// lo que escribe netsh u otra herramienta en pantalla). Las pruebas automáticas ponen sus propias respuestas.
/// </summary>
internal partial interface IFuentesSeguridad
{
    /// <returns>true si el equipo tiene batería (un SAI enchufado no cuenta): entonces se propone «Portátil».</returns>
    bool TieneBateria();

    /// <summary>Los ajustes de Microsoft Defender (MSFT_MpPreference): exclusiones, nube, PUA, carpetas y reglas ASR.</summary>
    LecturaPreferenciasDefender LeerPreferenciasDefender();

    /// <returns>Lo que dice Win32_DeviceGuard, o null si no se ha podido leer.</returns>
    DatosDeviceGuard? LeerDeviceGuard();

    /// <returns>true si la protección DMA del kernel está activa, false si no, null si no se ha podido saber.</returns>
    bool? LeerProteccionDma();

    /// <param name="unidad">La letra con los dos puntos, por ejemplo «C:».</param>
    EstiloDeParticion LeerEstiloDeParticion(string unidad);

    /// <summary>Si Windows exige la firma SMB al compartir archivos, como cliente y como servidor.</summary>
    ConfiguracionSmb LeerConfiguracionSmb();

    /// <returns>Las conexiones de red encendidas, sin la de bucle local ni los túneles.</returns>
    IReadOnlyList<AdaptadorDeRed> LeerAdaptadores();

    /// <returns>Los miembros del grupo Administradores (S-1-5-32-544), o null si no se ha podido leer.</returns>
    IReadOnlyList<MiembroDeGrupo>? LeerAdministradores();

    /// <returns>Las cuentas locales normales (con su número RID), o null si no se ha podido leer.</returns>
    IReadOnlyList<CuentaLocal>? LeerCuentasLocales();

    /// <summary>Las suscripciones permanentes de WMI (root\subscription), todas, también la que trae Windows.</summary>
    LecturaWmiPermanente LeerSuscripcionesWmi();

    /// <summary>Las tareas programadas, leídas de sus archivos XML (C:\Windows\System32\Tasks).</summary>
    LecturaTareas LeerTareas();

    /// <summary>Los trabajos de BITS de todas las cuentas. Solo se pregunta si el servicio BITS ya está en marcha.</summary>
    LecturaBits LeerTrabajosBits();

    /// <summary>Eventos de un registro de Windows, del más nuevo al más viejo.</summary>
    /// <param name="antiguedad">Solo los de este tiempo para acá.</param>
    /// <param name="proveedor">Solo los de este proveedor, o null para todos.</param>
    LecturaEventos LeerEventos(string registro, IReadOnlyList<int> ids, TimeSpan antiguedad, string? proveedor);

    /// <returns>Las líneas de un archivo de texto (como hosts), o por qué no se ha podido leer.</returns>
    LecturaArchivo LeerLineas(string ruta);
}

/// <summary>Ajustes de Microsoft Defender. Cada dato es null si este Windows no lo da o no se ha podido leer.</summary>
internal sealed record PreferenciasDefender
{
    public IReadOnlyList<string>? CarpetasExcluidas { get; init; }

    public IReadOnlyList<string>? ExtensionesExcluidas { get; init; }

    public IReadOnlyList<string>? ProcesosExcluidos { get; init; }

    /// <summary>MAPSReporting: 0 apagada, 1 básica, 2 avanzada.</summary>
    public uint? Nube { get; init; }

    /// <summary>SubmitSamplesConsent: 0 preguntar, 1 enviar las seguras, 2 no enviar nunca, 3 enviar todas.</summary>
    public uint? Muestras { get; init; }

    /// <summary>PUAProtection: 0 apagada, 1 bloquea, 2 solo avisa (auditoría).</summary>
    public uint? Pua { get; init; }

    /// <summary>EnableControlledFolderAccess: 0 apagado, 1 bloquea, 2 auditoría, 3 y 4 solo el disco.</summary>
    public uint? Carpetas { get; init; }

    public IReadOnlyList<string>? ReglasAsr { get; init; }

    /// <summary>La acción de cada regla de <see cref="ReglasAsr"/>, en el mismo orden.</summary>
    public IReadOnlyList<uint>? AccionesAsr { get; init; }
}

internal sealed record LecturaPreferenciasDefender(PreferenciasDefender? Datos, string Motivo);

/// <param name="Disponibles">AvailableSecurityProperties: 1 hipervisor, 2 arranque seguro, 3 protección DMA (IOMMU)…</param>
/// <param name="Configurados">SecurityServicesConfigured: 1 Credential Guard, 2 integridad de memoria…</param>
/// <param name="EnMarcha">SecurityServicesRunning, con los mismos números.</param>
internal sealed record DatosDeviceGuard(IReadOnlyList<uint> Disponibles, IReadOnlyList<uint> Configurados,
    IReadOnlyList<uint> EnMarcha);

internal enum EstiloDeParticion
{
    Desconocido,
    Mbr,
    Gpt,
    Raw,
}

/// <param name="ClienteExigeFirma">null si no se ha podido leer.</param>
internal sealed record ConfiguracionSmb(bool? ClienteExigeFirma, bool? ServidorExigeFirma, string Motivo);

/// <param name="Id">El GUID de la conexión, con llaves: así se llama su clave de NetBT en el Registro.</param>
internal sealed record AdaptadorDeRed(string Id, string Nombre, IReadOnlyList<string> Dns);

/// <param name="Nombre">EQUIPO\cuenta o DOMINIO\grupo, como lo da Windows.</param>
/// <param name="Tipo">SID_NAME_USE: 1 cuenta, 2 grupo, 4 grupo local, 5 grupo conocido, 6 cuenta borrada…</param>
internal sealed record MiembroDeGrupo(string Nombre, string Sid, int Tipo);

/// <param name="Rid">El último número del SID: 500 Administrador, 501 Invitado, 1000 o más las cuentas creadas.</param>
internal sealed record CuentaLocal(string Nombre, uint Rid, bool Desactivada);

internal sealed record FiltroWmi(string Nombre, string Consulta);

/// <param name="Clase">CommandLineEventConsumer, ActiveScriptEventConsumer, NTEventLogEventConsumer…</param>
/// <param name="Orden">Lo que ejecuta (orden, programa o script), o null si no ejecuta nada.</param>
internal sealed record ConsumidorWmi(string Clase, string Nombre, string? Orden);

/// <param name="Filtro">La ruta WMI del filtro, por ejemplo «__EventFilter.Name="…"».</param>
internal sealed record EnlaceWmi(string Filtro, string Consumidor);

internal sealed record LecturaWmiPermanente(IReadOnlyList<FiltroWmi>? Filtros, IReadOnlyList<ConsumidorWmi>? Consumidores,
    IReadOnlyList<EnlaceWmi>? Enlaces, string Motivo);

internal sealed record AccionDeTarea(string Programa, string Argumentos);

/// <param name="Ruta">Carpeta y nombre en el Programador de tareas, por ejemplo «\Microsoft\Windows\Defrag\ScheduledDefrag».</param>
internal sealed record TareaProgramada(string Ruta, bool Habilitada, IReadOnlyList<AccionDeTarea> Acciones);

/// <param name="SinLeer">Archivos de tareas que no se han podido leer (Windows no deja, o no son tareas).</param>
internal sealed record LecturaTareas(IReadOnlyList<TareaProgramada>? Tareas, int SinLeer, string Motivo);

/// <param name="Orden">Lo que BITS ejecuta al terminar el trabajo (NotifyCmdLine), o "" si nada.</param>
internal sealed record TrabajoBits(string Nombre, string Estado, string Dueno, string Orden, IReadOnlyList<string> Archivos);

internal sealed record LecturaBits(IReadOnlyList<TrabajoBits>? Trabajos, string Motivo);

/// <param name="Datos">Los campos del evento (EventData y UserData), por su nombre.</param>
internal sealed record EventoLeido(int Id, DateTime? Fecha, string Proveedor, IReadOnlyDictionary<string, string> Datos);

internal sealed record LecturaEventos(IReadOnlyList<EventoLeido>? Eventos, string Motivo);

/// <param name="Lineas">null si no existe o no se ha podido leer.</param>
internal sealed record LecturaArchivo(IReadOnlyList<string>? Lineas, bool Existe, string Motivo);

internal sealed partial class FuentesDeWindows
{
    /// <summary>Un archivo de tarea mide unos pocos KB: los más grandes no se revisan.</summary>
    private const long MedidaMaximaDeTarea = 1024 * 1024;

    private const int MaximoDeTareas = 5000;

    /// <summary>Hay archivos hosts con listas de bloqueo enormes; más de esto ya no se revisa.</summary>
    private const long MedidaMaximaDeTexto = 16L * 1024 * 1024;

    /// <summary>ERROR_EVT_CHANNEL_NOT_FOUND: este Windows no tiene ese registro de eventos.</summary>
    private const int RegistroDeEventosQueNoExiste = 15007;

    private const int AccesoDenegado = 5;

    public bool TieneBateria()
    {
        byte[] energia = new byte[256];
        // Como Equipo.Analizar: un SAI (batería de enchufe) conectado a un PC de mesa no lo convierte en portátil.
        return Nativo.GetPwrCapabilities(energia) != 0
            && energia[Nativo.PosicionHayBaterias] != 0
            && energia[Nativo.PosicionBateriasDeSai] == 0;
    }

    public LecturaPreferenciasDefender LeerPreferenciasDefender()
    {
        (List<Dictionary<string, object?>>? filas, string motivo) =
            ConsultarWmi(@"root\Microsoft\Windows\Defender", "SELECT * FROM MSFT_MpPreference", LimiteDefender);
        if (filas is null) return new LecturaPreferenciasDefender(null, motivo);
        if (filas.Count == 0) return new LecturaPreferenciasDefender(null, "Microsoft Defender no ha dado sus ajustes.");
        Dictionary<string, object?> d = filas[0];
        return new LecturaPreferenciasDefender(new PreferenciasDefender
        {
            CarpetasExcluidas = Exclusiones(d, "ExclusionPath"),
            ExtensionesExcluidas = Exclusiones(d, "ExclusionExtension"),
            ProcesosExcluidos = Exclusiones(d, "ExclusionProcess"),
            Nube = Entero(d, "MAPSReporting"),
            Muestras = Entero(d, "SubmitSamplesConsent"),
            Pua = Entero(d, "PUAProtection"),
            Carpetas = Entero(d, "EnableControlledFolderAccess"),
            ReglasAsr = Valor(d, "AttackSurfaceReductionRules_Ids") is string[] reglas ? reglas : [],
            AccionesAsr = Enteros(d, "AttackSurfaceReductionRules_Actions"),
        }, "");
    }

    /// <summary>
    /// Una lista de exclusiones. Sin permiso de administrador, Defender contesta «N/A: Must be an administrator…»: eso
    /// no es una exclusión, sino que no deja verlas (null).
    /// </summary>
    private static IReadOnlyList<string>? Exclusiones(Dictionary<string, object?> datos, string nombre)
    {
        object? valor = Valor(datos, nombre);
        if (valor is null) return [];
        if (valor is not string[] lista) return null;
        if (lista.Any(exclusion => exclusion.StartsWith("N/A", StringComparison.OrdinalIgnoreCase))) return null;
        return lista.Where(exclusion => !string.IsNullOrWhiteSpace(exclusion)).Select(exclusion => exclusion.Trim()).ToList();
    }

    /// <summary>Las listas de números de WMI (uint32[], uint8[]…).</summary>
    private static IReadOnlyList<uint> Enteros(Dictionary<string, object?> datos, string nombre) => Valor(datos, nombre) switch
    {
        uint[] numeros => numeros,
        ushort[] numeros => numeros.Select(numero => (uint)numero).ToList(),
        byte[] numeros => numeros.Select(numero => (uint)numero).ToList(),
        int[] numeros => numeros.Where(numero => numero >= 0).Select(numero => (uint)numero).ToList(),
        _ => [],
    };

    public DatosDeviceGuard? LeerDeviceGuard()
    {
        (List<Dictionary<string, object?>>? filas, _) =
            ConsultarWmi(@"root\Microsoft\Windows\DeviceGuard", "SELECT * FROM Win32_DeviceGuard", LimiteWmi);
        if (filas is not { Count: > 0 }) return null;
        Dictionary<string, object?> d = filas[0];
        return new DatosDeviceGuard(Enteros(d, "AvailableSecurityProperties"), Enteros(d, "SecurityServicesConfigured"),
            Enteros(d, "SecurityServicesRunning"));
    }

    public bool? LeerProteccionDma()
    {
        try
        {
            int estado = NativoSeguridad.NtQuerySystemInformation(NativoSeguridad.SystemDmaGuardPolicyInformation,
                out byte activa, 1, out _);
            return estado == 0 ? activa != 0 : null;
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return null;
        }
    }

    public EstiloDeParticion LeerEstiloDeParticion(string unidad)
    {
        // Sin permiso de lectura ni de escritura (acceso 0): solo se pregunta por la partición.
        using SafeFileHandle disco = Nativo.CreateFileW(@"\\.\" + unidad, 0, Nativo.FILE_SHARE_READ | Nativo.FILE_SHARE_WRITE,
            IntPtr.Zero, Nativo.OPEN_EXISTING, 0, IntPtr.Zero);
        if (disco.IsInvalid) return EstiloDeParticion.Desconocido;
        byte[] salida = new byte[512];
        if (!NativoSeguridad.DeviceIoControl(disco, NativoSeguridad.IOCTL_DISK_GET_PARTITION_INFO_EX, IntPtr.Zero, 0, salida,
                (uint)salida.Length, out uint devueltos, IntPtr.Zero)
            || devueltos < sizeof(int))
            return EstiloDeParticion.Desconocido;
        return BinaryPrimitives.ReadInt32LittleEndian(salida) switch
        {
            NativoSeguridad.PARTITION_STYLE_MBR => EstiloDeParticion.Mbr,
            NativoSeguridad.PARTITION_STYLE_GPT => EstiloDeParticion.Gpt,
            NativoSeguridad.PARTITION_STYLE_RAW => EstiloDeParticion.Raw,
            _ => EstiloDeParticion.Desconocido,
        };
    }

    public ConfiguracionSmb LeerConfiguracionSmb()
    {
        const string Espacio = @"root\Microsoft\Windows\SMB";
        (List<Dictionary<string, object?>>? cliente, string motivoCliente) =
            ConsultarWmi(Espacio, "SELECT * FROM MSFT_SmbClientConfiguration", LimiteWmi);
        (List<Dictionary<string, object?>>? servidor, string motivoServidor) =
            ConsultarWmi(Espacio, "SELECT * FROM MSFT_SmbServerConfiguration", LimiteWmi);
        static bool? Exige(List<Dictionary<string, object?>>? filas) =>
            filas is { Count: > 0 } ? Booleano(filas[0], "RequireSecuritySignature") : null;
        string motivo = cliente is null ? motivoCliente : servidor is null ? motivoServidor : "";
        return new ConfiguracionSmb(Exige(cliente), Exige(servidor), motivo);
    }

    public IReadOnlyList<AdaptadorDeRed> LeerAdaptadores()
    {
        var adaptadores = new List<AdaptadorDeRed>();
        foreach (NetworkInterface red in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (red.OperationalStatus != OperationalStatus.Up
                || red.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;
            List<string> dns;
            try
            {
                dns = red.GetIPProperties().DnsAddresses.Select(direccion => direccion.ToString()).ToList();
            }
            catch (NetworkInformationException)
            {
                dns = [];
            }
            adaptadores.Add(new AdaptadorDeRed(red.Id, red.Name, dns));
        }
        return adaptadores;
    }

    public IReadOnlyList<MiembroDeGrupo>? LeerAdministradores()
    {
        // El nombre del grupo cambia con el idioma («Administradores», «Administrators»…); su SID, no.
        string grupo;
        try
        {
            string completo = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)
                .Translate(typeof(NTAccount)).Value;
            grupo = completo[(completo.LastIndexOf('\\') + 1)..];
        }
        catch (SystemException)
        {
            return null;
        }

        nuint reanudar = 0;
        int error = NativoSeguridad.NetLocalGroupGetMembers(null, grupo, 2, out IntPtr lista,
            NativoSeguridad.MAX_PREFERRED_LENGTH, out int leidos, out _, ref reanudar);
        try
        {
            if (error != NativoSeguridad.NERR_Success) return null;
            int medida = Marshal.SizeOf<NativoSeguridad.LOCALGROUP_MEMBERS_INFO_2>();
            var miembros = new List<MiembroDeGrupo>(leidos);
            for (int i = 0; i < leidos; i++)
            {
                var info = Marshal.PtrToStructure<NativoSeguridad.LOCALGROUP_MEMBERS_INFO_2>(lista + i * medida);
                string sid = info.lgrmi2_sid == IntPtr.Zero ? "" : new SecurityIdentifier(info.lgrmi2_sid).Value;
                string nombre = Marshal.PtrToStringUni(info.lgrmi2_domainandname) is { Length: > 0 } conNombre ? conNombre : sid;
                miembros.Add(new MiembroDeGrupo(nombre, sid, info.lgrmi2_sidusage));
            }
            return miembros;
        }
        finally
        {
            if (lista != IntPtr.Zero) NativoSeguridad.NetApiBufferFree(lista);
        }
    }

    public IReadOnlyList<CuentaLocal>? LeerCuentasLocales()
    {
        uint reanudar = 0;
        int error = NativoSeguridad.NetUserEnum(null, 20, NativoSeguridad.FILTER_NORMAL_ACCOUNT, out IntPtr lista,
            NativoSeguridad.MAX_PREFERRED_LENGTH, out int leidos, out _, ref reanudar);
        try
        {
            if (error != NativoSeguridad.NERR_Success) return null;
            int medida = Marshal.SizeOf<NativoSeguridad.USER_INFO_20>();
            var cuentas = new List<CuentaLocal>(leidos);
            for (int i = 0; i < leidos; i++)
            {
                var info = Marshal.PtrToStructure<NativoSeguridad.USER_INFO_20>(lista + i * medida);
                cuentas.Add(new CuentaLocal(Marshal.PtrToStringUni(info.usri20_name) ?? "", info.usri20_user_id,
                    (info.usri20_flags & NativoSeguridad.UF_ACCOUNTDISABLE) != 0));
            }
            return cuentas;
        }
        finally
        {
            if (lista != IntPtr.Zero) NativoSeguridad.NetApiBufferFree(lista);
        }
    }

    public LecturaWmiPermanente LeerSuscripcionesWmi()
    {
        const string Espacio = @"root\subscription";
        (List<Dictionary<string, object?>>? filtros, string motivo) =
            ConsultarWmi(Espacio, "SELECT * FROM __EventFilter", LimiteWmi);
        if (filtros is null) return new LecturaWmiPermanente(null, null, null, motivo);
        (List<Dictionary<string, object?>>? consumidores, motivo) =
            ConsultarWmi(Espacio, "SELECT * FROM __EventConsumer", LimiteWmi);
        if (consumidores is null) return new LecturaWmiPermanente(null, null, null, motivo);
        (List<Dictionary<string, object?>>? enlaces, motivo) =
            ConsultarWmi(Espacio, "SELECT * FROM __FilterToConsumerBinding", LimiteWmi);
        if (enlaces is null) return new LecturaWmiPermanente(null, null, null, motivo);
        return new LecturaWmiPermanente(
            filtros.Select(filtro => new FiltroWmi(Texto(filtro, "Name") ?? "", Texto(filtro, "Query") ?? "")).ToList(),
            consumidores.Select(consumidor => new ConsumidorWmi(Texto(consumidor, "__CLASS") ?? "", Texto(consumidor, "Name") ?? "",
                OrdenDelConsumidor(consumidor))).ToList(),
            enlaces.Select(enlace => new EnlaceWmi(Texto(enlace, "Filter") ?? "", Texto(enlace, "Consumer") ?? "")).ToList(),
            "");
    }

    /// <summary>Lo que ejecuta un consumidor de WMI. Del script guardado dentro de WMI solo se dice que lo hay.</summary>
    private static string? OrdenDelConsumidor(Dictionary<string, object?> consumidor)
    {
        if (Texto(consumidor, "CommandLineTemplate") is { Length: > 0 } orden) return orden;
        if (Texto(consumidor, "ExecutablePath") is { Length: > 0 } programa) return programa;
        if (Texto(consumidor, "ScriptFileName") is { Length: > 0 } script) return script;
        return Texto(consumidor, "ScriptText") is { Length: > 0 } ? "(un script guardado dentro de WMI)" : null;
    }

    public LecturaTareas LeerTareas()
    {
        string raiz = Path.Combine(Rutas.System32, "Tasks");
        if (!Directory.Exists(raiz)) return new LecturaTareas(null, 0, "No se encuentra la carpeta de las tareas programadas.");
        var opciones = new System.IO.EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint, // sin seguir enlaces a otras carpetas
        };
        var tareas = new List<TareaProgramada>();
        int sinLeer = 0;
        foreach (string archivo in Directory.EnumerateFiles(raiz, "*", opciones))
        {
            if (tareas.Count + sinLeer >= MaximoDeTareas) break;
            try
            {
                if (new FileInfo(archivo).Length > MedidaMaximaDeTarea)
                {
                    sinLeer++;
                    continue;
                }
                using var flujo = new FileStream(archivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                TareaProgramada? tarea = LeerXmlDeTarea(@"\" + Path.GetRelativePath(raiz, archivo), flujo);
                if (tarea is null) sinLeer++;
                else tareas.Add(tarea);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                sinLeer++;
            }
        }
        return new LecturaTareas(tareas, sinLeer, "");
    }

    /// <summary>Una tarea desde su XML: si está habilitada y qué programas lanza. null si no es una tarea o está rota.</summary>
    internal static TareaProgramada? LeerXmlDeTarea(string ruta, Stream xml)
    {
        XDocument documento;
        try
        {
            using XmlReader lector = XmlReader.Create(xml, AjustesXml(ConformanceLevel.Document));
            documento = XDocument.Load(lector);
        }
        catch (XmlException)
        {
            return null;
        }
        XElement? tarea = documento.Root;
        if (tarea is null || tarea.Name.LocalName != "Task") return null;
        string? habilitada = Hijo(Hijo(tarea, "Settings"), "Enabled")?.Value.Trim();
        List<AccionDeTarea> acciones = (Hijo(tarea, "Actions")?.Elements() ?? Enumerable.Empty<XElement>())
            .Where(accion => accion.Name.LocalName == "Exec")
            .Select(exec => new AccionDeTarea(Hijo(exec, "Command")?.Value.Trim() ?? "", Hijo(exec, "Arguments")?.Value.Trim() ?? ""))
            .Where(accion => accion.Programa.Length > 0)
            .ToList();
        return new TareaProgramada(ruta, !string.Equals(habilitada, "false", StringComparison.OrdinalIgnoreCase), acciones);
    }

    private static XElement? Hijo(XElement? padre, string nombre) =>
        padre?.Elements().FirstOrDefault(elemento => elemento.Name.LocalName == nombre);

    /// <summary>Sin DTD ni recursos externos: un XML no puede hacer que se lea otro archivo ni que se use la red.</summary>
    private static XmlReaderSettings AjustesXml(ConformanceLevel nivel) => new()
    {
        ConformanceLevel = nivel,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
        MaxCharactersInDocument = 8_000_000,
    };

    /// <summary>
    /// Con el módulo BitsTransfer que trae Windows, solo para leer. NotifyCmdLine se lee por su nombre: si este Windows no
    /// lo da, sale vacío en vez de fallar.
    /// </summary>
    private const string OrdenBits =
        "Import-Module BitsTransfer -ErrorAction Stop; " +
        "$trabajos = @(Get-BitsTransfer -AllUsers -ErrorAction Stop | ForEach-Object { [pscustomobject]@{ " +
        "Nombre = [string]$_.DisplayName; Estado = [string]$_.JobState; Dueno = [string]$_.OwnerAccount; " +
        "Orden = [string](@($_.PSObject.Properties['NotifyCmdLine'].Value) -join ' '); " +
        "Archivos = @($_.FileList | Select-Object -First 3 | ForEach-Object { [string]$_.RemoteName }) } }); " +
        "ConvertTo-Json -InputObject $trabajos -Depth 3 -Compress";

    public LecturaBits LeerTrabajosBits()
    {
        ResultadoProceso resultado = Ejecutor.PowerShell(OrdenBits, 60);
        if (!resultado.Correcto) return new LecturaBits(null, "No se han podido leer los trabajos de BITS: " + resultado.Motivo);
        try
        {
            return new LecturaBits(TrabajosDesdeJson(resultado.Salida), "");
        }
        catch (JsonException)
        {
            return new LecturaBits(null, "Windows ha contestado algo que no se entiende al preguntar por los trabajos de BITS.");
        }
    }

    /// <summary>Lo que contesta <see cref="OrdenBits"/>: una lista JSON (o un solo objeto) de trabajos.</summary>
    internal static List<TrabajoBits> TrabajosDesdeJson(string salida)
    {
        int principio = salida.IndexOfAny(['[', '{']);
        if (principio < 0) return [];
        using JsonDocument documento = JsonDocument.Parse(salida[principio..]);
        JsonElement raiz = documento.RootElement;
        var filas = new List<JsonElement>();
        if (raiz.ValueKind == JsonValueKind.Array) filas.AddRange(raiz.EnumerateArray());
        else if (raiz.ValueKind == JsonValueKind.Object) filas.Add(raiz);
        var trabajos = new List<TrabajoBits>();
        foreach (JsonElement fila in filas.Where(fila => fila.ValueKind == JsonValueKind.Object))
        {
            var archivos = new List<string>();
            if (fila.TryGetProperty("Archivos", out JsonElement lista))
            {
                if (lista.ValueKind == JsonValueKind.Array)
                    archivos.AddRange(lista.EnumerateArray().Select(CadenaJson).Where(archivo => archivo.Length > 0));
                else if (CadenaJson(lista) is { Length: > 0 } uno) archivos.Add(uno);
            }
            trabajos.Add(new TrabajoBits(Campo(fila, "Nombre"), Campo(fila, "Estado"), Campo(fila, "Dueno"), Campo(fila, "Orden").Trim(),
                archivos));
        }
        return trabajos;
    }

    private static string Campo(JsonElement fila, string nombre) =>
        fila.TryGetProperty(nombre, out JsonElement valor) ? CadenaJson(valor) : "";

    private static string CadenaJson(JsonElement valor) => valor.ValueKind switch
    {
        JsonValueKind.String => valor.GetString() ?? "",
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => valor.GetRawText(),
        _ => "",
    };

    public LecturaEventos LeerEventos(string registro, IReadOnlyList<int> ids, TimeSpan antiguedad, string? proveedor)
    {
        string numeros = string.Join(" or ", ids.Select(id => "EventID=" + id.ToString(CultureInfo.InvariantCulture)));
        long milisegundos = Math.Max(1L, (long)antiguedad.TotalMilliseconds);
        string deQuien = proveedor is null ? "" : $"Provider[@Name='{proveedor}'] and ";
        string consulta = $"*[System[{deQuien}({numeros}) and TimeCreated[timediff(@SystemTime) <= " +
            milisegundos.ToString(CultureInfo.InvariantCulture) + "]]]";
        // /f:xml da el XML del evento, que no cambia con el idioma de Windows (el texto traducido no se pide).
        ResultadoProceso resultado = Ejecutor.Sistema("wevtutil.exe", "qe", registro, "/q:" + consulta, "/f:xml", "/rd:true",
            "/c:500");
        if (!resultado.Correcto)
        {
            return new LecturaEventos(null, resultado.Codigo switch
            {
                RegistroDeEventosQueNoExiste => "Este Windows no tiene ese registro de eventos.",
                AccesoDenegado => "Windows no deja leer ese registro de eventos.",
                _ => "No se ha podido leer el registro de eventos: " + resultado.Motivo,
            });
        }
        try
        {
            return new LecturaEventos(LeerXmlDeEventos(resultado.Salida), "");
        }
        catch (XmlException)
        {
            return new LecturaEventos(null, "Windows ha contestado algo que no se entiende al leer el registro de eventos.");
        }
    }

    /// <summary>Lo que contesta wevtutil qe /f:xml: varios &lt;Event&gt; seguidos, sin un elemento que los agrupe.</summary>
    internal static List<EventoLeido> LeerXmlDeEventos(string xml)
    {
        var eventos = new List<EventoLeido>();
        if (string.IsNullOrWhiteSpace(xml)) return eventos;
        using var lector = XmlReader.Create(new StringReader(xml), AjustesXml(ConformanceLevel.Fragment));
        lector.MoveToContent();
        while (!lector.EOF)
        {
            if (lector.NodeType == XmlNodeType.Element && lector.LocalName == "Event")
            {
                if (XNode.ReadFrom(lector) is XElement evento && Evento(evento) is EventoLeido leido) eventos.Add(leido);
            }
            else
            {
                lector.Read();
            }
        }
        return eventos;
    }

    private static EventoLeido? Evento(XElement evento)
    {
        XElement? sistema = Hijo(evento, "System");
        if (sistema is null
            || !int.TryParse(Hijo(sistema, "EventID")?.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
            return null;
        string proveedor = Hijo(sistema, "Provider")?.Attribute("Name")?.Value ?? "";
        DateTime? fecha = DateTime.TryParse(Hijo(sistema, "TimeCreated")?.Attribute("SystemTime")?.Value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime cuando)
            ? cuando.ToLocalTime()
            : null;
        var datos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Hijo(evento, "EventData") is XElement datosDelEvento)
        {
            int numero = 0;
            foreach (XElement dato in datosDelEvento.Elements().Where(elemento => elemento.Name.LocalName == "Data"))
            {
                numero++;
                string nombre = dato.Attribute("Name")?.Value is { Length: > 0 } conNombre ? conNombre : "Dato" + numero;
                datos[nombre] = dato.Value;
            }
        }
        if (Hijo(evento, "UserData")?.Elements().FirstOrDefault() is XElement datosDeUsuario)
        {
            foreach (XElement dato in datosDeUsuario.Elements()) datos[dato.Name.LocalName] = dato.Value;
        }
        return new EventoLeido(id, fecha, proveedor, datos);
    }

    public LecturaArchivo LeerLineas(string ruta)
    {
        try
        {
            var info = new FileInfo(ruta);
            if (!info.Exists) return new LecturaArchivo(null, Existe: false, "");
            if (info.Length > MedidaMaximaDeTexto)
                return new LecturaArchivo(null, Existe: true, "El archivo es demasiado grande para revisarlo (más de 16 MB).");
            using var flujo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var lector = new StreamReader(flujo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var lineas = new List<string>();
            while (lector.ReadLine() is string linea) lineas.Add(linea);
            return new LecturaArchivo(lineas, Existe: true, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new LecturaArchivo(null, Existe: true,
                e is IOException ? "No se ha podido leer el archivo." : "Windows no deja leer el archivo.");
        }
    }
}
