using Microsoft.Win32;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

// Las pruebas comparten las puertas a Windows, así que van de una en una.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace MiOptimizadorWin11.Pruebas;

/// <summary>Base de las pruebas en memoria: un Windows 11 simulado y una carpeta temporal para el respaldo.</summary>
public abstract class PruebaSimulada : IDisposable
{
    private protected const string Avanzado = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private protected const string Publicidad = @"HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    private protected const string Dsh = @"HKLM\SOFTWARE\Policies\Microsoft\Dsh";
    private protected const string Buscador = @"HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings";
    private protected const string Graficos = @"HKCU\Software\Microsoft\DirectX\UserGpuPreferences";
    private protected const string Disco = @"HKLM\SYSTEM\CurrentControlSet\Control\FileSystem";
    private protected const string Compatibilidad = @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser";
    private protected const string Recogida = @"\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector";

    private protected const string Prefetch =
        @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters";
    private protected const string Edge = @"HKLM\SOFTWARE\Policies\Microsoft\Edge";

    /// <summary>Los valores de MMCSS (Multimedia). Ojo: en las pruebas nada puede llamarse Multimedia, como la clase.</summary>
    private protected const string Mmcss = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";

    private readonly DirectoryInfo _carpeta = Directory.CreateTempSubdirectory("MiOptimizadorWin11_");

    protected PruebaSimulada()
    {
        // Antes de preparar el Windows simulado: su Protección del sistema se apunta en el disco de Windows.
        Rutas.DiscoWindows = Rutas.LetraDe(Rutas.Windows);
        Consola.EnVentana = false;
        Windows = CrearWindows11();
        Plataforma.Registro = Windows;
        Plataforma.Servicios = Windows;
        Plataforma.Tareas = Windows;
        Plataforma.Energia = Windows;
        Plataforma.Herramientas = Windows;
        Rutas.Datos = _carpeta.FullName;
        Arranque.CarpetaInicio = deUsuario => CarpetaDePrueba(deUsuario ? "Inicio" : "Inicio de todos");
        LimpiezaProfunda.Descargas = CarpetaDePrueba("Download");
        LimpiezaProfunda.Sombreadores = CarpetaDePrueba("D3DSCache");
        Motor.Simulacion = false;
        Motor.PuntoResuelto = false;
        Consola.Desatendida = true;
    }

    private protected WindowsSimulado Windows { get; }

    public void Dispose()
    {
        _carpeta.Delete(recursive: true);
        GC.SuppressFinalize(this);
    }

    private protected string CarpetaDePrueba(string nombre) => _carpeta.CreateSubdirectory(nombre).FullName;

    /// <summary>Como si la persona escribiera eso en el menú. Al acabarse, el programa entiende que se ha cerrado la ventana.</summary>
    private protected static void Escribir(params string[] teclas)
    {
        Consola.Desatendida = false;
        Console.SetIn(new StringReader(string.Concat(teclas.Select(tecla => tecla + "\n"))));
    }

    private protected static void ContestarSiATodo() => Escribir(Enumerable.Repeat("S", 100).ToArray());

    private protected static void Aplicar(IReadOnlyList<Ajuste> ajustes, Equipo equipo)
    {
        ContestarSiATodo();
        Assert.Equal(Resultado.Correcto, Motor.Ejecutar("Prueba", ajustes, [], equipo));
    }

    private protected static Equipo DeMesa() => new()
    {
        Edicion = "Pro",
        Version = "25H2",
        Compilacion = 26200,
        Procesador = "Procesador de prueba",
        Hilos = 12,
        RamInstaladaGb = 32,
        Disco = TipoDisco.Ssd,
        Recall = new Lazy<bool>(() => true),
    };

    private protected static Equipo Portatil() => new()
    {
        Edicion = "Home",
        Version = "25H2",
        Compilacion = 26200,
        Procesador = "Procesador de prueba",
        Hilos = 8,
        RamInstaladaGb = 8,
        TieneBateria = true,
        ModernStandby = true,
        Disco = TipoDisco.Ssd,
        Recall = new Lazy<bool>(() => false),
    };

    /// <summary>El Windows de las máquinas de GitHub: sin Tienda, Recall ni puntos de restauración.</summary>
    private protected static Equipo Servidor() => new()
    {
        Compilacion = 26100,
        EsServidor = true,
        Procesador = "Procesador de prueba",
        RamInstaladaGb = 16,
        Disco = TipoDisco.Ssd,
        Recall = new Lazy<bool>(() => false),
    };

    private static WindowsSimulado CrearWindows11()
    {
        var windows = new WindowsSimulado();
        // Ajustes que ya existen y hay que devolver tal cual...
        windows.PonerValor(Avanzado, "ShowCopilotButton", 1);
        windows.PonerValor(Avanzado, "ShowSyncProviderNotifications", 1);
        windows.PonerValor(Publicidad, "SilentInstalledAppsEnabled", 1);
        windows.PonerValor(Buscador, "IsDynamicSearchBoxEnabled", 1);
        windows.PonerValor(@"HKCU\Control Panel\Desktop", "MenuShowDelay", "400", RegistryValueKind.String);
        windows.PonerValor(Graficos, "DirectXUserGlobalSettings", "VRROptimizeEnable=0;", RegistryValueKind.String);
        windows.PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 2);
        windows.PonerValor(Disco, "NtfsDisableLastAccessUpdate", unchecked((int)0x80000002));
        windows.PonerValor(Prefetch, "EnablePrefetcher", 3);
        windows.PonerValor(Mmcss, "SystemResponsiveness", 20); // MMCSS como viene en Windows 11.
        windows.PonerValor(Mmcss, "NetworkThrottlingIndex", 10);
        // ...y las carpetas del Registro donde el programa crea los que faltan.
        windows.PonerValor(@"HKLM\SOFTWARE\Policies\Microsoft", "Otra", 1);
        windows.PonerValor(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval", 1);
        // La Protección del sistema, encendida en el disco de Windows, y los servicios que hacen falta para crear puntos.
        windows.ProteccionDelSistema = true;
        windows.PonerServicio("VSS", new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: false));
        windows.PonerServicio("swprv", new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: false));
        windows.PonerServicio("EventSystem", new EstadoServicio(TipoInicio.Automatico, Retrasado: false, EnMarcha: true));

        windows.PonerServicio("DiagTrack", new EstadoServicio(TipoInicio.Automatico, Retrasado: true, EnMarcha: true));
        windows.PonerServicio("WSAIFabricSvc", new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: false));
        windows.PonerServicio("SysMain", new EstadoServicio(TipoInicio.Automatico, Retrasado: false, EnMarcha: true));
        windows.PonerTarea(Compatibilidad, habilitada: true);
        windows.PonerTarea(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator", habilitada: true);
        windows.PonerTarea(Recogida, habilitada: false); // Windows la trae apagada: al revertir debe seguir apagada.
        return windows;
    }
}
