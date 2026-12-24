using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <param name="EnUso">Archivos que no se han podido borrar, casi siempre porque un programa los está usando.</param>
internal sealed record ResumenLimpieza(int Archivos, long Bytes, int EnUso)
{
    public string Explicar() => $"{Archivos} archivos borrados, {Limpieza.Tamano(Bytes)} liberados" +
        (EnUso == 0 ? "" : $" ({EnUso} no se han podido borrar, casi siempre por estar en uso)");
}

/// <summary>
/// Borra archivos con tres frenos: solo si ellos y su carpeta tienen más de 24 horas (lo reciente puede ser de una
/// instalación a medias), nunca los que están en uso, y jamás sigue un enlace que lleve a otra carpeta.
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
    /// <param name="horas">Lo que tenga menos horas se deja. 0 = todo, para las cachés que se rehacen solas.</param>
    public static ResumenLimpieza Recorrer(string carpeta, bool borrar, int horas = 24)
    {
        var raiz = new DirectoryInfo(carpeta);
        if (!raiz.Exists || raiz.Attributes.HasFlag(FileAttributes.ReparsePoint)) return new ResumenLimpieza(0, 0, 0);
        string rutaReal;
        try
        {
            rutaReal = RutaReal(raiz.FullName);
        }
        catch (IOException)
        {
            return new ResumenLimpieza(0, 0, 0); // Si Windows no dice dónde está de verdad, no se toca.
        }
        var cuenta = new Cuenta { RutaReal = rutaReal, Limite = DateTime.UtcNow.AddHours(-horas), Borrar = borrar };
        RecorrerCarpeta(raiz, cuenta, esLaPrimera: true);
        return new ResumenLimpieza(cuenta.Archivos, cuenta.Bytes, cuenta.EnUso);
    }

    /// <summary>El tamaño en MB o, si es grande, en GB.</summary>
    public static string Tamano(long bytes)
    {
        double megas = bytes / 1048576.0;
        return megas >= 1024 ? $"{megas / 1024:N1} GB" : $"{megas:N0} MB";
    }

    private sealed class Cuenta
    {
        /// <summary>Dónde está de verdad la carpeta que se limpia, según Windows.</summary>
        public required string RutaReal { get; init; }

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
                    if (cuenta.Borrar && EsAntiguo(subcarpeta, cuenta.Limite) && EstaVacia(subcarpeta))
                        Borrar(subcarpeta.FullName, cuenta.RutaReal);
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
        if (cuenta.Borrar) Borrar(archivo.FullName, cuenta.RutaReal);
        cuenta.Archivos++;
        cuenta.Bytes += bytes;
    }

    /// <summary>
    /// Borra un archivo o una carpeta vacía, pero solo si está de verdad dentro de la que se limpia. Mirar el nombre no basta:
    /// otro programa podría cambiar a mitad una carpeta por un enlace, y el mismo nombre llevaría a Documentos o a Windows. Por
    /// eso primero se abre, luego se le pregunta a Windows dónde está lo que se ha abierto, y se borra justo eso.
    /// </summary>
    /// <param name="dentroDe">Lo que contesta <see cref="RutaReal(string)"/> para la carpeta que se limpia.</param>
    public static void Borrar(string ruta, string dentroDe)
    {
        using SafeFileHandle abierto = Abrir(ruta, Nativo.DELETE);
        if (!RutaReal(abierto).StartsWith(dentroDe + @"\", StringComparison.OrdinalIgnoreCase))
            throw new IOException("ya no está en la carpeta que se limpia");

        uint borrarYa = Nativo.BORRAR_YA;
        uint borrarAlCerrar = 1; // Para los discos que no entienden lo anterior, como los de formato FAT.
        if (!Nativo.SetFileInformationByHandle(abierto, Nativo.FileDispositionInfoEx, ref borrarYa, sizeof(uint))
            && !Nativo.SetFileInformationByHandle(abierto, Nativo.FileDispositionInfo, ref borrarAlCerrar, sizeof(byte)))
        {
            throw new IOException(Marshal.GetLastPInvokeErrorMessage());
        }
    }

    /// <summary>Dónde está de verdad esa carpeta, sin enlaces ni nombres cortos.</summary>
    /// <exception cref="IOException">No se puede abrir, o Windows no lo dice.</exception>
    public static string RutaReal(string carpeta)
    {
        using SafeFileHandle abierta = Abrir(carpeta, acceso: 0);
        return RutaReal(abierta);
    }

    private static string RutaReal(SafeFileHandle abierto)
    {
        char[] ruta = new char[32768]; // Lo más larga que puede ser una ruta en Windows.
        uint caracteres = Nativo.GetFinalPathNameByHandleW(abierto, ruta, (uint)ruta.Length, Nativo.VOLUME_NAME_NT);
        return caracteres > 0 && caracteres < ruta.Length
            ? new string(ruta, 0, (int)caracteres)
            : throw new IOException("Windows no dice dónde está de verdad");
    }

    /// <summary>Si es un enlace, abre el propio enlace y no el sitio al que lleva.</summary>
    private static SafeFileHandle Abrir(string ruta, uint acceso)
    {
        SafeFileHandle abierto = Nativo.CreateFileW(@"\\?\" + ruta, acceso | Nativo.FILE_READ_ATTRIBUTES,
            Nativo.FILE_SHARE_READ | Nativo.FILE_SHARE_WRITE | Nativo.FILE_SHARE_DELETE, IntPtr.Zero, Nativo.OPEN_EXISTING,
            Nativo.FILE_FLAG_BACKUP_SEMANTICS | Nativo.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        return abierto.IsInvalid ? throw new IOException(Marshal.GetLastPInvokeErrorMessage()) : abierto;
    }

    /// <summary>Para la vista previa: cuánto se podría borrar en esa carpeta. Lista vacía si no hay nada.</summary>
    public static List<string> Contar(string carpeta, int horas = 24)
    {
        ResumenLimpieza resumen = Recorrer(carpeta, borrar: false, horas);
        return resumen.Archivos == 0 ? [] : [$"{carpeta}: hasta {resumen.Archivos} archivos, {Tamano(resumen.Bytes)}"];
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
