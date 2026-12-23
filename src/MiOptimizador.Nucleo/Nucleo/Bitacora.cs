using System.Text;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Registro de actividad: optimizador_log.txt, en la carpeta de datos.</summary>
internal static class Bitacora
{
    /// <summary>La ventana y el hilo del motor pueden escribir a la vez: con esto, las líneas entran de una en una.</summary>
    private static readonly object Cerrojo = new();

    public static void Escribir(string texto)
    {
        if (CarpetaDatos.Problema is not null) return;
        string linea = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {texto}{Environment.NewLine}";
        lock (Cerrojo)
        {
            try
            {
                // Se deja leer y escribir a la vez: si la ventana (u otro programa) tiene abierto el registro para enseñarlo,
                // se sigue apuntando todo.
                using var archivo = new FileStream(Rutas.ArchivoBitacora, FileMode.Append, FileAccess.Write,
                    FileShare.ReadWrite | FileShare.Delete);
                if (archivo.Length == 0) archivo.Write(Encoding.UTF8.Preamble); // Como antes: la marca UTF-8 solo al principio.
                archivo.Write(Encoding.UTF8.GetBytes(linea));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Quedarse sin registro de actividad no debe parar el programa. Se pierde solo esta línea: la siguiente se
                // vuelve a intentar, así que un fallo de un momento no deja el registro apagado para el resto de la sesión.
            }
        }
    }
}
