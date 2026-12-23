using System.Text;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Registro de actividad: optimizador_log.txt, en la carpeta de datos.</summary>
internal static class Bitacora
{
    private static bool _noSePuedeEscribir;

    public static void Escribir(string texto)
    {
        if (_noSePuedeEscribir || CarpetaDatos.Problema is not null) return;
        try
        {
            string linea = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {texto}{Environment.NewLine}";
            File.AppendAllText(Rutas.ArchivoBitacora, linea, Encoding.UTF8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Quedarse sin registro de actividad no debe parar el programa.
            _noSePuedeEscribir = true;
        }
    }
}
