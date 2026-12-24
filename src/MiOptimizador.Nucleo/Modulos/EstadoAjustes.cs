using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Cómo está un ajuste en este equipo, de un vistazo. Es público para que la ventana pueda enseñarlo tal cual. La página
/// «Ajustes» de la ventana y --estado lo calculan igual y lo llaman igual (<see cref="EstadoAjustes.Nombre"/>).
/// </summary>
public enum EstadoAjuste
{
    /// <summary>Todo lo que existe en este equipo ya está como lo deja el ajuste. En --estado, «[ya aplicado]».</summary>
    YaAplicado,

    /// <summary>No hay nada puesto. En --estado, «[pendiente]».</summary>
    Pendiente,

    /// <summary>Una parte está puesta y otra no. En --estado, «[a medias]».</summary>
    AMedias,

    /// <summary>
    /// Windows no deja que otros programas lo cambien: se sabe de antemano o falló la última vez. En --estado,
    /// «[protegido por Windows]», con el motivo debajo.
    /// </summary>
    ProtegidoPorWindows,

    /// <summary>
    /// No conviene o no sirve en este equipo, por lo que dice el propio ajuste. En --estado, «[no se ofrece aquí]», con el
    /// motivo debajo.
    /// </summary>
    NoSeOfrece,

    /// <summary>Este equipo no tiene nada de lo que cambia el ajuste. En --estado, «[no disponible aquí]».</summary>
    NoDisponibleAqui,

    /// <summary>No se ha podido leer ninguno de sus cambios. En --estado, «[no se ha podido leer]».</summary>
    NoSeSabe,
}

/// <summary>Cómo está ahora uno de los cambios técnicos de un ajuste. Se lee una sola vez y sin cambiar nada.</summary>
/// <param name="Leido">false si no se pudo leer cómo está. Entonces Error dice por qué.</param>
/// <param name="Existe">true si este equipo tiene lo que se cambia (un servicio, una tarea, una función...).</param>
/// <param name="Puesto">true si existe y ya está como lo deja el ajuste.</param>
/// <param name="Ahora">Cómo está ahora, en texto, por ejemplo «20 (0x14)» o «(no existe)». null si no existe.</param>
/// <param name="Quedara">Cómo quedará al aplicarlo. null si no existe.</param>
/// <param name="Objetivo">Lo que deja puesto, en un texto corto y fijo (Cambio.Objetivo).</param>
/// <param name="Proteccion">Por qué Windows no deja cambiarlo, o null si lo deja o no se sabe.</param>
/// <param name="Guardada">Lo que el respaldo tiene apuntado de esto, o null si no hay nada.</param>
/// <param name="Error">Qué falló al leerlo, o null si se leyó bien.</param>
internal sealed record EstadoDeCambio(
    Cambio Cambio,
    string Id,
    string Tipo,
    string Ubicacion,
    bool EsDeUsuario,
    bool Leido,
    bool Existe,
    bool Puesto,
    string? Ahora,
    string? Quedara,
    string Objetivo,
    string? Proteccion,
    EntradaRespaldo? Guardada,
    string? Error);

/// <summary>Cómo está un ajuste entero y, si no se puede aplicar, por qué.</summary>
/// <param name="Motivo">Por qué está protegido, no se ofrece o no está disponible. null si no hace falta explicarlo.</param>
internal sealed record EstadoDeAjuste(Ajuste Ajuste, EstadoAjuste Estado, string? Motivo, IReadOnlyList<EstadoDeCambio> Cambios)
{
    /// <summary>Cuántos de sus cambios existen en este equipo.</summary>
    public int Existentes => Cambios.Count(c => c.Leido && c.Existe);

    /// <summary>Cuántos de los que existen ya están puestos.</summary>
    public int Puestos => Cambios.Count(c => c.Leido && c.Existe && c.Puesto);

    /// <summary>El nombre con el que se deshace: el mismo con el que la opción H agrupa los ajustes.</summary>
    public string GrupoDeDeshacer => Ajuste.Grupo ?? Ajuste.Titulo;

    /// <summary>true si el respaldo tiene guardado cómo estaba alguno de sus cambios.</summary>
    public bool SePuedeDeshacer => Cambios.Any(c => c.Guardada is not null);
}

/// <summary>Enseña cómo está ahora mismo cada cosa que el programa sabe cambiar. No cambia nada.</summary>
internal static class EstadoAjustes
{
    /// <summary>
    /// El nombre de cada estado, el de la insignia de cada ajuste en la página «Ajustes» de la ventana. --estado usa el
    /// mismo, en minúsculas y entre corchetes (<see cref="Marca"/>).
    /// </summary>
    public static string Nombre(EstadoAjuste estado) => estado switch
    {
        EstadoAjuste.YaAplicado => "Ya aplicado",
        EstadoAjuste.Pendiente => "Pendiente",
        EstadoAjuste.AMedias => "A medias",
        EstadoAjuste.ProtegidoPorWindows => "Protegido por Windows",
        EstadoAjuste.NoSeOfrece => "No se ofrece aquí",
        EstadoAjuste.NoDisponibleAqui => "No disponible aquí",
        _ => "No se ha podido leer",
    };

    /// <summary>Cómo sale el estado en --estado: «[ya aplicado]», «[protegido por Windows]»...</summary>
    public static string Marca(EstadoAjuste estado)
    {
        string nombre = Nombre(estado);
        return $"[{char.ToLowerInvariant(nombre[0])}{nombre[1..]}]";
    }

    /// <summary>
    /// Cómo está cada ajuste de la lista, sin cambiar nada ni enseñar nada. Con conBloqueos también mira si el ajuste
    /// sirve en este equipo, y eso puede tardar (lo de Recall pregunta a PowerShell): en la ventana, fuera de su hilo.
    /// </summary>
    /// <param name="respaldo">El respaldo ya abierto, para saber qué se puede deshacer y qué falló la última vez; o null.</param>
    public static IReadOnlyList<EstadoDeAjuste> Calcular(
        Equipo equipo, IEnumerable<Ajuste> ajustes, Respaldo? respaldo, bool conBloqueos) =>
        ajustes.Select(ajuste => Leer(ajuste, equipo, respaldo, conBloqueos)).ToList();

    /// <summary>
    /// Todo lo que enseña la ventana: los ajustes de los módulos, las opciones de MPO y las de Multimedia. Si hay un
    /// respaldo que se pueda usar, lo abre sin avisar de nada.
    /// </summary>
    public static IReadOnlyList<EstadoDeAjuste> Calcular(Equipo equipo, bool conBloqueos = true)
    {
        List<Ajuste> ajustes = [.. Catalogo.Ajustes(equipo), .. Modulo5Juegos.OpcionesMpo(), .. Multimedia.Opciones()];
        return Calcular(equipo, ajustes, AbrirRespaldoSinAvisar(), conBloqueos);
    }

    /// <summary>
    /// La opción --estado. Cada ajuste sale con el mismo estado que en la página «Ajustes» de la ventana: se calcula igual
    /// (mira si Windows lo protege, si conviene en este equipo y lo que apunta el respaldo) y se llama igual. Mirar si
    /// conviene puede tardar unos segundos, porque lo de Recall pregunta a PowerShell.
    /// </summary>
    public static void Mostrar(Equipo equipo)
    {
        Consola.Titulo("CÓMO ESTÁ CADA AJUSTE (solo lectura)");
        Respaldo? respaldo = AbrirRespaldoSinAvisar();
        int modulo = 0;
        foreach (Ajuste ajuste in Catalogo.Ajustes(equipo))
        {
            if (ajuste.Modulo != modulo)
            {
                modulo = ajuste.Modulo;
                Consola.Seccion(Catalogo.NombreDelModulo(modulo));
            }
            MostrarAjuste(Leer(ajuste, equipo, respaldo, conBloqueos: true));
        }

        Consola.Seccion("SOLUCIÓN DE PARPADEOS (MPO)");
        MostrarAjuste(Leer(Modulo5Juegos.OpcionesMpo()[0], equipo, respaldo, conBloqueos: true));
        MostrarMultimedia(equipo, respaldo);
        MostrarRespaldo();
    }

    private static EstadoDeAjuste Leer(Ajuste ajuste, Equipo equipo, Respaldo? respaldo, bool conBloqueos)
    {
        List<EstadoDeCambio> cambios = ajuste.Cambios.Select(cambio => Leer(cambio, respaldo)).ToList();
        (EstadoAjuste estado, string? motivo) = Decidir(ajuste, equipo, cambios, conBloqueos);
        return new EstadoDeAjuste(ajuste, estado, motivo, cambios);
    }

    /// <summary>
    /// Lee un cambio en el mismo orden que siempre ha usado --estado, para que la consola enseñe lo mismo aunque algo falle
    /// a mitad. Lo que solo necesita la ventana se lee aparte: si falla, se queda en null y no estropea lo demás.
    /// </summary>
    private static EstadoDeCambio Leer(Cambio cambio, Respaldo? respaldo)
    {
        EntradaRespaldo? actual = null;
        bool existe = false, puesto = false;
        string? ahora = null, error = null;
        try
        {
            actual = cambio.Capturar();
            existe = cambio.ExisteAqui(actual);
            if (existe)
            {
                puesto = cambio.YaAplicado(actual);
                ahora = cambio.Describir(actual);
            }
        }
        catch (Exception e)
        {
            error = e.Message;
        }

        string? quedara = null, proteccion = null;
        EntradaRespaldo? guardada = null;
        if (actual is not null)
        {
            if (existe)
            {
                try
                {
                    quedara = cambio.DescribirObjetivo(actual);
                }
                catch (Exception)
                {
                    quedara = null; // Sin este texto, lo demás se sigue enseñando.
                }
            }
            try
            {
                proteccion = cambio.Proteccion(actual);
            }
            catch (Exception)
            {
                proteccion = null; // Si no se puede saber, se verá al intentarlo.
            }
            guardada = respaldo?.Buscar(actual);
        }

        return new EstadoDeCambio(cambio, cambio.Id, cambio.Tipo, cambio.Ubicacion, cambio.EsDeUsuario,
            Leido: actual is not null, existe, puesto, ahora, quedara, cambio.Objetivo, proteccion, guardada, error);
    }

    private static (EstadoAjuste Estado, string? Motivo) Decidir(
        Ajuste ajuste, Equipo equipo, List<EstadoDeCambio> cambios, bool conBloqueos)
    {
        if (cambios.Find(c => c.Proteccion is not null)?.Proteccion is string proteccion)
            return (EstadoAjuste.ProtegidoPorWindows, proteccion);

        if (conBloqueos && Bloqueo(ajuste, equipo) is string bloqueo) return (EstadoAjuste.NoSeOfrece, bloqueo);

        int existentes = cambios.Count(c => c.Leido && c.Existe);
        int puestos = cambios.Count(c => c.Leido && c.Existe && c.Puesto);
        if (existentes == 0)
        {
            bool nadaSeLeyo = cambios.Count > 0 && cambios.TrueForAll(c => c.Error is not null);
            return (nadaSeLeyo ? EstadoAjuste.NoSeSabe : EstadoAjuste.NoDisponibleAqui, cambios.Find(c => c.Error is not null)?.Error);
        }
        if (puestos == existentes) return (EstadoAjuste.YaAplicado, null);

        // Lo intentó antes y Windows no lo dejó cambiar (el respaldo lo apunta como no aplicado).
        if (cambios.Exists(c => c.Leido && c.Existe && !c.Puesto && c.Guardada is { Aplicado: false }))
            return (EstadoAjuste.ProtegidoPorWindows, "Windows no dejó cambiarlo la última vez");

        return (puestos == 0 ? EstadoAjuste.Pendiente : EstadoAjuste.AMedias, null);
    }

    /// <summary>Lo mismo que mira el motor antes de aplicar, con el mismo texto si no se puede saber.</summary>
    private static string? Bloqueo(Ajuste ajuste, Equipo equipo)
    {
        try
        {
            return ajuste.Bloqueo(equipo);
        }
        catch (Exception e)
        {
            return $"no se puede saber si conviene, así que no se toca ({e.Message})";
        }
    }

    /// <summary>El respaldo, si hay uno que se pueda usar. No avisa de nada: si no sirve, se hace como si no hubiera.</summary>
    private static Respaldo? AbrirRespaldoSinAvisar()
    {
        if (CarpetaDatos.Problema is not null || !Respaldo.Existe) return null;
        try
        {
            return Respaldo.AbrirOCrear();
        }
        catch (RespaldoInutilizableException)
        {
            return null;
        }
    }

    /// <summary>
    /// Un ajuste de --estado: su estado entre corchetes, el mismo que en la ventana; si está protegido o no se ofrece, el
    /// motivo corto debajo, partido al ancho de la consola; y después cómo está cada cambio, como siempre.
    /// </summary>
    private static void MostrarAjuste(EstadoDeAjuste estado)
    {
        Consola.Linea($"    {Marca(estado.Estado)} {estado.Ajuste.Titulo}",
            estado.Estado == EstadoAjuste.YaAplicado ? ConsoleColor.Green : null);
        // En los demás estados, el motivo (si lo hay) es un error al leer un cambio, y ya sale abajo, en la línea de
        // ese cambio.
        if (estado is { Estado: EstadoAjuste.ProtegidoPorWindows or EstadoAjuste.NoSeOfrece, Motivo: string motivo })
            Consola.Parrafo("Motivo: " + motivo, 6, ConsoleColor.DarkGray);
        foreach (EstadoDeCambio cambio in estado.Cambios)
        {
            string detalle = cambio.Error is not null ? $"no se puede leer ({cambio.Error})"
                : !cambio.Existe ? "no existe o no está disponible en este equipo"
                : cambio.Ahora ?? "";
            Consola.Linea($"      {cambio.Ubicacion}: {detalle}", ConsoleColor.DarkGray);
        }
    }

    /// <summary>
    /// Las opciones de Multimedia que dejan lo que trae Windows, igual que en MPO, y los dos números tal cual están ahora:
    /// así se ve también un valor que haya puesto otro programa.
    /// </summary>
    private static void MostrarMultimedia(Equipo equipo, Respaldo? respaldo)
    {
        Consola.Seccion("MULTIMEDIA (MMCSS)");
        IReadOnlyList<Ajuste> opciones = Multimedia.Opciones();
        MostrarAjuste(Leer(opciones[0], equipo, respaldo, conBloqueos: true));
        MostrarAjuste(Leer(opciones[2], equipo, respaldo, conBloqueos: true));
        Consola.Linea("    Valores exactos de ahora:");
        MostrarValorMultimedia("SystemResponsiveness", reserva: true);
        MostrarValorMultimedia("NetworkThrottlingIndex", reserva: false);
    }

    private static void MostrarValorMultimedia(string nombre, bool reserva)
    {
        string valor;
        try
        {
            valor = Multimedia.Describir(Multimedia.ValorActual(reserva));
        }
        catch (Exception e)
        {
            valor = $"no se puede leer ({e.Message})";
        }
        Consola.Linea($"      {nombre}: {valor}", ConsoleColor.DarkGray);
    }

    private static void MostrarRespaldo()
    {
        Consola.Seccion("RESPALDO");
        if (!Respaldo.Existe)
        {
            Consola.Linea("    No hay respaldo guardado, así que no hay nada que revertir.");
            return;
        }
        try
        {
            int guardados = Respaldo.AbrirOCrear().Entradas.Count;
            Consola.Linea($"    {guardados} ajustes guardados en {Rutas.ArchivoRespaldo}");
        }
        catch (RespaldoInutilizableException e)
        {
            Consola.Error(e.Message);
        }
    }
}
