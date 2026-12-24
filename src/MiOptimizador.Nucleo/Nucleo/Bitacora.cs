using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// Registro de actividad: optimizador_log.txt, en la carpeta de datos. Para que no crezca sin límite, cuando pasa del tope
/// se le cambia el nombre a optimizador_log.anterior.txt (si ya había uno, lo sustituye) y se empieza uno nuevo.
/// </summary>
internal static class Bitacora
{
    /// <summary>El tope de siempre: 5 MB, que dan para mucho tiempo de uso.</summary>
    public const long TopeNormal = 5L * 1024 * 1024;

    /// <summary>ERROR_FILE_NOT_FOUND: lo que contesta Windows cuando el archivo no existe.</summary>
    private const int NoExiste = 2;

    /// <summary>La ventana y el hilo del motor pueden escribir a la vez: con esto, las líneas entran de una en una.</summary>
    private static readonly object Cerrojo = new();

    /// <summary>
    /// true si en este registro ya se ha apuntado que no se puede apartar: así ese aviso sale una vez y no en cada línea.
    /// Cada registro nuevo empieza sin él.
    /// </summary>
    private static bool _yaAvisado;

    /// <summary>
    /// Cuando el registro pasa de estos bytes, se aparta antes de escribir la línea siguiente. Solo las pruebas
    /// automáticas lo cambian, para no tener que escribir 5 MB.
    /// </summary>
    public static long Tope { get; set; } = TopeNormal;

    /// <summary>La primera línea de cada registro nuevo, después de la fecha y la hora.</summary>
    public static string AvisoDeContinuacion =>
        $"Sigue del registro anterior, que había crecido mucho y ahora se llama {NombreDelAnterior}.";

    private static string NombreDelAnterior => Path.GetFileName(Rutas.ArchivoBitacoraAnterior);

    public static void Escribir(string texto)
    {
        if (CarpetaDatos.Problema is not null) return;
        DateTime cuando = DateTime.Now;
        lock (Cerrojo)
        {
            // Con el mismo cerrojo que las líneas: mientras se aparta, nadie más escribe, así que no se pierde ninguna.
            bool apartado = ApartarSiPasaDelTope(out string? problema);
            try
            {
                // Se deja leer y escribir a la vez: si la ventana (u otro programa) tiene abierto el registro para enseñarlo,
                // se sigue apuntando todo.
                using var archivo = new FileStream(Rutas.ArchivoBitacora, FileMode.Append, FileAccess.Write,
                    FileShare.ReadWrite | FileShare.Delete);
                bool nuevo = archivo.Length == 0;
                if (nuevo) archivo.Write(Encoding.UTF8.Preamble); // Como antes: la marca UTF-8 solo al principio.
                if (nuevo || apartado) _yaAvisado = false;

                var lineas = new StringBuilder();
                if (apartado) lineas.Append(Linea(cuando, AvisoDeContinuacion));
                bool avisar = false;
                if (problema is not null && !_yaAvisado)
                {
                    lineas.Append(Linea(cuando, problema));
                    avisar = true;
                }
                lineas.Append(Linea(cuando, texto));
                archivo.Write(Encoding.UTF8.GetBytes(lineas.ToString()));
                if (avisar) _yaAvisado = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Quedarse sin registro de actividad no debe parar el programa. Se pierde solo esta línea: la siguiente se
                // vuelve a intentar, así que un fallo de un momento no deja el registro apagado para el resto de la sesión.
            }
        }
    }

    private static string Linea(DateTime cuando, string texto) =>
        $"{cuando:yyyy-MM-dd HH:mm:ss}  {texto}{Environment.NewLine}";

    /// <summary>
    /// Si el registro pasa del tope, lo aparta (<see cref="Apartar"/>). Nunca lanza excepciones: si no se puede, el registro
    /// se queda como está, se sigue escribiendo en él como antes y se vuelve a intentar con la línea siguiente.
    /// </summary>
    /// <param name="problema">Por qué no se ha podido apartar, o null si no hacía falta o ha ido bien.</param>
    /// <returns>true si se acaba de apartar: la línea siguiente empieza un registro nuevo.</returns>
    private static bool ApartarSiPasaDelTope(out string? problema)
    {
        problema = null;
        try
        {
            var actual = new FileInfo(Rutas.ArchivoBitacora);
            return actual.Exists && actual.Length > Tope && Apartar();
        }
        catch (Exception e)
        {
            // Pase lo que pase aquí, el registro sigue funcionando, y el programa también.
            problema = $"No se ha podido apartar este registro, que ha crecido mucho, en {NombreDelAnterior}: {e.Message} " +
                "Se sigue escribiendo aquí y se volverá a intentar con la línea siguiente.";
            return false;
        }
    }

    /// <summary>
    /// Cambia el nombre de optimizador_log.txt a optimizador_log.anterior.txt, quitando antes el anterior si lo hay.
    /// Como en el borrado seguro de la limpieza, no se fía de los nombres: abre cada archivo sin seguir enlaces, mira
    /// que sea un archivo normal (ni un enlace ni una carpeta) y le pregunta a Windows dónde está de verdad. Solo sigue
    /// si los dos están justo en la carpeta de datos, así que nunca toca el respaldo ni ningún otro archivo.
    /// </summary>
    /// <returns>
    /// true si se ha apartado. false si al final no hacía falta: otra copia del programa lo acaba de apartar.
    /// </returns>
    /// <exception cref="IOException">
    /// Algo no está como debe, u otro programa no deja hacerlo. El registro se queda con su nombre.
    /// </exception>
    private static bool Apartar()
    {
        string carpeta;
        using (SafeFileHandle abierta = Abrir(Rutas.Datos, acceso: 0, esCarpeta: true)
                                        ?? throw new IOException("No encuentro la carpeta de datos."))
        {
            // CarpetaDatos ya lo mira al abrir el programa; se vuelve a mirar justo antes de cambiar nada.
            if (File.GetAttributes(abierta).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("La carpeta de datos es un enlace a otro sitio.");
            carpeta = RutaReal(abierta);
        }

        // El registro se tiene abierto mientras se quita el anterior: si otro programa no deja cambiarle el nombre, se sabe
        // antes de borrar nada.
        using (SafeFileHandle? actual = Abrir(Rutas.ArchivoBitacora, Nativo.DELETE, esCarpeta: false))
        {
            if (actual is null) return false; // Otra copia del programa lo acaba de apartar: el nuevo aún no existe.
            Comprobar(actual, carpeta, Rutas.ArchivoBitacora);
            // Se mira otra vez cuánto ocupa, ya abierto: si otra copia lo acaba de apartar, este es el nuevo.
            if (RandomAccess.GetLength(actual) <= Tope) return false;

            using SafeFileHandle? anterior = Abrir(Rutas.ArchivoBitacoraAnterior, Nativo.DELETE, esCarpeta: false);
            if (anterior is not null)
            {
                Comprobar(anterior, carpeta, Rutas.ArchivoBitacoraAnterior);
                Borrar(anterior);
            }
        }

        // Sin sustituir nada: si ahora hubiera otra vez algo con ese nombre, falla y el registro se queda como está.
        File.Move(Rutas.ArchivoBitacora, Rutas.ArchivoBitacoraAnterior, overwrite: false);
        return true;
    }

    /// <summary>
    /// Abre sin seguir enlaces: si es un enlace, abre el propio enlace y no el sitio al que lleva. Deja que otros lo sigan
    /// leyendo, escribiendo o cambiando de nombre.
    /// </summary>
    /// <param name="esCarpeta">
    /// Sin esto, Windows no deja abrir una carpeta: así, lo que se abre como archivo nunca es una carpeta.
    /// </param>
    /// <returns>null si no existe.</returns>
    /// <exception cref="IOException">No se puede abrir; por ejemplo, porque otro programa lo tiene bloqueado.</exception>
    private static SafeFileHandle? Abrir(string ruta, uint acceso, bool esCarpeta)
    {
        string completa = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ruta));
        SafeFileHandle abierto = Nativo.CreateFileW(@"\\?\" + completa, acceso | Nativo.FILE_READ_ATTRIBUTES,
            Nativo.FILE_SHARE_READ | Nativo.FILE_SHARE_WRITE | Nativo.FILE_SHARE_DELETE, IntPtr.Zero, Nativo.OPEN_EXISTING,
            Nativo.FILE_FLAG_OPEN_REPARSE_POINT | (esCarpeta ? Nativo.FILE_FLAG_BACKUP_SEMANTICS : 0u), IntPtr.Zero);
        if (!abierto.IsInvalid) return abierto;

        int error = Marshal.GetLastPInvokeError();
        abierto.Dispose();
        if (error == NoExiste) return null;
        throw new IOException($"No se puede abrir {Path.GetFileName(completa)}: {new Win32Exception(error).Message}");
    }

    /// <summary>Que sea un archivo normal (ni un enlace ni una carpeta) y que esté justo en la carpeta de datos.</summary>
    /// <param name="carpeta">Lo que contesta <see cref="RutaReal"/> para la carpeta de datos.</param>
    /// <param name="ruta">Dónde debería estar: el nombre tiene que coincidir.</param>
    /// <exception cref="IOException">No lo es, así que no se toca.</exception>
    private static void Comprobar(SafeFileHandle abierto, string carpeta, string ruta)
    {
        string nombre = Path.GetFileName(ruta);
        if ((File.GetAttributes(abierto) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new IOException($"{nombre} es un enlace o una carpeta, no un archivo normal.");
        if (!RutaReal(abierto).Equals(carpeta + @"\" + nombre, StringComparison.OrdinalIgnoreCase))
            throw new IOException($"{nombre} no está de verdad en la carpeta de datos.");
    }

    /// <summary>Dónde está de verdad lo que se ha abierto, según Windows: sin enlaces ni nombres cortos.</summary>
    /// <exception cref="IOException">Windows no lo dice.</exception>
    private static string RutaReal(SafeFileHandle abierto)
    {
        char[] ruta = new char[32768]; // Lo más larga que puede ser una ruta en Windows.
        uint caracteres = Nativo.GetFinalPathNameByHandleW(abierto, ruta, (uint)ruta.Length, Nativo.VOLUME_NAME_NT);
        return caracteres > 0 && caracteres < ruta.Length
            ? new string(ruta, 0, (int)caracteres)
            : throw new IOException("Windows no dice dónde está de verdad.");
    }

    /// <summary>Borra justo lo que se ha abierto, aunque sea de solo lectura, como el borrado de la limpieza.</summary>
    /// <exception cref="IOException">Windows no lo deja borrar.</exception>
    private static void Borrar(SafeFileHandle abierto)
    {
        uint borrarYa = Nativo.BORRAR_YA;
        uint borrarAlCerrar = 1; // Para los discos que no entienden lo anterior, como los de formato FAT.
        if (!Nativo.SetFileInformationByHandle(abierto, Nativo.FileDispositionInfoEx, ref borrarYa, sizeof(uint))
            && !Nativo.SetFileInformationByHandle(abierto, Nativo.FileDispositionInfo, ref borrarAlCerrar, sizeof(byte)))
        {
            throw new IOException($"No se puede borrar {NombreDelAnterior}: {Marshal.GetLastPInvokeErrorMessage()}");
        }
    }
}
