namespace MiOptimizadorWin11.Nucleo;

/// <summary>Carpetas y archivos que usa el programa.</summary>
internal static class Rutas
{
    public static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static readonly string System32 = Environment.GetFolderPath(Environment.SpecialFolder.System);

    /// <summary>
    /// C:\ProgramData\MiOptimizadorWin11. El respaldo se guarda aquí y no junto al .exe, para poder revertir aunque se
    /// mueva o se borre la carpeta donde se extrajo el .zip. Solo las pruebas automáticas cambian esta ruta.
    /// </summary>
    public static string Datos { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MiOptimizadorWin11");

    public static string ArchivoRespaldo => Path.Combine(Datos, "backup_original.json");
    public static string ArchivoBitacora => Path.Combine(Datos, "optimizador_log.txt");

    /// <summary>
    /// El registro de actividad de antes: optimizador_log.txt pasa a llamarse así cuando pasa del tope (Bitacora.Tope).
    /// Solo hay uno: el siguiente lo sustituye.
    /// </summary>
    public static string ArchivoBitacoraAnterior => Path.Combine(Datos, "optimizador_log.anterior.txt");

    public static string ArchivoMedicion => Path.Combine(Datos, "medicion_antes.json");

    /// <summary>El tema y las preguntas de la auditoría. Independiente del respaldo: «Revertir todo» no lo toca.</summary>
    public static string ArchivoPreferencias => Path.Combine(Datos, "preferencias.json");

    /// <summary>
    /// Letra del disco donde está instalado Windows, la de %SystemDrive% (casi siempre C). Sale de la carpeta de Windows
    /// que da el propio sistema, no de la variable, que la puede cambiar quien abre el programa. Solo las pruebas
    /// automáticas la cambian, para comprobar que ningún texto da por hecho que es la C.
    /// </summary>
    public static char DiscoWindows { get; set; } = LetraDe(Windows);

    /// <summary>La letra del disco de una carpeta, en mayúscula. Si Windows no da la carpeta, la C.</summary>
    internal static char LetraDe(string carpeta) => carpeta.Length > 0 ? char.ToUpperInvariant(carpeta[0]) : 'C';
}
