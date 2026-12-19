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

    public bool ProteccionDelSistema { get; set; } = true;
    public bool SePuedenCrearPuntos { get; set; } = true;
    public bool CompresionDeMemoria { get; set; } = true;

    // ---------- Preparar el escenario ----------

    public void PonerValor(string rutaCompleta, string nombre, object dato, RegistryValueKind tipo = RegistryValueKind.DWord)
    {
        CrearClave(rutaCompleta);
        _valores[$"{rutaCompleta}|{nombre}"] = new ValorLeido(dato, tipo);
    }

    public void PonerServicio(string nombre, EstadoServicio estado) => _servicios[nombre] = estado;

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
    ];

    // ---------- Registro ----------

    public ValorLeido? Leer(bool deUsuario, string ruta, string nombre) =>
        _valores.GetValueOrDefault($"{Completa(deUsuario, ruta)}|{nombre}");

    public bool ExisteClave(bool deUsuario, string ruta) => _claves.Contains(Completa(deUsuario, ruta));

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
        _servicios[nombre] = _servicios[nombre] with { EnMarcha = false };
    }

    public void IntentarArrancar(string nombre)
    {
        Anotar("arrancar " + nombre);
        _servicios[nombre] = _servicios[nombre] with { EnMarcha = true };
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

    // ---------- Herramientas ----------

    public ResultadoProceso Ejecutar(string programa, string[] argumentos, int segundosMaximos)
    {
        string orden = Path.GetFileName(programa) + " " + string.Join(' ', argumentos);
        if (orden == "fsutil.exe behavior set disablelastaccess 1")
        {
            Anotar(orden);
            PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableLastAccessUpdate",
                unchecked((int)0x80000001));
            return Bien();
        }
        if (orden.Contains("Get-MMAgent")) return Bien(CompresionDeMemoria.ToString());
        if (orden.Contains("Disable-MMAgent -MemoryCompression") || orden.Contains("Enable-MMAgent -MemoryCompression"))
        {
            CompresionDeMemoria = orden.Contains("Enable-MMAgent");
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
            if (!ProteccionDelSistema || !SePuedenCrearPuntos) return Mal("la Protección del sistema está apagada");
            Anotar("punto de restauración");
            return Bien();
        }
        if (orden.Contains("Enable-ComputerRestore"))
        {
            Anotar("encender la Protección del sistema");
            ProteccionDelSistema = true;
            return Bien();
        }
        if (orden.Contains("Remove-Appx"))
        {
            Anotar("quitar apps");
            return Mal("la simulación no quita apps");
        }
        if (orden.Contains("Get-AppxPackage"))
            return Bien("USUARIO|Microsoft.BingNews|Microsoft.BingNews_1.0.0.0_x64__8wekyb3d8bbwe|False");
        if (orden == "ipconfig.exe /flushdns" || orden.Contains("Optimize-Volume")) return Bien();
        return Mal("la simulación no conoce esta orden: " + orden);
    }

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
