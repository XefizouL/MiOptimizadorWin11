using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Lo que se recuerda de una vez para otra. Cada dato es null mientras la persona no lo haya elegido.</summary>
internal sealed class DatosPreferencias
{
    /// <summary>El tema de la ventana: «Sistema», «Claro» u «Oscuro».</summary>
    public string? Tema { get; set; }

    /// <summary>Primera pregunta del perfil de la auditoría: «Escritorio» o «Portatil».</summary>
    public string? TipoDeEquipo { get; set; }

    /// <summary>Segunda pregunta: «TrabajoOEstudio», «Diario» o «Gaming».</summary>
    public string? Uso { get; set; }

    /// <summary>Tercera pregunta: si hay carpetas compartidas, un NAS o impresoras viejas en la red local.</summary>
    public bool? RedLocal { get; set; }
}

/// <summary>
/// preferencias.json, en la carpeta de datos: el tema elegido y las tres preguntas de la auditoría. Es independiente del
/// respaldo (backup_original.json): no guarda nada de Windows, «Revertir todo» ni lo lee ni lo toca, y el respaldo nunca
/// lo usa. Si no se puede leer o guardar, el programa sigue igual: solo se olvida lo elegido.
/// </summary>
internal static class Preferencias
{
    /// <summary>Un archivo de preferencias mide unos cientos de bytes: más que esto no es uno de verdad y se ignora.</summary>
    private const long MedidaMaxima = 64 * 1024;

    /// <summary>La ventana puede guardar el tema y las preguntas casi a la vez: con esto, de uno en uno.</summary>
    private static readonly object Cerrojo = new();

    private static readonly JsonSerializerOptions Opciones = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Lo guardado. Nunca lanza: si no hay archivo, está roto o es raro, devuelve unas preferencias vacías.</summary>
    public static DatosPreferencias Leer()
    {
        if (CarpetaDatos.Problema is not null) return new DatosPreferencias();
        try
        {
            var archivo = new FileInfo(Rutas.ArchivoPreferencias);
            if (!archivo.Exists || archivo.Length > MedidaMaxima || archivo.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return new DatosPreferencias();
            return JsonSerializer.Deserialize<DatosPreferencias>(File.ReadAllText(Rutas.ArchivoPreferencias), Opciones)
                ?? new DatosPreferencias();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new DatosPreferencias();
        }
    }

    /// <summary>Lee lo guardado, aplica el cambio y lo guarda, sin tocar los demás datos.</summary>
    /// <returns>null si se ha guardado; si no, el motivo (lo elegido no se recordará, pero nada más falla).</returns>
    public static string? Cambiar(Action<DatosPreferencias> cambio)
    {
        if (CarpetaDatos.Problema is string problema) return problema;
        lock (Cerrojo)
        {
            DatosPreferencias datos = Leer();
            cambio(datos);
            // Como el respaldo: primero se escribe aparte y luego se cambia el nombre, para no dejar nunca un archivo a medias.
            string provisional = Rutas.ArchivoPreferencias + ".tmp";
            try
            {
                using (var archivo = new FileStream(provisional, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(archivo, datos, Opciones);
                    archivo.Flush(flushToDisk: true);
                }
                File.Move(provisional, Rutas.ArchivoPreferencias, overwrite: true);
                return null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Bitacora.Escribir("No se han podido guardar las preferencias: " + e.Message);
                return e.Message;
            }
        }
    }
}
