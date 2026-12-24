namespace MiOptimizadorWin11.Nucleo;

/// <summary>Cómo ha terminado una operación. El número es también el código de salida en la línea de comandos.</summary>
internal enum Resultado
{
    Correcto = 0,

    /// <summary>No se ha hecho: lo ha cancelado la persona, no se puede en este equipo o algo falló antes de empezar.</summary>
    NoSeHaHecho = 1,

    OpcionDesconocida = 2,

    /// <summary>Hecho, pero alguna cosa no se ha podido cambiar; por ejemplo, un ajuste que Windows protege.</summary>
    ConAvisos = 3,

    /// <summary>La revisión ha encontrado ajustes que ya no están como se dejaron, y siguen sin reponer.</summary>
    HayCambios = 4,
}
