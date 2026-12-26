using Microsoft.Win32;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>Un Windows de mentira, en memoria: las pruebas lo cambian sin tocar el equipo donde se pasan.</summary>
internal sealed class WindowsSimulado : IRegistro, IServicios, ITareas, IEnergia, IHerramientas
{
    public static readonly Guid PlanEquilibrado = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    public static readonly Guid PlanAltoRendimiento = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

    private readonly SortedDictionary<string, ValorLeido> _valores = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedSet<string> _claves = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedDictionary<string, EstadoServicio> _servicios = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedDictionary<string, bool> _tareas = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedSet<Guid> _planes = [PlanEquilibrado, PlanAltoRendimiento];
    private Guid _planActivo = PlanEquilibrado;

    /// <summary>Todo lo que el programa ha cambiado, en orden.</summary>
    public List<string> Sucesos { get; } = [];

    /// <summary>
    /// Valores que Windows protege (UCPD): escribirlos da error, borrarlos no hace nada, sin avisar, y su carpeta se puede
    /// crear pero ya no se puede borrar. Comprobado en un Windows 11 25H2.
    /// </summary>
    public HashSet<string> Protegidos { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Se llama justo antes de cada cambio.</summary>
    public Action<string>? AntesDeCambiar { get; set; }

    /// <summary>Donde Windows apunta en qué discos está encendida la Protección del sistema, con una línea por disco.</summary>
    public const string DiscosProtegidos = @"HKLM\" + PuntoRestauracion.RutaDiscosProtegidos;

    /// <summary>
    /// La Protección del sistema en el disco de Windows (Rutas.DiscoWindows). Como en Windows, está apuntada en el Registro:
    /// una línea como \\?\Volume{…}\:(C%3A) por cada disco protegido, y sin ninguno, ni siquiera el valor.
    /// </summary>
    public bool ProteccionDelSistema
    {
        get => Valor(DiscosProtegidos, PuntoRestauracion.ValorDiscosProtegidos) is string[] discos &&
            discos.Any(linea => linea.EndsWith($"({Rutas.DiscoWindows}%3A)", StringComparison.OrdinalIgnoreCase));
        set
        {
            if (value)
            {
                PonerValor(DiscosProtegidos, PuntoRestauracion.ValorDiscosProtegidos,
                    new[] { @"\\?\Volume{5a1c3e2b-7d4f-4c1a-9b8e-2f6d0c3a1b9e}\:(" + Rutas.DiscoWindows + "%3A)" },
                    RegistryValueKind.MultiString);
            }
            else
            {
                _valores.Remove($"{DiscosProtegidos}|{PuntoRestauracion.ValorDiscosProtegidos}");
            }
        }
    }

    /// <summary>false: Windows no deja crear puntos por algo que el programa no puede ver, y contesta <see cref="FalloAlCrearPuntos"/>.</summary>
    public bool SePuedenCrearPuntos { get; set; } = true;

    /// <summary>
    /// Lo que contesta PowerShell entonces. Por defecto, un error sin recoger, tal como lo escribe PowerShell: el mensaje,
    /// partido en dos líneas porque es largo, dónde ha fallado y el código.
    /// </summary>
    public ResultadoProceso FalloAlCrearPuntos { get; set; } = new(1, "",
        "Checkpoint-Computer : Este comando no se puede ejecutar debido al siguiente error: El servidor RPC no está\r\n" +
        "disponible. (Excepción de HRESULT: 0x800706BA)\r\n" +
        "En línea: 1 Carácter: 107\r\n" +
        "+ ... ; Checkpoint-Computer -Description 'Antes de MiOptimizadorWin11' -Re ...\r\n" +
        "+       ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~\r\n" +
        "    + CategoryInfo          : NotSpecified: (:) [Checkpoint-Computer], COMException\r\n" +
        "    + FullyQualifiedErrorId : ExceptionOnCheckpointComputer,Microsoft.PowerShell.Commands.CheckpointComputerCommand\r\n");

    /// <summary>Lo que dice Windows, en español, cuando Restaurar sistema o un servicio que necesita están deshabilitados.</summary>
    public const string ServicioDeshabilitado = "Este comando no se puede ejecutar debido al siguiente error: No se puede iniciar " +
        "el servicio, ya sea porque está deshabilitado o porque no tiene dispositivos habilitados asociados a él.";

    /// <summary>Lo que hay elegido. Windows lo recuerda aunque SysMain esté parado.</summary>
    public bool CompresionDeMemoria { get; private set; } = true;

    /// <summary>Lo que está pasando: al parar SysMain se deja de comprimir, aunque nadie lo haya desactivado.</summary>
    private bool _comprimiendo = true;

    /// <summary>Modo de energía con el equipo enchufado. Vacío = Equilibrado; null = este Windows no lo ofrece.</summary>
    public Guid? ModoDeEnergia { get; set; } = Guid.Empty;

    /// <summary>true si hay una actualización esperando a que se reinicie.</summary>
    public bool ReinicioPendiente { get; set; }

    /// <summary>Servicios que no se dejan parar, como Windows Update cuando está instalando algo.</summary>
    public HashSet<string> Ocupados { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Lo que contesta DISM a «¿conviene limpiar?».</summary>
    public string LimpiezaRecomendada { get; set; } = "Yes";

    public long CacheDeDistribucion { get; set; }

    /// <summary>Lo que contesta wevtutil cuando se le pide el último arranque.</summary>
    public string EventoDeArranque { get; set; } = "";

    // ---------- Preparar el escenario ----------

    public void PonerValor(string rutaCompleta, string nombre, object dato, RegistryValueKind tipo = RegistryValueKind.DWord)
    {
        CrearClave(rutaCompleta);
        _valores[$"{rutaCompleta}|{nombre}"] = new ValorLeido(dato, tipo);
    }

    public void PonerServicio(string nombre, EstadoServicio estado)
    {
        _servicios[nombre] = estado;
        if (nombre == "SysMain") _comprimiendo = estado.EnMarcha && CompresionDeMemoria;
    }

    public void PonerTarea(string ruta, bool habilitada) => _tareas[ruta] = habilitada;

    // ---------- Mirar el resultado ----------

    public object? Valor(string rutaCompleta, string nombre) => _valores.GetValueOrDefault($"{rutaCompleta}|{nombre}")?.Dato;

    public EstadoServicio Servicio(string nombre) => _servicios[nombre];

    public bool Tarea(string ruta) => _tareas[ruta];

    public Guid PlanActivo() => _planActivo;

    /// <summary>El estado entero en una lista de textos, para comparar el antes y el después.</summary>
    public List<string> Foto() =>
    [
        .. _claves.Select(clave => "clave " + clave),
        .. _valores.Select(v => $"valor {v.Key} = {v.Value.Tipo} {ValorRegistro.ATexto(v.Value.Dato, v.Value.Tipo)}"),
        .. _servicios.Select(s => $"servicio {s.Key} = {s.Value}"),
        .. _tareas.Select(t => $"tarea {t.Key} = {t.Value}"),
        .. _planes.Select(plan => $"plan {plan}"),
        $"plan activo {_planActivo}",
        $"compresión de memoria {CompresionDeMemoria}",
        $"modo de energía {ModoDeEnergia}",
    ];

    // ---------- Registro ----------

    public ValorLeido? Leer(bool deUsuario, string ruta, string nombre) =>
        _valores.GetValueOrDefault($"{Completa(deUsuario, ruta)}|{nombre}");

    public bool ExisteClave(bool deUsuario, string ruta) => _claves.Contains(Completa(deUsuario, ruta));

    public IReadOnlyList<string> Nombres(bool deUsuario, string ruta)
    {
        string principio = Completa(deUsuario, ruta) + "|";
        return _valores.Keys
            .Where(v => v.StartsWith(principio, StringComparison.OrdinalIgnoreCase))
            .Select(v => v[principio.Length..])
            .ToList();
    }

    public IReadOnlyList<string> Subclaves(bool deUsuario, string ruta)
    {
        string principio = Completa(deUsuario, ruta) + @"\";
        return _claves
            .Where(c => c.StartsWith(principio, StringComparison.OrdinalIgnoreCase) && !c[principio.Length..].Contains('\\'))
            .Select(c => c[principio.Length..])
            .ToList();
    }

    public void Escribir(bool deUsuario, string ruta, string nombre, object dato, RegistryValueKind tipo)
    {
        string completa = Completa(deUsuario, ruta);
        Anotar($"escribir {completa}|{nombre}");
        CrearClave(completa); // Windows deja crear la carpeta aunque luego proteja el valor.
        if (Protegidos.Contains($"{completa}|{nombre}")) throw new UnauthorizedAccessException("Acceso denegado");
        _valores[$"{completa}|{nombre}"] = new ValorLeido(dato, tipo);
    }

    public void BorrarValor(bool deUsuario, string ruta, string nombre)
    {
        string valor = $"{Completa(deUsuario, ruta)}|{nombre}";
        Anotar("borrar " + valor);
        if (!Protegidos.Contains(valor)) _valores.Remove(valor);
    }

    public bool BorrarClaveSiEstaVacia(bool deUsuario, string ruta)
    {
        string completa = Completa(deUsuario, ruta);
        bool tieneAlgo = _valores.Keys.Any(v => v.StartsWith(completa + "|", StringComparison.OrdinalIgnoreCase))
            || _claves.Any(c => c.StartsWith(completa + @"\", StringComparison.OrdinalIgnoreCase));
        if (tieneAlgo) return false;
        Anotar("borrar clave " + completa);
        if (Protegidos.Any(v => v.StartsWith(completa + "|", StringComparison.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException("Acceso denegado");
        _claves.Remove(completa);
        return true;
    }

    // ---------- Servicios ----------

    public EstadoServicio? Leer(string nombre) => _servicios.GetValueOrDefault(nombre);

    public void CambiarInicio(string nombre, int inicio, bool retrasado)
    {
        Anotar($"inicio de {nombre} = {inicio}");
        EstadoServicio antes = _servicios[nombre];
        // Igual que Windows: el inicio retrasado solo se toca si el servicio queda en automático.
        _servicios[nombre] = antes with
        {
            Inicio = inicio,
            Retrasado = inicio == TipoInicio.Automatico ? retrasado : antes.Retrasado,
        };
    }

    public void IntentarDetener(string nombre)
    {
        Anotar("detener " + nombre);
        if (Ocupados.Contains(nombre)) return;
        PonerServicio(nombre, _servicios[nombre] with { EnMarcha = false });
    }

    public void IntentarArrancar(string nombre)
    {
        Anotar("arrancar " + nombre);
        PonerServicio(nombre, _servicios[nombre] with { EnMarcha = true });
    }

    // ---------- Tareas ----------

    public bool? EstaHabilitada(string carpeta, string nombre) =>
        _tareas.TryGetValue($@"{carpeta}\{nombre}", out bool habilitada) ? habilitada : null;

    public void Habilitar(string carpeta, string nombre, bool habilitada)
    {
        Anotar($@"tarea {carpeta}\{nombre} = {habilitada}");
        _tareas[$@"{carpeta}\{nombre}"] = habilitada;
    }

    // ---------- Energía ----------

    public void Activar(Guid plan)
    {
        Anotar("activar el plan " + plan);
        if (!_planes.Contains(plan)) throw new InvalidOperationException("ese plan no existe");
        _planActivo = plan;
    }

    public bool Existe(Guid plan) => _planes.Contains(plan);

    public string Nombre(Guid plan) => plan.ToString("D");

    public Guid? ModoEnchufado() => ModoDeEnergia;

    public void PonerModoEnchufado(Guid modo)
    {
        Anotar("modo de energía " + modo);
        ModoDeEnergia = modo;
    }

    // ---------- Herramientas ----------

    public void Abrir(string direccion) => Anotar("abrir " + direccion);

    public ResultadoProceso Ejecutar(string programa, string[] argumentos, int segundosMaximos)
    {
        // El programa solo puede usar las herramientas de System32, nunca otra que se llame igual.
        Assert.StartsWith(Rutas.System32 + @"\", programa);
        string orden = Path.GetFileName(programa) + " " + string.Join(' ', argumentos);
        if (orden == "fsutil.exe behavior set disablelastaccess 1")
        {
            Anotar(orden);
            PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableLastAccessUpdate",
                unchecked((int)0x80000001));
            return Bien();
        }
        if (orden.Contains("Get-MMAgent")) return Bien(_comprimiendo.ToString());
        if (orden.Contains("Disable-MMAgent -MemoryCompression") || orden.Contains("Enable-MMAgent -MemoryCompression"))
        {
            CompresionDeMemoria = _comprimiendo = orden.Contains("Enable-MMAgent");
            Anotar($"compresión de memoria = {CompresionDeMemoria}");
            return Bien();
        }
        if (orden.StartsWith("powercfg.exe /duplicatescheme ", StringComparison.Ordinal))
        {
            Anotar(orden);
            _planes.Add(Guid.Parse(argumentos[2]));
            return Bien();
        }
        if (orden.StartsWith("powercfg.exe /delete ", StringComparison.Ordinal))
        {
            Anotar(orden);
            _planes.Remove(Guid.Parse(argumentos[1]));
            return Bien();
        }
        if (orden.Contains("Checkpoint-Computer"))
        {
            if (!SePuedenCrearPuntos) return FalloAlCrearPuntos;
            // Como Windows: con la directiva DisableSR, con la Protección apagada o sin uno de sus servicios, se niega
            // con ServiceDisabled. Lo que llega es la línea con la que lo explican las órdenes del programa.
            if (!ProteccionDelSistema || Directiva("DisableSR") || PuntoRestauracion.Servicios.Any(Deshabilitado))
                return new ResultadoProceso(2, $"{ResultadoProceso.Marca}ServiceDisabled|{ServicioDeshabilitado}\r\n", "");
            Anotar("punto de restauración");
            return Bien();
        }
        if (orden.Contains("Enable-ComputerRestore"))
        {
            // Solo se enciende en el disco que se le dice: -Drive 'C:\'.
            int disco = orden.IndexOf("-Drive '", StringComparison.Ordinal);
            char letra = disco >= 0 ? orden[disco + "-Drive '".Length] : '?';
            Anotar($"encender la Protección del sistema en {letra}:");
            if (letra == Rutas.DiscoWindows) ProteccionDelSistema = true;
            return Bien();
        }
        if (orden.Contains("Remove-Appx"))
        {
            Anotar("quitar apps");
            return Mal("la simulación no quita apps");
        }
        if (orden.Contains("Get-AppxPackage"))
            return Bien("USUARIO|Microsoft.BingNews|Microsoft.BingNews_1.0.0.0_x64__8wekyb3d8bbwe|False");
        if (orden.Contains("Microsoft.Update.SystemInfo")) return Bien($"REINICIO={ReinicioPendiente}\nOCUPADO=False");
        if (orden.Contains("Get-DeliveryOptimizationPerfSnap")) return Bien(CacheDeDistribucion.ToString());
        if (orden.Contains("Delete-DeliveryOptimizationCache -Force"))
        {
            Anotar("vaciar Optimización de distribución");
            CacheDeDistribucion = 0;
            return Bien();
        }
        if (orden == "Dism.exe /Online /English /Cleanup-Image /AnalyzeComponentStore")
        {
            // Copiado de un Windows 11 25H2.
            return Bien("Component Store (WinSxS) information:\r\n\r\nActual Size of Component Store : 12.95 GB\r\n\r\n" +
                "    Backups and Disabled Features : 3.74 GB\r\n    Cache and Temporary Data :  0 bytes\r\n\r\n" +
                $"Component Store Cleanup Recommended : {LimpiezaRecomendada}\r\n\r\nThe operation completed successfully.");
        }
        if (orden == "Dism.exe /Online /English /Cleanup-Image /StartComponentCleanup")
        {
            Anotar(orden);
            return Bien();
        }
        if (orden.StartsWith("wevtutil.exe qe ", StringComparison.Ordinal)) return Bien(EventoDeArranque);
        if (orden == "ipconfig.exe /flushdns" || orden.Contains("Optimize-Volume")) return Bien();
        return Mal("la simulación no conoce esta orden: " + orden);
    }

    private bool Directiva(string nombre) =>
        Valor(@"HKLM\" + PuntoRestauracion.RutaDirectivas, nombre) is int valor && valor != 0;

    private bool Deshabilitado(ServicioDelPunto servicio) =>
        _servicios.TryGetValue(servicio.Nombre, out EstadoServicio? estado) && estado.Inicio == TipoInicio.Deshabilitado;

    private static ResultadoProceso Bien(string salida = "") => new(0, salida, "");

    private static ResultadoProceso Mal(string motivo) => new(1, "", motivo);

    private void Anotar(string suceso)
    {
        AntesDeCambiar?.Invoke(suceso);
        Sucesos.Add(suceso);
    }

    private void CrearClave(string completa)
    {
        for (string ruta = completa; ruta.Contains('\\'); ruta = ruta[..ruta.LastIndexOf('\\')]) _claves.Add(ruta);
    }

    private static string Completa(bool deUsuario, string ruta) => (deUsuario ? @"HKCU\" : @"HKLM\") + ruta;
}
