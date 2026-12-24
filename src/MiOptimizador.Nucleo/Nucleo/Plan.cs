namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// Un cambio técnico pendiente, con los textos de la vista previa ya leídos: leerlos puede tocar Windows, así que se hace
/// en el hilo del motor y la ventana solo los enseña.
/// </summary>
/// <param name="Ubicacion">Dónde está lo que se cambia, igual que en la vista previa de la consola.</param>
/// <param name="Ahora">Cómo está ahora.</param>
/// <param name="Quedara">Cómo quedará después de aplicarlo.</param>
internal sealed record CambioPrevisto(string Ubicacion, string Ahora, string Quedara);

/// <summary>Un ajuste que tiene algo pendiente en este equipo.</summary>
/// <param name="Pregunta">
/// Si no es null, la consola pregunta «¿Lo incluyo?» antes de ponerlo y, si nadie contesta, NO se incluye. La ventana lo
/// enseña como aviso y lo deja sin marcar.
/// </param>
/// <param name="Cambios">Los textos de cada cambio pendiente, en el mismo orden que <paramref name="Pendientes"/>.</param>
/// <param name="Pendientes">Lo que hay que cambiar, con cómo estaba al leerlo: eso es lo que se guarda en el respaldo.</param>
/// <param name="YaPuestos">Las partes de este ajuste que ya estaban como se quiere: no se tocan.</param>
internal sealed record AjustePrevisto(
    Ajuste Ajuste,
    string? Pregunta,
    IReadOnlyList<CambioPrevisto> Cambios,
    IReadOnlyList<Pendiente> Pendientes,
    IReadOnlyList<Pendiente> YaPuestos)
{
    public string Titulo => Ajuste.Titulo;
}

/// <summary>Una limpieza que tiene algo que hacer en este equipo.</summary>
/// <param name="Detalle">Lo que haría, con los tamaños: las mismas líneas que la vista previa de la consola.</param>
internal sealed record LimpiezaPrevista(Accion Accion, IReadOnlyList<string> Detalle)
{
    public string Titulo => Accion.Titulo;
}

/// <summary>
/// Lo leído para una operación, antes de preguntar nada ni cambiar nada. Hay que aplicarlo enseguida o volver a
/// prepararlo: lo guardado en <see cref="AjustePrevisto.Pendientes"/> es lo que irá al respaldo como estado original.
/// </summary>
/// <param name="Nombre">El nombre de la operación, como «PERFIL SEGURO RECOMENDADO».</param>
/// <param name="Equipo">El equipo para el que se ha preparado.</param>
/// <param name="Ajustes">Solo los que tienen algo pendiente, en el orden del catálogo.</param>
/// <param name="Limpiezas">Solo las que tienen algo que hacer, en el orden en que se pidieron.</param>
/// <param name="YaPuestos">De los ajustes que ya estaban puestos del todo: siempre se apuntan como elegidos.</param>
/// <param name="Notas">Lo que no hace falta tocar o no se puede en este equipo, y por qué.</param>
/// <param name="Leido">Cuándo se leyó el equipo.</param>
internal sealed record Plan(
    string Nombre,
    Equipo Equipo,
    IReadOnlyList<AjustePrevisto> Ajustes,
    IReadOnlyList<LimpiezaPrevista> Limpiezas,
    IReadOnlyList<Pendiente> YaPuestos,
    IReadOnlyList<string> Notas,
    DateTime Leido);
