namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Un apartado de la explicación sobre VBS e Integridad de memoria («Qué son», «Si la desactivas»…). Los textos son los
/// mismos que enseña la opción V de la consola.
/// </summary>
public sealed class ExtrasSeccionVbs
{
    public ExtrasSeccionVbs(string titulo, IReadOnlyList<string> parrafos)
    {
        Titulo = titulo;
        Parrafos = parrafos;
    }

    public string Titulo { get; }

    public IReadOnlyList<string> Parrafos { get; }
}
