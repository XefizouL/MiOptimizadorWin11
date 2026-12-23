using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Puntos de restauración: una foto de los ajustes de Windows a la que se puede volver.</summary>
internal static class PuntoRestauracion
{
    private const string Ruta = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
    private const string Espera = "SystemRestorePointCreationFrequency";

    /// <summary>
    /// Windows dice "correcto" aunque no haya creado nada, así que se compara el número del último punto
    /// antes y después.
    /// </summary>
    private const string Ordenes =
        "$ErrorActionPreference = 'Stop'; " +
        "function Ultimo { [int](Get-ComputerRestorePoint | Measure-Object -Property SequenceNumber -Maximum).Maximum }; " +
        "$antes = Ultimo; " +
        "Checkpoint-Computer -Description 'Antes de MiOptimizadorWin11' -RestorePointType 'MODIFY_SETTINGS'; " +
        "if ((Ultimo) -le $antes) { 'Windows no ha guardado el punto'; exit 3 }";

    /// <returns>null si se ha creado; si no, el motivo.</returns>
    public static string? Crear()
    {
        // Windows solo deja crear un punto cada 24 horas. Se quita esa espera un momento y luego se deja como estaba.
        ValorLeido? previo = Plataforma.Registro.Leer(false, Ruta, Espera);
        try
        {
            Plataforma.Registro.Escribir(false, Ruta, Espera, 0, RegistryValueKind.DWord);
            ResultadoProceso resultado = Ejecutor.PowerShell(Ordenes, 300);
            return resultado.Correcto ? null : resultado.Motivo;
        }
        finally
        {
            if (previo is null) Plataforma.Registro.BorrarValor(false, Ruta, Espera);
            else Plataforma.Registro.Escribir(false, Ruta, Espera, previo.Dato, previo.Tipo);
        }
    }

    /// <summary>Enciende la Protección del sistema en el disco de Windows; sin ella no hay puntos de restauración.</summary>
    /// <returns>null si ha funcionado; si no, el motivo.</returns>
    public static string? ActivarProteccion()
    {
        ResultadoProceso resultado = Ejecutor.PowerShell(
            $@"Enable-ComputerRestore -Drive '{Rutas.DiscoWindows}:\' -ErrorAction Stop", 120);
        return resultado.Correcto ? null : resultado.Motivo;
    }
}
