namespace MiOptimizadorWin11.Modulos;

/// <summary>Primera pregunta del perfil: qué tipo de equipo es.</summary>
internal enum TipoDeEquipo
{
    Escritorio,
    Portatil,
}

/// <summary>Segunda pregunta del perfil: para qué se usa sobre todo.</summary>
internal enum UsoDelEquipo
{
    TrabajoOEstudio,
    Diario,
    Gaming,
}

/// <summary>
/// Las tres respuestas rápidas que adaptan la auditoría de seguridad: qué conviene mirar primero y cuánto pesa cada aviso.
/// No cambian nada de Windows. Se guardan en preferencias.json, aparte del respaldo.
/// </summary>
/// <param name="RedLocal">true si se usan carpetas compartidas, un NAS o impresoras viejas en la red de casa o de la oficina.</param>
internal sealed record PerfilEquipo(TipoDeEquipo Tipo, UsoDelEquipo Uso, bool RedLocal)
{
    /// <summary>true si lo ha contestado la persona; false si es lo que propone el programa sin preguntar.</summary>
    public bool Elegido { get; init; }

    public bool EsPortatil => Tipo == TipoDeEquipo.Portatil;

    public bool EsGaming => Uso == UsoDelEquipo.Gaming;

    /// <summary>Por ejemplo «Portátil · Gaming con antitrampas · Sin carpetas compartidas ni NAS».</summary>
    public string Describir() => string.Join(" · ", NombreDelTipo(Tipo), NombreDelUso(Uso),
        RedLocal ? "Con carpetas compartidas, NAS o impresoras en red" : "Sin carpetas compartidas ni NAS");

    public static string NombreDelTipo(TipoDeEquipo tipo) => tipo == TipoDeEquipo.Portatil ? "Portátil" : "Escritorio";

    public static string NombreDelUso(UsoDelEquipo uso) => uso switch
    {
        UsoDelEquipo.TrabajoOEstudio => "Trabajo o estudio",
        UsoDelEquipo.Gaming => "Gaming con antitrampas",
        _ => "Uso diario",
    };

    /// <summary>Lo que se propone sin preguntar: portátil si tiene batería, uso diario y sin red local.</summary>
    public static PerfilEquipo Propuesto(bool tieneBateria) =>
        new(tieneBateria ? TipoDeEquipo.Portatil : TipoDeEquipo.Escritorio, UsoDelEquipo.Diario, RedLocal: false);
}
