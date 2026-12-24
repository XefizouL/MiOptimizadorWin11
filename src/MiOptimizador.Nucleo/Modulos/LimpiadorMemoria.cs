using System.Globalization;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Lo que ha pasado al vaciar una lista de la memoria.</summary>
/// <param name="Orden">Lo que se ha pedido.</param>
/// <param name="Hecho">true solo si Windows lo ha hecho de verdad. En simulación, o si ha fallado, false.</param>
/// <param name="Antes">
/// Cómo estaba la memoria justo antes, o null si no se ha leído (en simulación o si Windows no lo ha dicho).
/// </param>
/// <param name="Despues">Cómo ha quedado, o null si no se ha hecho o no se ha podido leer.</param>
/// <param name="Mensaje">Qué ha pasado, en una frase para la persona.</param>
internal sealed record ResultadoMemoria(OrdenMemoria Orden, bool Hecho, EstadoMemoria? Antes, EstadoMemoria? Despues,
    string Mensaje);

/// <summary>
/// Vacía una lista de la memoria RAM una sola vez, cuando la persona lo pide. No cambia ningún ajuste, así que no hay nada
/// que guardar en el respaldo ni que deshacer. No se repite solo: no hay temporizadores ni nada que se quede vigilando.
/// </summary>
internal static class LimpiadorMemoria
{
    /// <summary>Aviso sincero para enseñar junto a los botones.</summary>
    public const string Aviso = "La memoria en espera no es memoria perdida: es una caché que Windows usa para abrir más " +
        "rápido los programas y archivos que has usado hace poco, y la suelta sola en cuanto algo necesita RAM. Vaciarla no " +
        "acelera el equipo y se vuelve a llenar sola. Úsalo solo si notas el equipo cargado o para hacer pruebas.";

    /// <summary>Como en España: punto para los miles («3.210»).</summary>
    private static readonly NumberFormatInfo Numeros = FormatoEspanol();

    /// <summary>Por dónde se lee y se vacía la memoria. Las pruebas automáticas ponen aquí unas listas de mentira.</summary>
    public static IListasDeMemoria Listas { get; set; } = new ListasDeMemoriaDeWindows();

    /// <summary>Cómo está repartida la memoria ahora mismo. Solo lee, así que se puede llamar cada pocos segundos.</summary>
    /// <exception cref="ErrorDeMemoria">Windows no lo ha dicho. Es la única excepción que puede salir de aquí.</exception>
    public static EstadoMemoria Leer()
    {
        try
        {
            return Listas.Leer();
        }
        catch (Exception e) when (e is not ErrorDeMemoria)
        {
            throw new ErrorDeMemoria("No se ha podido leer cómo está la memoria: " + e.Message, 0);
        }
    }

    /// <summary>
    /// Vacía esa lista una vez y cuenta cuánto ha cambiado. Nunca lanza excepciones: si algo falla, Hecho es false y el
    /// mensaje lo explica. Deja una línea en el registro de actividad. En simulación no toca nada. Puede tardar unos
    /// segundos: desde la ventana, mejor llamarlo fuera de su hilo (Task.Run).
    /// </summary>
    public static ResultadoMemoria Ejecutar(OrdenMemoria orden)
    {
        try
        {
            return Intentar(orden);
        }
        catch (Exception e)
        {
            // Nada de lo que pase aquí debe cerrar el programa.
            Anotar($"FALLO  Memoria ({(int)orden}): {e.Message}");
            return new ResultadoMemoria(orden, false, null, null, "No se ha podido hacer: " + e.Message);
        }
    }

    /// <summary>Para el botón: lo que hace, en pocas palabras.</summary>
    public static string Titulo(OrdenMemoria orden) => orden switch
    {
        OrdenMemoria.VaciarEnEsperaBaja => "Suave: vaciar la memoria en espera menos importante",
        OrdenMemoria.VaciarEnEspera => "Vaciar toda la memoria en espera",
        OrdenMemoria.VolcarModificada => "Guardar en el disco la memoria modificada",
        OrdenMemoria.VaciarWorkingSets => "Vaciar la memoria de todos los programas",
        _ => throw new ArgumentOutOfRangeException(nameof(orden), orden, "Esa orden no existe."),
    };

    /// <summary>Qué hace y qué se pierde, con palabras sencillas.</summary>
    public static string Explicacion(OrdenMemoria orden) => orden switch
    {
        OrdenMemoria.VaciarEnEsperaBaja => "Quita solo la parte de la memoria en espera que Windows considera menos " +
            "importante, la que soltaría primero si hiciera falta. Es lo que menos molesta, pero suele liberar poco.",
        OrdenMemoria.VaciarEnEspera => "Borra toda la memoria en espera: la caché donde Windows guarda lo que has usado " +
            "hace poco para abrirlo más rápido. Lo próximo que abras irá más lento hasta que se vuelva a llenar, y se " +
            "vuelve a llenar sola.",
        OrdenMemoria.VolcarModificada => "Escribe en el disco los datos que los programas han cambiado y que Windows aún " +
            "no había guardado. No deja memoria libre: esos datos pasan a la memoria en espera, que Windows puede " +
            "reutilizar cuando le haga falta.",
        OrdenMemoria.VaciarWorkingSets => "Obliga a todos los programas a soltar la memoria que están usando. Cuando la " +
            "vuelvan a necesitar, Windows tendrá que traerla otra vez (a veces desde el disco) y el equipo puede ir a " +
            "tirones durante un rato.",
        _ => throw new ArgumentOutOfRangeException(nameof(orden), orden, "Esa orden no existe."),
    };

    /// <summary>
    /// true solo para la que quita la memoria a todos los programas: puede dar tirones, así que se pregunta antes.
    /// </summary>
    public static bool PideConfirmacion(OrdenMemoria orden) => orden == OrdenMemoria.VaciarWorkingSets;

    /// <summary>
    /// Siempre en MB (nunca en GB), redondeado y con punto para los miles, como en España: «3.210 MB». Para «Comprimida»,
    /// mira antes si vale -1 (no se sabe).
    /// </summary>
    public static string Mb(long bytes) => EnMb(Megas(bytes));

    private static ResultadoMemoria Intentar(OrdenMemoria orden)
    {
        if (!Enum.IsDefined(orden))
        {
            Anotar($"FALLO  Memoria: la orden {(int)orden} no existe.");
            return new ResultadoMemoria(orden, false, null, null,
                $"Esa orden ({(int)orden}) no existe: no se ha tocado la memoria.");
        }

        string titulo = Titulo(orden);
        if (Motor.Simulacion)
        {
            Anotar($"SIMULADO  {titulo}: no se ha tocado la memoria.");
            return new ResultadoMemoria(orden, false, null, null,
                $"SIMULACIÓN: se habría hecho «{titulo}», pero no se ha tocado la memoria.");
        }

        IListasDeMemoria listas = Listas;
        string? sinMedir = null;
        EstadoMemoria? antes = LeerSinFallar(listas, ref sinMedir);
        try
        {
            listas.Ejecutar(orden);
        }
        catch (Exception e)
        {
            Anotar($"FALLO  {titulo}: {e.Message}");
            return new ResultadoMemoria(orden, false, antes, null, ExplicarFallo(e));
        }

        EstadoMemoria? despues = LeerSinFallar(listas, ref sinMedir);
        if (antes is null || despues is null)
        {
            Anotar($"HECHO  {titulo}, sin medir: {sinMedir}");
            return new ResultadoMemoria(orden, true, antes, despues, "Hecho, pero no se ha podido medir cuánto ha cambiado.");
        }

        string mensaje = Comparar(orden, antes, despues);
        Anotar($"HECHO  {titulo}: {mensaje}");
        return new ResultadoMemoria(orden, true, antes, despues, mensaje);
    }

    /// <returns>null si no se ha podido leer. El primer motivo queda en <paramref name="fallo"/>.</returns>
    private static EstadoMemoria? LeerSinFallar(IListasDeMemoria listas, ref string? fallo)
    {
        try
        {
            return listas.Leer();
        }
        catch (Exception e)
        {
            fallo ??= e.Message;
            return null;
        }
    }

    private static string ExplicarFallo(Exception e) => e is ErrorDeMemoria { Estado: NativoMemoria.STATUS_PRIVILEGE_NOT_HELD }
        ? "Windows no lo ha permitido: para vaciar la memoria hace falta permiso de administrador. Si ya has abierto el " +
          "programa como administrador, es que una norma de seguridad de este equipo no lo deja hacer."
        : "No se ha podido hacer: " + e.Message;

    /// <summary>Mira la lista que toca cada orden: «En espera: 3.210 MB → 410 MB (se han liberado 2.800 MB).»</summary>
    private static string Comparar(OrdenMemoria orden, EstadoMemoria antes, EstadoMemoria despues) => orden switch
    {
        OrdenMemoria.VaciarEnEsperaBaja => Contar("En espera de baja prioridad", antes.EnEsperaBaja, despues.EnEsperaBaja,
            mb => $"se han liberado {mb}"),
        OrdenMemoria.VaciarEnEspera => Contar("En espera", antes.EnEspera, despues.EnEspera, mb => $"se han liberado {mb}"),
        OrdenMemoria.VolcarModificada => Contar("Modificada", antes.Modificada, despues.Modificada,
            mb => $"se han guardado en el disco {mb}; siguen en la memoria, ahora «en espera»"),
        _ => Contar("En uso", antes.EnUso, despues.EnUso,
            mb => $"los programas han soltado {mb} y los recuperarán cuando los necesiten"),
    };

    /// <summary>Las cuentas se hacen con los MB ya redondeados, para que lo que se lee cuadre: 3.210 − 410 = 2.800.</summary>
    /// <param name="bajada">La frase para cuando ha bajado, con los MB que ha bajado.</param>
    private static string Contar(string nombre, long bytesAntes, long bytesDespues, Func<string, string> bajada)
    {
        long antes = Megas(bytesAntes);
        long despues = Megas(bytesDespues);
        string que = antes == 0 ? "estaba vacía" : despues < antes ? bajada(EnMb(antes - despues)) : "no ha bajado";
        return $"{nombre}: {EnMb(antes)} → {EnMb(despues)} ({que}).";
    }

    private static long Megas(long bytes) => (long)Math.Round(bytes / 1048576.0, MidpointRounding.AwayFromZero);

    private static string EnMb(long megas) => megas.ToString("N0", Numeros) + " MB";

    private static NumberFormatInfo FormatoEspanol()
    {
        try
        {
            return CultureInfo.GetCultureInfo("es-ES").NumberFormat;
        }
        catch (CultureNotFoundException)
        {
            // Sin los datos de idiomas (modo invariante de .NET): los mismos separadores, puestos a mano.
            var formato = (NumberFormatInfo)NumberFormatInfo.InvariantInfo.Clone();
            formato.NumberGroupSeparator = ".";
            formato.NumberDecimalSeparator = ",";
            return NumberFormatInfo.ReadOnly(formato);
        }
    }

    /// <summary>El registro de actividad es una ayuda: si falla, el resultado se devuelve igual.</summary>
    private static void Anotar(string linea)
    {
        try
        {
            Bitacora.Escribir(linea);
        }
        catch (Exception)
        {
            // Bitacora ya se calla los fallos del disco; esto es por si acaso, para no romper «nunca lanza excepciones».
        }
    }
}
