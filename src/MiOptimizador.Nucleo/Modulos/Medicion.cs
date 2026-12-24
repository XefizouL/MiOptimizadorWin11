using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Cómo iba el equipo en un momento dado. No guarda qué programas había, solo cuántos.</summary>
public sealed class DatosMedicion
{
    public DateTime Fecha { get; set; }

    /// <summary>RAM que usa cada programa para él solo, toda sumada.</summary>
    public long MemoriaPrivada { get; set; }

    public int Procesos { get; set; }
    public int AppsAbiertas { get; set; }
    public long DiscoLibre { get; set; }

    /// <summary>Lo que tardó el último arranque que midió Windows, o null si no lo tiene apuntado.</summary>
    public int? ArranqueMs { get; set; }

    /// <summary>Cuándo fue ese arranque, para no comparar uno consigo mismo.</summary>
    public string? Arranque { get; set; }
}

/// <summary>Una fila de la comparación: un dato de antes y de ahora, ya pasado a la unidad con la que se enseña.</summary>
/// <param name="Nombre">Lo que se mide, tal como sale en la consola.</param>
/// <param name="Antes">El valor de antes, o null si no hay medida de antes.</param>
/// <param name="Ahora">El valor de ahora, o null si no hay nada nuevo con qué comparar (el mismo arranque).</param>
/// <param name="Formato">Cómo se escribe el número: N0 sin decimales, N1 con uno.</param>
/// <param name="Unidad">Lo que va detrás del número, con su espacio delante, como « MB». Vacío si no lleva.</param>
public sealed record FilaMedicion(string Nombre, double? Antes, double? Ahora, string Formato, string Unidad)
{
    /// <summary>Ahora menos antes, o null si falta alguno de los dos.</summary>
    public double? Diferencia => Ahora - Antes;
}

/// <summary>Las dos medidas, una al lado de la otra, con lo que hay que tener en cuenta al compararlas.</summary>
/// <param name="Antes">La medida guardada como «antes», o null si no hay.</param>
/// <param name="Ahora">La medida de ahora.</param>
/// <param name="Filas">RAM, procesos, disco libre y, si Windows lo tiene apuntado, el último arranque.</param>
/// <param name="HayArranque">true si Windows tiene apuntado cuánto tardó el último arranque.</param>
/// <param name="MismoArranque">true si no ha habido ningún arranque nuevo desde la medida de antes.</param>
/// <param name="AppsDistintas">true si antes había otro número de programas con ventana: la RAM y los procesos no se pueden comparar bien.</param>
public sealed record ComparacionMedicion(
    DatosMedicion? Antes,
    DatosMedicion Ahora,
    IReadOnlyList<FilaMedicion> Filas,
    bool HayArranque,
    bool MismoArranque,
    bool AppsDistintas);

/// <summary>Opción C: mide antes y después de aplicar los ajustes, para ver con números si han servido.</summary>
internal static class Medicion
{
    public static void Menu()
    {
        Consola.Titulo("MEDIR ANTES Y DESPUÉS");
        Consola.Parrafo("Para que la comparación sea justa, mide las dos veces igual: reinicia, espera unos cinco minutos y ten " +
            "abiertos los mismos programas. Si no, estarás midiendo los programas y no los ajustes.");
        Consola.Linea("  Midiendo...", ConsoleColor.DarkGray);
        DatosMedicion ahora = Medir();
        DatosMedicion? antes = Leer();
        Mostrar(antes, ahora);

        Consola.Linea();
        if (Motor.Simulacion || CarpetaDatos.Problema is not null)
        {
            Consola.Aviso(CarpetaDatos.Problema ?? "SIMULACIÓN: no se guarda la medida.");
            return;
        }
        string pregunta = antes is null
            ? "¿Guardo esta medida como «antes»?"
            : "¿Empiezo de nuevo y guardo la de ahora como «antes»?";
        if (!Consola.Confirmar(pregunta, sinNadie: false)) return;
        if (Guardar(ahora) is string error)
        {
            Consola.Error("No se ha podido guardar la medida: " + error);
            return;
        }
        Consola.Bien("Guardada. Aplica los ajustes, reinicia y vuelve a entrar en esta opción.");
    }

    /// <summary>Mide ahora mismo. Pregunta a wevtutil.exe por el último arranque, así que tarda un poco.</summary>
    public static DatosMedicion Medir()
    {
        DatosMedicion medida = Contar(Procesos.LeerTodos());
        medida.DiscoLibre = new DriveInfo(Rutas.DiscoWindows.ToString()).AvailableFreeSpace;

        // Windows apunta lo que tarda en arrancar en el evento 100. No lo hace siempre: entonces no hay dato.
        ResultadoProceso resultado = Ejecutor.Sistema("wevtutil.exe", "qe", "Microsoft-Windows-Diagnostics-Performance/Operational",
            "/q:*[System[(EventID=100)]]", "/c:1", "/rd:true", "/f:xml");
        if (int.TryParse(DatoDelEvento(resultado.Salida, "BootTime"), CultureInfo.InvariantCulture, out int milisegundos))
        {
            medida.ArranqueMs = milisegundos;
            medida.Arranque = DatoDelEvento(resultado.Salida, "BootStartTime");
        }
        return medida;
    }

    /// <summary>
    /// La parte de la medida que sale de los programas abiertos. No cuenta este mismo programa: la ventana usa bastante
    /// memoria, y entonces la medida dependería de si se mide con la ventana o con la consola.
    /// </summary>
    internal static DatosMedicion Contar(IEnumerable<ProcesoInfo> todos)
    {
        uint esteProceso = (uint)Environment.ProcessId;
        List<ProcesoInfo> procesos = todos.Where(p => p.Pid != esteProceso).ToList();
        return new DatosMedicion
        {
            Fecha = DateTime.Now,
            MemoriaPrivada = procesos.Sum(p => p.Bytes),
            Procesos = procesos.Count,
            AppsAbiertas = procesos.Count(p => p.TieneVentana && !p.EsDeWindows),
        };
    }

    private static string DatoDelEvento(string evento, string nombre) =>
        Regex.Match(evento, $"<Data Name=['\"]{nombre}['\"]>([^<]*)<").Groups[1].Value;

    /// <summary>La medida guardada como «antes», o null si no hay. Si no se puede leer, lo avisa y hace como si no hubiera.</summary>
    public static DatosMedicion? Leer()
    {
        (DatosMedicion? medida, string? error) = LeerConError();
        if (error is not null) Consola.Aviso("No se puede leer la medida de antes: " + error);
        return medida;
    }

    /// <summary>Como <see cref="Leer"/>, pero sin enseñar nada: si el archivo no se puede leer, devuelve el motivo.</summary>
    public static (DatosMedicion? Medida, string? Error) LeerConError()
    {
        if (CarpetaDatos.Problema is not null || !File.Exists(Rutas.ArchivoMedicion)) return (null, null);
        try
        {
            return (JsonSerializer.Deserialize<DatosMedicion>(File.ReadAllText(Rutas.ArchivoMedicion)), null);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return (null, e.Message);
        }
    }

    /// <summary>
    /// Guarda la medida como «antes». No mira si la simulación está puesta: eso lo decide quien llama.
    /// </summary>
    /// <returns>null si se ha guardado; si no, el motivo.</returns>
    public static string? Guardar(DatosMedicion medida)
    {
        // Primero se escribe aparte y luego se cambia el nombre: si se va la luz, nunca queda un archivo a medias.
        string provisional = Rutas.ArchivoMedicion + ".tmp";
        try
        {
            using (var archivo = new FileStream(provisional, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(archivo, medida, new JsonSerializerOptions { WriteIndented = true });
                archivo.Flush(flushToDisk: true);
            }
            File.Move(provisional, Rutas.ArchivoMedicion, overwrite: true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e.Message;
        }
    }

    /// <summary>Pone las dos medidas una al lado de la otra, sin enseñar nada. Es lo que enseña <see cref="Mostrar"/>.</summary>
    public static ComparacionMedicion Comparar(DatosMedicion? antes, DatosMedicion ahora)
    {
        bool mismoArranque = antes?.Arranque is string cuando && cuando == ahora.Arranque;
        var filas = new List<FilaMedicion>
        {
            new FilaMedicion("RAM de los programas", antes?.MemoriaPrivada / 1048576.0, ahora.MemoriaPrivada / 1048576.0, "N0", " MB"),
            new FilaMedicion("Procesos abiertos", antes?.Procesos, ahora.Procesos, "N0", ""),
            new FilaMedicion($"Libre en el disco {Rutas.DiscoWindows}:", antes?.DiscoLibre / 1073741824.0,
                ahora.DiscoLibre / 1073741824.0, "N1", " GB"),
        };
        if (ahora.ArranqueMs is int ms)
            filas.Add(new FilaMedicion("Último arranque", antes?.ArranqueMs / 1000.0, mismoArranque ? null : ms / 1000.0, "N1", " s"));

        return new ComparacionMedicion(antes, ahora, filas,
            HayArranque: ahora.ArranqueMs is not null,
            MismoArranque: mismoArranque,
            AppsDistintas: antes is not null && antes.AppsAbiertas != ahora.AppsAbiertas);
    }

    public static void Mostrar(DatosMedicion? antes, DatosMedicion ahora)
    {
        ComparacionMedicion comparacion = Comparar(antes, ahora);
        bool hayAntes = antes is not null;
        Consola.Seccion(antes is null ? "Ahora" : $"Antes ({antes.Fecha:yyyy-MM-dd HH:mm}) y ahora");
        Fila("", hayAntes, "Antes", "Ahora", "Diferencia");
        foreach (FilaMedicion fila in comparacion.Filas) Fila(fila, hayAntes);
        if (!comparacion.HayArranque)
            Consola.Parrafo("Windows no tiene apuntado cuánto tardó el último arranque.", 4, ConsoleColor.DarkGray);

        if (antes is null) return;
        Consola.Linea();
        if (comparacion.MismoArranque)
            Consola.Aviso("Windows no ha medido ningún arranque nuevo desde entonces. Reinicia y espera cinco minutos.");
        if (comparacion.AppsDistintas)
        {
            Consola.Aviso($"Antes había {antes.AppsAbiertas} programas con ventana y ahora hay {ahora.AppsAbiertas}: la RAM y los " +
                "procesos no se pueden comparar bien.");
        }
        Consola.Parrafo("Un arranque puede variar varios segundos de un día a otro sin que haya cambiado nada. Y tener RAM ocupada no " +
            "es malo si el equipo va bien.", 2, ConsoleColor.DarkGray);
    }

    private static void Fila(FilaMedicion fila, bool hayAntes)
    {
        Fila(fila.Nombre, hayAntes, Escribir(fila.Antes), Escribir(fila.Ahora),
            (fila.Ahora > fila.Antes ? "+" : "") + Escribir(fila.Diferencia));

        string Escribir(double? valor) => valor is double numero ? numero.ToString(fila.Formato) + fila.Unidad : "—";
    }

    private static void Fila(string nombre, bool hayAntes, string antes, string ahora, string diferencia) =>
        Consola.Linea(hayAntes ? $"    {nombre,-24}{antes,14}{ahora,14}{diferencia,14}" : $"    {nombre,-24}{ahora,14}");
}
