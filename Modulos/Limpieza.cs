using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <param name="EnUso">Archivos que no se han podido borrar, casi siempre porque un programa los está usando.</param>
internal sealed record ResumenLimpieza(int Archivos, long Bytes, int EnUso);

/// <summary>
/// Borra archivos temporales con tres frenos: solo si ellos y su carpeta tienen más de 24 horas (lo reciente puede ser
/// de una instalación a medias), nunca los que están en uso, y jamás sigue un enlace que lleve a otra carpeta.
/// </summary>
internal static class Limpieza
{
    private static readonly EnumerationOptions VerTodo = new()
    {
        AttributesToSkip = 0, // también los ocultos
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
    };

    /// <summary>%TEMP% de la persona y C:\Windows\Temp, si son de verdad carpetas temporales.</summary>
    public static List<string> Carpetas()
    {
        string personal = Sesion.Actual.EsLaMismaCuenta
            ? Path.GetTempPath()
            : Path.Combine(Sesion.Actual.Perfil, @"AppData\Local\Temp");
        var carpetas = new List<string> { personal, Path.Combine(Rutas.Windows, "Temp") };
        return carpetas
            .Select(ruta => Path.TrimEndingDirectorySeparator(ruta))
            .Where(EsCarpetaTemporal)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <param name="borrar">false = solo contar, para la vista previa.</param>
    public static ResumenLimpieza Recorrer(string carpeta, bool borrar)
    {
        var cuenta = new Cuenta { Limite = DateTime.UtcNow.AddHours(-24), Borrar = borrar };
        RecorrerCarpeta(new DirectoryInfo(carpeta), cuenta, esLaPrimera: true);
        return new ResumenLimpieza(cuenta.Archivos, cuenta.Bytes, cuenta.EnUso);
    }

    private sealed class Cuenta
    {
        public required DateTime Limite { get; init; }
        public required bool Borrar { get; init; }
        public int Archivos { get; set; }
        public long Bytes { get; set; }
        public int EnUso { get; set; }
    }

    private static void RecorrerCarpeta(DirectoryInfo carpeta, Cuenta cuenta, bool esLaPrimera)
    {
        List<FileSystemInfo> elementos;
        try
        {
            elementos = carpeta.EnumerateFileSystemInfos("*", VerTodo).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (FileSystemInfo elemento in elementos)
        {
            try
            {
                // Un enlace podría llevar a Documentos o a Windows: ni se sigue ni se toca.
                // Se mira otra vez justo ahora, por si ha cambiado mientras se borraba lo anterior.
                elemento.Refresh();
                if (elemento.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;

                if (elemento is DirectoryInfo subcarpeta)
                {
                    // Aquí guardan sus piezas algunos programas hechos con .NET.
                    if (esLaPrimera && subcarpeta.Name.Equals(".net", StringComparison.OrdinalIgnoreCase)) continue;
                    // Algunos instaladores ponen fechas antiguas a lo que acaban de descomprimir, pero la carpeta es nueva.
                    if (subcarpeta.CreationTimeUtc >= cuenta.Limite) continue;
                    RecorrerCarpeta(subcarpeta, cuenta, esLaPrimera: false);
                    if (cuenta.Borrar && EsAntiguo(subcarpeta, cuenta.Limite) && EstaVacia(subcarpeta)) subcarpeta.Delete();
                }
                else if (elemento is FileInfo archivo && EsAntiguo(archivo, cuenta.Limite))
                {
                    BorrarArchivo(archivo, cuenta);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                cuenta.EnUso++;
            }
        }
    }

    private static void BorrarArchivo(FileInfo archivo, Cuenta cuenta)
    {
        long bytes = archivo.Length;
        if (cuenta.Borrar)
        {
            if (archivo.IsReadOnly) archivo.IsReadOnly = false;
            archivo.Delete();
        }
        cuenta.Archivos++;
        cuenta.Bytes += bytes;
    }

    private static bool EsAntiguo(FileSystemInfo elemento, DateTime limite) =>
        elemento.CreationTimeUtc < limite && elemento.LastWriteTimeUtc < limite;

    private static bool EstaVacia(DirectoryInfo carpeta) => !carpeta.EnumerateFileSystemInfos("*", VerTodo).Any();

    /// <summary>Si alguien ha cambiado %TEMP% a una carpeta cualquiera, no se borra nada en ella.</summary>
    private static bool EsCarpetaTemporal(string ruta)
    {
        var carpeta = new DirectoryInfo(ruta);
        return carpeta.Exists
            && !carpeta.Attributes.HasFlag(FileAttributes.ReparsePoint)
            && (carpeta.Name.Equals("Temp", StringComparison.OrdinalIgnoreCase)
                || carpeta.Name.Equals("Tmp", StringComparison.OrdinalIgnoreCase));
    }
}
