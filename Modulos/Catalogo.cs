using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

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
        _ => "",
    };

    public static List<Ajuste> Ajustes(Equipo equipo) =>
    [
        .. Modulo2Bloatware.Ajustes(),
        .. Modulo3Telemetria.Ajustes(),
        .. Modulo4Energia.Ajustes(equipo),
        .. Modulo5Juegos.Ajustes(),
        .. Modulo6Almacenamiento.Ajustes(),
    ];

    public static List<Ajuste> DelPerfil(Perfil perfil, Equipo equipo) =>
        Ajustes(equipo).Where(ajuste => (ajuste.Perfiles & perfil) != 0).ToList();

    public static List<Ajuste> DelModulo(int modulo, Equipo equipo) =>
        Ajustes(equipo).Where(ajuste => ajuste.Modulo == modulo).ToList();

    /// <summary>Las limpiezas son las mismas en los dos perfiles.</summary>
    public static List<Accion> Limpiezas(Equipo equipo) =>
        [.. Modulo2Bloatware.Limpiezas(), .. Modulo6Almacenamiento.Limpiezas(equipo)];

    /// <summary>Todos los cambios posibles por su identificador. Al revertir solo se acepta lo que esté aquí.</summary>
    public static Dictionary<string, Cambio> PorId(Equipo equipo)
    {
        var porId = new Dictionary<string, Cambio>(StringComparer.OrdinalIgnoreCase);
        foreach (Ajuste ajuste in Ajustes(equipo).Concat(Modulo5Juegos.OpcionesMpo()))
        {
            foreach (Cambio cambio in ajuste.Cambios) porId.TryAdd(cambio.Id, cambio);
        }
        return porId;
    }
}
