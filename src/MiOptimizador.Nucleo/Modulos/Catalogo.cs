using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Un cambio que este programa sabe hacer y el nombre con el que lo ve la persona.</summary>
internal sealed record Conocido(string Titulo, Cambio Cambio, bool Reinicio);

/// <summary>Lista completa de lo que sabe hacer el programa. Lo que no está aquí, no lo toca.</summary>
internal static class Catalogo
{
    public static string NombreDelModulo(int modulo) => modulo switch
    {
        2 => "MÓDULO 2 · Apps sobrantes, publicidad e IA",
        3 => "MÓDULO 3 · Telemetría, Edge y segundo plano",
        4 => "MÓDULO 4 · Energía y respuesta",
        5 => "MÓDULO 5 · Juegos y gráficos",
        6 => "MÓDULO 6 · Almacenamiento y limpieza",
        Modulo7Inicio.Numero => "MÓDULO 7 · Apps que se abren al encender",
        Opcionales.Numero => "OPCIONALES DE RIESGO (no están en ningún perfil)",
        Multimedia.Numero => "MULTIMEDIA (MMCSS): audio, vídeo y red",
        _ => "",
    };

    public static List<Ajuste> Ajustes(Equipo equipo) =>
    [
        .. Modulo2Bloatware.Ajustes(),
        .. Modulo3Telemetria.Ajustes(),
        .. Modulo4Energia.Ajustes(equipo),
        .. Modulo5Juegos.Ajustes(),
        .. Modulo6Almacenamiento.Ajustes(),
        .. Opcionales.Ajustes(),
    ];

    public static List<Ajuste> DelPerfil(Perfil perfil, Equipo equipo) =>
        Ajustes(equipo).Where(ajuste => (ajuste.Perfiles & perfil) != 0).ToList();

    public static List<Ajuste> DelModulo(int modulo, Equipo equipo) =>
        Ajustes(equipo).Where(ajuste => ajuste.Modulo == modulo).ToList();

    /// <summary>Las limpiezas son las mismas en los dos perfiles.</summary>
    public static List<Accion> Limpiezas(Equipo equipo) =>
        [.. Modulo2Bloatware.Limpiezas(), .. Modulo6Almacenamiento.Limpiezas(equipo)];

    /// <summary>
    /// Todos los cambios posibles por su identificador. Del respaldo solo se acepta lo que esté aquí y las apps de inicio.
    /// Las opciones de MPO comparten identificador, y las de Multimedia también: cada una deja un valor distinto en el
    /// mismo sitio. No están en Ajustes porque no se pueden aplicar todas juntas.
    /// </summary>
    public static ILookup<string, Conocido> Conocidos(Equipo equipo) => Ajustes(equipo)
        .Concat(Modulo5Juegos.OpcionesMpo())
        .Concat(Multimedia.Opciones())
        .SelectMany(ajuste => ajuste.Cambios.Select(c => new Conocido(ajuste.Grupo ?? ajuste.Titulo, c, ajuste.Reinicio)))
        .ToLookup(conocido => conocido.Cambio.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>El cambio que hay que usar para devolver esa entrada a su sitio, o null si no se reconoce.</summary>
    public static Conocido? ParaDeshacer(this ILookup<string, Conocido> conocidos, EntradaRespaldo entrada) =>
        DeInicio(entrada) ?? conocidos.ParaRevisar(entrada) ?? conocidos[entrada.Id].FirstOrDefault();

    /// <summary>El cambio exacto que se aplicó, o null si no se sabe cuál de ellos fue.</summary>
    public static Conocido? ParaRevisar(this ILookup<string, Conocido> conocidos, EntradaRespaldo entrada)
    {
        // Una app de inicio se pudo apagar o encender: si no está apuntado, no se sabe.
        if (DeInicio(entrada) is Conocido app) return entrada.Objetivo is null ? null : app;

        List<Conocido> candidatos = conocidos[entrada.Id].ToList();
        if (entrada.Objetivo is string objetivo) return candidatos.Find(c => c.Cambio.Objetivo == objetivo);
        return candidatos.Select(c => c.Cambio.Objetivo).Distinct().Count() == 1 ? candidatos[0] : null;
    }

    private static Conocido? DeInicio(EntradaRespaldo entrada) => CambioArranque.DeRespaldo(entrada) is CambioArranque cambio
        ? new Conocido("App de inicio: " + cambio.App, cambio, Reinicio: false)
        : null;
}
