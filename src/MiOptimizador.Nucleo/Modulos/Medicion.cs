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
        Guardar(ahora);
        Consola.Bien("Guardada. Aplica los ajustes, reinicia y vuelve a entrar en esta opción.");
    }

    public static DatosMedicion Medir()
    {
        List<ProcesoInfo> procesos = Procesos.LeerTodos();
        var medida = new DatosMedicion
        {
            Fecha = DateTime.Now,
            MemoriaPrivada = procesos.Sum(p => p.Bytes),
            Procesos = procesos.Count,
            AppsAbiertas = procesos.Count(p => p.TieneVentana && !p.EsDeWindows),
            DiscoLibre = new DriveInfo(Rutas.DiscoWindows.ToString()).AvailableFreeSpace,
        };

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

    private static string DatoDelEvento(string evento, string nombre) =>
        Regex.Match(evento, $"<Data Name=['\"]{nombre}['\"]>([^<]*)<").Groups[1].Value;

    public static DatosMedicion? Leer()
    {
        if (CarpetaDatos.Problema is not null || !File.Exists(Rutas.ArchivoMedicion)) return null;
        try
        {
            return JsonSerializer.Deserialize<DatosMedicion>(File.ReadAllText(Rutas.ArchivoMedicion));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            Consola.Aviso("No se puede leer la medida de antes: " + e.Message);
            return null;
        }
    }

    public static void Guardar(DatosMedicion medida) =>
        File.WriteAllText(Rutas.ArchivoMedicion, JsonSerializer.Serialize(medida, new JsonSerializerOptions { WriteIndented = true }));

    public static void Mostrar(DatosMedicion? antes, DatosMedicion ahora)
    {
        bool hayAntes = antes is not null;
        Consola.Seccion(antes is null ? "Ahora" : $"Antes ({antes.Fecha:yyyy-MM-dd HH:mm}) y ahora");
        Fila("", hayAntes, "Antes", "Ahora", "Diferencia");
        Fila("RAM de los programas", hayAntes, antes?.MemoriaPrivada / 1048576.0, ahora.MemoriaPrivada / 1048576.0, "N0", " MB");
        Fila("Procesos abiertos", hayAntes, antes?.Procesos, ahora.Procesos, "N0", "");
        Fila($"Libre en el disco {Rutas.DiscoWindows}:", hayAntes, antes?.DiscoLibre / 1073741824.0, ahora.DiscoLibre / 1073741824.0, "N1", " GB");

        bool mismoArranque = antes?.Arranque is string cuando && cuando == ahora.Arranque;
        if (ahora.ArranqueMs is int ms)
            Fila("Último arranque", hayAntes, antes?.ArranqueMs / 1000.0, mismoArranque ? null : ms / 1000.0, "N1", " s");
        else
            Consola.Parrafo("Windows no tiene apuntado cuánto tardó el último arranque.", 4, ConsoleColor.DarkGray);

        if (antes is null) return;
        Consola.Linea();
        if (mismoArranque)
            Consola.Aviso("Windows no ha medido ningún arranque nuevo desde entonces. Reinicia y espera cinco minutos.");
        if (antes.AppsAbiertas != ahora.AppsAbiertas)
        {
            Consola.Aviso($"Antes había {antes.AppsAbiertas} programas con ventana y ahora hay {ahora.AppsAbiertas}: la RAM y los " +
                "procesos no se pueden comparar bien.");
        }
        Consola.Parrafo("Un arranque puede variar varios segundos de un día a otro sin que haya cambiado nada. Y tener RAM ocupada no " +
            "es malo si el equipo va bien.", 2, ConsoleColor.DarkGray);
    }

    private static void Fila(string nombre, bool hayAntes, double? antes, double? ahora, string formato, string unidad)
    {
        Fila(nombre, hayAntes, Escribir(antes), Escribir(ahora), (ahora > antes ? "+" : "") + Escribir(ahora - antes));

        string Escribir(double? valor) => valor is double numero ? numero.ToString(formato) + unidad : "—";
    }

    private static void Fila(string nombre, bool hayAntes, string antes, string ahora, string diferencia) =>
        Consola.Linea(hayAntes ? $"    {nombre,-24}{antes,14}{ahora,14}{diferencia,14}" : $"    {nombre,-24}{ahora,14}");
}
