using System.Security;
using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Un servicio de Windows sin el que no se pueden crear puntos de restauración.</summary>
/// <param name="Nombre">El nombre corto, el que no cambia con el idioma de Windows: VSS, swprv o EventSystem.</param>
/// <param name="Visible">Cómo sale en la lista de «Servicios» de un Windows en español.</param>
/// <param name="InicioNormal">Cómo viene en Windows 11 (TipoInicio).</param>
internal sealed record ServicioDelPunto(string Nombre, string Visible, int InicioNormal)
{
    /// <summary>Lo que hay que elegir en «Tipo de inicio» para dejarlo como viene.</summary>
    public string InicioNormalEnTexto => InicioNormal == TipoInicio.Automatico ? "Automático" : "Manual";
}

/// <summary>
/// Lo que se ve, solo mirando, cuando Windows no deja crear el punto: las directivas que lo impiden, los servicios
/// deshabilitados y si la Protección del sistema está encendida en el disco de Windows.
/// </summary>
/// <param name="Disco">La letra del disco donde está instalado Windows.</param>
/// <param name="Directivas">Las directivas de Restaurar sistema que están puestas: DisableSR, DisableConfig.</param>
/// <param name="ProteccionEncendida">null si no se ha podido saber.</param>
internal sealed record DiagnosticoDelPunto(
    char Disco,
    IReadOnlyList<string> Directivas,
    IReadOnlyList<ServicioDelPunto> Deshabilitados,
    bool? ProteccionEncendida)
{
    public bool ProteccionApagada => ProteccionEncendida == false;

    /// <summary>Encenderla solo sirve si es lo único que falla: con una directiva o un servicio deshabilitado, no.</summary>
    public bool SoloFaltaLaProteccion => ProteccionApagada && Directivas.Count == 0 && Deshabilitados.Count == 0;

    /// <summary>No se ha visto nada que lo impida.</summary>
    public bool SinCausa => Directivas.Count == 0 && Deshabilitados.Count == 0 && !ProteccionApagada;

    /// <summary>Una línea para el registro de actividad.</summary>
    public string ParaElRegistro()
    {
        string proteccion = ProteccionEncendida switch
        {
            true => "encendida",
            false => "apagada",
            null => "sin saber",
        };
        return $"Directivas puestas: {(Directivas.Count > 0 ? string.Join(", ", Directivas) : "ninguna")}. " +
            "Servicios deshabilitados: " +
            $"{(Deshabilitados.Count > 0 ? string.Join(", ", Deshabilitados.Select(servicio => servicio.Nombre)) : "ninguno")}. " +
            $"Protección del sistema en el disco {Disco}: {proteccion}.";
    }
}

/// <summary>Puntos de restauración: una foto de los ajustes de Windows a la que se puede volver.</summary>
internal static class PuntoRestauracion
{
    private const string Ruta = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
    private const string Espera = "SystemRestorePointCreationFrequency";

    /// <summary>
    /// Las dos directivas de Restaurar sistema: «Desactivar Restaurar sistema» (DisableSR), con la que Windows no crea
    /// puntos, y «Desactivar configuración» (DisableConfig), con la que no deja encender ni cambiar la Protección del
    /// sistema desde su ventana.
    /// </summary>
    internal const string RutaDirectivas = @"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore";

    private static readonly string[] Directivas = ["DisableSR", "DisableConfig"];

    /// <summary>
    /// Dónde apunta Windows en qué discos está encendida la Protección del sistema: una lista con una línea por disco,
    /// como \\?\Volume{…}\:(C%3A). Microsoft no lo documenta; la prueba en el Windows 11 de GitHub comprueba que sigue
    /// funcionando así, con la Protección encendida y apagada.
    /// </summary>
    internal const string RutaDiscosProtegidos = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SPP\Clients";

    internal const string ValorDiscosProtegidos = "{09F7EDC5-294E-4180-AF6A-FB0E6A0E9513}";

    /// <summary>Los servicios que hacen falta para crear un punto, con cómo vienen en Windows 11.</summary>
    internal static readonly ServicioDelPunto[] Servicios =
    [
        new("VSS", "Instantáneas de volumen", TipoInicio.Manual),
        new("swprv", "Proveedor de instantáneas de software de Microsoft", TipoInicio.Manual),
        new("EventSystem", "Sistema de eventos COM+", TipoInicio.Automatico),
    ];

    /// <summary>
    /// Si algo falla, la causa sale en una sola línea, «MOTIVO|código|mensaje», con el mensaje entero. Si no se recoge,
    /// PowerShell parte el mensaje en varias líneas, y antes solo se enseñaba la primera.
    /// </summary>
    private const string Explicar =
        "[Console]::Out.WriteLine('" + ResultadoProceso.Marca + "' + ([string]$_.FullyQualifiedErrorId).Split(',')[0] + " +
        "'|' + (([string]$_.Exception.Message) -replace '\\s+', ' ').Trim()); ";

    /// <summary>
    /// Windows dice "correcto" aunque no haya creado nada, así que se compara el número del último punto
    /// antes y después.
    /// </summary>
    private const string Ordenes =
        "$ErrorActionPreference = 'Stop'; " +
        "function Ultimo { [int](Get-ComputerRestorePoint | Measure-Object -Property SequenceNumber -Maximum).Maximum }; " +
        "try { " +
        "$antes = Ultimo; " +
        "Checkpoint-Computer -Description 'Antes de MiOptimizadorWin11' -RestorePointType 'MODIFY_SETTINGS'; " +
        "$despues = Ultimo " +
        "} catch { " + Explicar + "exit 2 }; " +
        "if ($despues -le $antes) { [Console]::Out.WriteLine('" + ResultadoProceso.Marca + "NoGuardado|Windows dice que lo " +
        "ha creado, pero no aparece en la lista de puntos de restauración'); exit 3 }";

    /// <returns>null si se ha creado; si no, por qué, con las palabras de Windows.</returns>
    public static FalloDeWindows? Crear()
    {
        // Windows solo deja crear un punto cada 24 horas. Se quita esa espera un momento y luego se deja como estaba.
        ValorLeido? previo = Plataforma.Registro.Leer(false, Ruta, Espera);
        try
        {
            Plataforma.Registro.Escribir(false, Ruta, Espera, 0, RegistryValueKind.DWord);
            ResultadoProceso resultado = Ejecutor.PowerShell(Ordenes, 300);
            return resultado.Correcto ? null : resultado.Fallo();
        }
        finally
        {
            if (previo is null) Plataforma.Registro.BorrarValor(false, Ruta, Espera);
            else Plataforma.Registro.Escribir(false, Ruta, Espera, previo.Dato, previo.Tipo);
        }
    }

    /// <summary>Enciende la Protección del sistema en el disco de Windows; sin ella no hay puntos de restauración.</summary>
    /// <returns>null si ha funcionado; si no, por qué.</returns>
    public static FalloDeWindows? ActivarProteccion()
    {
        ResultadoProceso resultado = Ejecutor.PowerShell(
            $"try {{ Enable-ComputerRestore -Drive '{Rutas.DiscoWindows}:\\' -ErrorAction Stop }} catch {{ {Explicar}exit 2 }}", 120);
        return resultado.Correcto ? null : resultado.Fallo();
    }

    /// <summary>Por qué Windows no deja crear el punto. Solo mira: no cambia nada.</summary>
    public static DiagnosticoDelPunto Diagnosticar()
    {
        char disco = Rutas.DiscoWindows;
        var directivas = new List<string>();
        foreach (string directiva in Directivas)
        {
            if (Leer(RutaDirectivas, directiva)?.Dato is int valor && valor != 0) directivas.Add(directiva);
        }

        var deshabilitados = new List<ServicioDelPunto>();
        foreach (ServicioDelPunto servicio in Servicios)
        {
            try
            {
                if (Plataforma.Servicios.Leer(servicio.Nombre)?.Inicio == TipoInicio.Deshabilitado) deshabilitados.Add(servicio);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
            {
                // Si Windows no deja mirarlo, no se puede decir que esté deshabilitado.
            }
        }
        return new DiagnosticoDelPunto(disco, directivas, deshabilitados, ProteccionEncendida(disco));
    }

    /// <summary>Si la Protección del sistema está encendida en ese disco, según lo que apunta Windows. null si no se sabe.</summary>
    internal static bool? ProteccionEncendida(char disco)
    {
        bool sePuedeLeer = true;
        ValorLeido? valor = Leer(RutaDiscosProtegidos, ValorDiscosProtegidos, () => sePuedeLeer = false);
        if (!sePuedeLeer) return null;
        // Cuando no está encendida en ningún disco, Windows no deja la lista vacía: la quita.
        if (valor is null) return false;
        if (valor.Dato is not string[] discos) return null;
        string letra = $"({char.ToUpperInvariant(disco)}%3A)";
        string? volumen = Volumen(disco);
        return discos.Any(linea => linea.Contains(letra, StringComparison.OrdinalIgnoreCase) ||
            (volumen is not null && linea.StartsWith(volumen, StringComparison.OrdinalIgnoreCase)));
    }

    private static ValorLeido? Leer(string ruta, string nombre, Action? siNoSePuede = null)
    {
        try
        {
            return Plataforma.Registro.Leer(false, ruta, nombre);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            siNoSePuede?.Invoke();
            return null;
        }
    }

    /// <summary>El nombre fijo del disco, \\?\Volume{…}\, o null si Windows no lo da.</summary>
    private static string? Volumen(char disco)
    {
        var nombre = new char[64];
        return Nativo.GetVolumeNameForVolumeMountPointW($@"{disco}:\", nombre, (uint)nombre.Length)
            ? new string(nombre).TrimEnd('\0')
            : null;
    }
}
