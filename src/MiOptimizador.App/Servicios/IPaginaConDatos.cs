namespace MiOptimizadorWin11.Ventana.Servicios;

/// <summary>Una página que lee sus datos al abrirse. La autoprueba espera a que termine antes de hacer la captura.</summary>
public interface IPaginaConDatos
{
    /// <summary>
    /// Termina cuando la página ya tiene sus datos, o ya ha explicado por qué no ha podido leerlos. Nunca termina con
    /// error: los fallos se enseñan dentro de la página.
    /// </summary>
    Task Cargando { get; }
}

/// <summary>
/// Dónde está la página de cada tipo que se ha abierto. Cada página se apunta en su constructor; así la autoprueba
/// encuentra la que se está viendo.
/// </summary>
public static class RegistroDePaginas
{
    private static readonly Dictionary<Type, IPaginaConDatos> Registradas = new();
    private static readonly object Cerrojo = new();

    /// <summary>La última página creada de cada tipo sustituye a la anterior.</summary>
    public static void Registrar(IPaginaConDatos pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        lock (Cerrojo) Registradas[pagina.GetType()] = pagina;
    }

    /// <returns>La página de ese tipo, o null si todavía no se ha abierto ninguna.</returns>
    public static IPaginaConDatos? Buscar(Type tipoDePagina)
    {
        ArgumentNullException.ThrowIfNull(tipoDePagina);
        lock (Cerrojo) return Registradas.TryGetValue(tipoDePagina, out IPaginaConDatos? pagina) ? pagina : null;
    }
}
