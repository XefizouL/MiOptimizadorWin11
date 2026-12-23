using System.Globalization;
using System.Reflection;
using System.Security;
using System.Text.RegularExpressions;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>Las cinco limpiezas de la página Limpieza.</summary>
internal enum LimpiarTipo
{
    Temporales,
    WindowsUpdate,
    Distribucion,
    Sombreadores,
    Componentes,
}

/// <summary>Lo que se ha visto al medir una limpieza.</summary>
/// <param name="Detalle">Las mismas líneas que la vista previa, con los tamaños. Vacía si no hay nada que limpiar.</param>
/// <param name="Bytes">Lo que se podría liberar, o null si no se sabe.</param>
/// <param name="Problema">Por qué no se ha podido medir, o null si se ha podido.</param>
internal sealed record LimpiarMedida(IReadOnlyList<string> Detalle, long? Bytes, string? Problema);

/// <summary>
/// El puente entre la página Limpieza y las limpiezas del motor (las mismas de la consola). Medir y crear las limpiezas lee
/// Windows: se llama siempre en el hilo del motor, dentro de <c>MotorUi.EnColaAsync</c>.
/// </summary>
internal static class LimpiarAcciones
{
    // Los títulos exactos de las limpiezas del motor (Modulo6Almacenamiento y LimpiezaProfunda).
    private const string TituloTemporales = "Borrar archivos temporales";
    private const string TituloWindowsUpdate = "Borrar las descargas de Windows Update";
    private const string TituloDistribucion = "Vaciar la caché de Optimización de distribución";
    private const string TituloSombreadores = "Vaciar la caché de sombreadores de DirectX";
    private const string TituloComponentes = "Borrar versiones antiguas de las piezas de Windows (DISM)";

    private const double Mega = 1024d * 1024;
    private const double Giga = 1024d * 1024 * 1024;

    /// <summary>El tamaño al final de una línea del motor, como «…: hasta 120 archivos, 459 MB».</summary>
    private static readonly Regex TamanoAlFinal =
        new(@"(?<numero>\d[^\p{L}]*?)\s*(?<unidad>MB|GB)\s*$", RegexOptions.CultureInvariant);

    /// <summary>El orden de la consola: primero los temporales y después la limpieza profunda.</summary>
    private static readonly LimpiarTipo[] Orden =
    [
        LimpiarTipo.Temporales,
        LimpiarTipo.WindowsUpdate,
        LimpiarTipo.Distribucion,
        LimpiarTipo.Sombreadores,
        LimpiarTipo.Componentes,
    ];

    /// <summary>
    /// En el hilo del motor: mira lo que borraría una limpieza, sin borrar nada (lo mismo que la vista previa). Nunca
    /// termina con error: si algo falla, lo cuenta en <see cref="LimpiarMedida.Problema"/>.
    /// </summary>
    /// <param name="equipo">Hace falta para los temporales; las demás no lo usan.</param>
    internal static LimpiarMedida Medir(LimpiarTipo tipo, Equipo? equipo)
    {
        try
        {
            List<string> lineas = CrearAccion(tipo, equipo).Preparar()
                .Where(linea => !string.IsNullOrWhiteSpace(linea))
                .Select(linea => linea.Trim())
                .ToList();
            // DISM cuenta sus tamaños a su manera (y solo se libera una parte): no se suman.
            long? bytes = tipo == LimpiarTipo.Componentes ? null : SumarBytes(lineas);
            return new LimpiarMedida(lineas, bytes, null);
        }
        catch (Exception error)
        {
            string motivo = Explicar(error);
            Bitacora.Escribir($"Limpieza: no se ha podido medir «{tipo}»: {motivo}");
            return new LimpiarMedida([], null, motivo);
        }
    }

    /// <summary>
    /// En el hilo del motor: las limpiezas marcadas, recién creadas y en el orden de la consola. Se crean de nuevo para cada
    /// operación porque algunas recuerdan lo que vieron al prepararse.
    /// </summary>
    /// <param name="analisisDeComponentes">
    /// Lo que vio DISM al pulsar «Analizar». La operación lo reutiliza en vez de pasar otra vez varios minutos mirando.
    /// </param>
    internal static List<Accion> Crear(IReadOnlyCollection<LimpiarTipo> elegidas, Equipo equipo,
        IReadOnlyList<string>? analisisDeComponentes)
    {
        var acciones = new List<Accion>();
        foreach (LimpiarTipo tipo in Orden)
        {
            if (!elegidas.Contains(tipo)) continue;
            Accion accion = CrearAccion(tipo, equipo);
            if (tipo == LimpiarTipo.Componentes && analisisDeComponentes is { Count: > 0 })
            {
                accion = ConAnalisisHecho(accion, analisisDeComponentes);
            }
            acciones.Add(accion);
        }
        return acciones;
    }

    /// <summary>El tamaño como lo escribe el motor: en MB o, si es grande, en GB.</summary>
    internal static string Tamano(long bytes)
    {
        double megas = bytes / Mega;
        return megas >= 1024 ? $"{megas / 1024:N1} GB" : $"{megas:N0} MB";
    }

    /// <summary>El motivo de un fallo en una frase, sin los envoltorios de .NET, con mayúscula al principio y punto al final.</summary>
    internal static string Explicar(Exception error)
    {
        Exception real = error;
        while ((real is TypeInitializationException or TargetInvocationException or AggregateException)
            && real.InnerException is not null)
        {
            real = real.InnerException;
        }

        string texto = real is UnauthorizedAccessException or SecurityException
            ? "Windows no deja leerlo"
            : real.Message.Trim();
        if (texto.Length == 0) return "Error desconocido.";
        texto = char.ToUpper(texto[0], CultureInfo.CurrentCulture) + texto[1..];
        return texto.EndsWith('.') || texto.EndsWith('?') || texto.EndsWith('!') ? texto : texto + ".";
    }

    /// <summary>La limpieza del motor con ese título. Si un día cambia el título, se dice claramente en vez de fallar raro.</summary>
    private static Accion CrearAccion(LimpiarTipo tipo, Equipo? equipo) => tipo switch
    {
        LimpiarTipo.Temporales => Buscar(
            Modulo6Almacenamiento.Limpiezas(equipo ?? throw new InvalidOperationException("No se han podido leer los datos del equipo")),
            TituloTemporales),
        LimpiarTipo.WindowsUpdate => Buscar(LimpiezaProfunda.Acciones(conComponentes: false), TituloWindowsUpdate),
        LimpiarTipo.Distribucion => Buscar(LimpiezaProfunda.Acciones(conComponentes: false), TituloDistribucion),
        LimpiarTipo.Sombreadores => Buscar(LimpiezaProfunda.Acciones(conComponentes: false), TituloSombreadores),
        LimpiarTipo.Componentes => Buscar(LimpiezaProfunda.Acciones(conComponentes: true), TituloComponentes),
        _ => throw new ArgumentOutOfRangeException(nameof(tipo)),
    };

    private static Accion Buscar(List<Accion> acciones, string titulo) =>
        acciones.Find(accion => string.Equals(accion.Titulo, titulo, StringComparison.Ordinal))
        ?? throw new InvalidOperationException($"Esta versión del programa no encuentra «{titulo}»");

    /// <summary>
    /// La misma limpieza de DISM, pero su vista previa repite lo ya analizado. Limpiar no depende de ese análisis: DISM
    /// decide por su cuenta qué puede borrar.
    /// </summary>
    private static Accion ConAnalisisHecho(Accion original, IReadOnlyList<string> analisis)
    {
        var copia = new List<string>(analisis);
        return new Accion
        {
            Titulo = original.Titulo,
            Pregunta = original.Pregunta,
            SinVueltaAtras = original.SinVueltaAtras,
            Preparar = () => new List<string>(copia),
            Ejecutar = original.Ejecutar,
        };
    }

    /// <summary>
    /// Suma los tamaños del final de cada línea. El motor los escribe en este mismo hilo, con el mismo formato de números
    /// que se usa aquí para leerlos. null si alguna línea no se entiende: entonces solo se enseñan las líneas.
    /// </summary>
    private static long? SumarBytes(IReadOnlyList<string> lineas)
    {
        long total = 0;
        foreach (string linea in lineas)
        {
            Match encontrado = TamanoAlFinal.Match(linea);
            if (!encontrado.Success) return null;
            string numero = encontrado.Groups["numero"].Value.Trim();
            if (!double.TryParse(numero, NumberStyles.Number, CultureInfo.CurrentCulture, out double valor) || valor < 0)
            {
                return null;
            }
            double factor = encontrado.Groups["unidad"].Value == "GB" ? Giga : Mega;
            total += (long)Math.Round(valor * factor);
        }
        return total;
    }
}
