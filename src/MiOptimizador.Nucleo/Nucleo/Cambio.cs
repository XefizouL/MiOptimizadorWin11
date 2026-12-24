namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// Un cambio concreto en Windows. Todos saben leer cómo está la cosa ahora, aplicarse y volver atrás.
/// El identificador sale del propio programa: al revertir, del archivo JSON solo se toma el valor antiguo,
/// nunca una ruta. Así nadie puede usar un JSON manipulado para tocar otra parte del sistema.
/// </summary>
internal abstract class Cambio
{
    protected Cambio(string tipo, string id, string ubicacion)
    {
        Tipo = tipo;
        Id = id;
        Ubicacion = ubicacion;
    }

    public string Tipo { get; }
    public string Id { get; }

    /// <summary>Dónde está lo que se cambia, para enseñarlo en la vista previa.</summary>
    public string Ubicacion { get; }

    /// <summary>Qué deja puesto, en un texto corto y fijo. Distingue dos cambios sobre lo mismo, como las opciones de MPO.</summary>
    public virtual string Objetivo => "aplicado";

    /// <summary>true si el ajuste es de la persona y no de todo el equipo.</summary>
    public virtual bool EsDeUsuario => false;

    /// <summary>Lee el estado actual sin cambiar nada.</summary>
    public abstract EntradaRespaldo Capturar();

    public abstract bool YaAplicado(EntradaRespaldo actual);
    public abstract string Describir(EntradaRespaldo estado);
    public abstract string DescribirObjetivo(EntradaRespaldo actual);
    public abstract void Aplicar(EntradaRespaldo actual);
    public abstract void Restaurar(EntradaRespaldo original);

    /// <summary>false si este equipo no tiene ese servicio, tarea o función: entonces no se toca.</summary>
    public virtual bool ExisteAqui(EntradaRespaldo actual) => true;

    /// <summary>
    /// Por qué Windows no deja que otros programas cambien esto en este equipo, o null si lo deja (o no se sabe antes de
    /// intentarlo). Solo lee: sirve para avisar antes, en vez de fallar al aplicar.
    /// </summary>
    public virtual string? Proteccion(EntradaRespaldo actual) => null;

    /// <summary>true si Windows ha eliminado después el servicio o la tarea: ya no hay nada que devolver a su sitio.</summary>
    public virtual bool DesaparecioDeWindows(EntradaRespaldo actual) => false;

    /// <summary>Comprueba que todo ha vuelto a estar exactamente como antes.</summary>
    public virtual bool EstaRestaurado(EntradaRespaldo actual, EntradaRespaldo original) =>
        actual.Existia == original.Existia
        && actual.TipoValor == original.TipoValor
        && actual.Valor == original.Valor;

    protected EntradaRespaldo NuevaEntrada() => new()
    {
        Id = Id,
        Tipo = Tipo,
        Ubicacion = Ubicacion,
        UsuarioSid = EsDeUsuario ? Sesion.Actual.Sid : null,
        Fecha = DateTime.Now,
    };
}
