using MiOptimizadorWin11.Nucleo;
// Dentro de Operaciones hay un método que se llama Multimedia y taparía la clase: por eso la clase se nombra así aquí.
using ModuloMultimedia = MiOptimizadorWin11.Modulos.Multimedia;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Una opción que cambia algo, lista para <see cref="Motor.Preparar"/>: su nombre, sus ajustes y sus limpiezas. Se crea de
/// nuevo para cada uso, porque algunas limpiezas recuerdan lo que vieron al prepararse.
/// </summary>
/// <param name="Nombre">El mismo título que en la consola, como «PERFIL SEGURO RECOMENDADO».</param>
internal sealed record Operacion(string Nombre, IReadOnlyList<Ajuste> Ajustes, IReadOnlyList<Accion> Acciones);

/// <summary>
/// Las mismas operaciones que las opciones del menú de la consola, con el mismo nombre, los mismos ajustes y las mismas
/// limpiezas, para que la ventana haga exactamente lo mismo. Cada llamada crea listas nuevas.
/// </summary>
internal static class Operaciones
{
    /// <summary>Opción 1 del menú.</summary>
    public static Operacion PerfilSeguro(Equipo equipo) =>
        new("PERFIL SEGURO RECOMENDADO", Catalogo.DelPerfil(Perfil.Seguro, equipo), Catalogo.Limpiezas(equipo));

    /// <summary>Opción 2 del menú.</summary>
    public static Operacion PerfilGaming(Equipo equipo) =>
        new("PERFIL GAMING / BAJA LATENCIA", Catalogo.DelPerfil(Perfil.Gaming, equipo), Catalogo.Limpiezas(equipo));

    /// <summary>Opciones M2 a M6 del menú. Solo M2 y M6 llevan limpiezas.</summary>
    /// <param name="modulo">De 2 a 6.</param>
    /// <exception cref="ArgumentOutOfRangeException">Ese módulo no es una opción M2 a M6.</exception>
    public static Operacion DelModulo(Equipo equipo, int modulo)
    {
        if (modulo is < 2 or > 6)
            throw new ArgumentOutOfRangeException(nameof(modulo), modulo, "Solo los módulos del 2 al 6 se aplican de una vez.");
        List<Accion> limpiezas = modulo switch
        {
            2 => Modulo2Bloatware.Limpiezas(),
            6 => Modulo6Almacenamiento.Limpiezas(equipo),
            _ => [],
        };
        return new Operacion(Catalogo.NombreDelModulo(modulo), Catalogo.DelModulo(modulo, equipo), limpiezas);
    }

    /// <summary>Lo mismo que <see cref="DelModulo(Equipo, int)"/>, con los datos en el orden de <see cref="Catalogo.DelModulo"/>.</summary>
    public static Operacion DelModulo(int modulo, Equipo equipo) => DelModulo(equipo, modulo);

    /// <summary>Opción O del menú: los ajustes de riesgo, que siempre preguntan uno por uno.</summary>
    public static Operacion DeRiesgo() => new("AJUSTES DE RIESGO, UNO POR UNO", Opcionales.Ajustes(), []);

    /// <summary>Opción L del menú.</summary>
    /// <param name="conComponentes">
    /// true para mirar también las versiones antiguas de las piezas de Windows. Solo mirarlas puede tardar varios minutos.
    /// </param>
    public static Operacion LimpiezaDelDisco(bool conComponentes) =>
        new("LIMPIEZA PROFUNDA, COSA POR COSA", [], LimpiezaProfunda.Acciones(conComponentes));

    /// <summary>Opción P del menú: una sola de las soluciones de parpadeos.</summary>
    /// <param name="indice">0, 1 o 2: la posición en <see cref="Modulo5Juegos.OpcionesMpo"/> (en el menú son 1, 2 y 3).</param>
    public static Operacion ParpadeosMpo(int indice) =>
        new(Modulo5Juegos.SolucionMpo, [Modulo5Juegos.OpcionesMpo()[indice]], []);

    /// <summary>
    /// Opciones 1 y 2 de los menús O3 y O4: una sola opción de Multimedia. Se llama como su grupo, igual que en la consola,
    /// y nunca lleva dos opciones del mismo valor.
    /// </summary>
    /// <param name="indice">De 0 a 3: la posición en <see cref="ModuloMultimedia.Opciones"/>.</param>
    public static Operacion Multimedia(int indice)
    {
        Ajuste opcion = ModuloMultimedia.Opciones()[indice];
        return new Operacion(opcion.Grupo ?? opcion.Titulo, [opcion], []);
    }

    /// <summary>Opción 3 de los menús O3 y O4: reserva del 20 % y red sin límite, una opción de cada valor.</summary>
    public static Operacion MultimediaRapida() => new(ModuloMultimedia.NombreRapida, ModuloMultimedia.Rapida(), []);
}
