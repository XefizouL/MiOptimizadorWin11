using System.Text;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// La licencia del programa y las de las piezas de otros que llevan los .exe: WPF-UI en la ventana, y .NET y
/// System.Management en los dos. La licencia MIT pide que su aviso vaya en cada copia, así que el texto de
/// LICENCIAS-DE-TERCEROS.md va dentro del motor. Lo enseñan el botón «Licencias» de la ventana y la orden --licencias
/// de la consola.
/// </summary>
internal static class Licencias
{
    /// <summary>El nombre con el que el archivo va dentro del motor (LogicalName en MiOptimizador.Nucleo.csproj).</summary>
    internal const string NombreDelRecurso = "LicenciasDeTerceros.md";

    private const string EnInternet = "https://github.com/XefizouL/MiOptimizadorWin11/blob/main/LICENCIAS-DE-TERCEROS.md";

    private static readonly Lazy<string> _texto = new(Leer);

    /// <summary>El texto de LICENCIAS-DE-TERCEROS.md tal cual. Si no se pudiera leer, dice dónde está en Internet.</summary>
    public static string Texto => _texto.Value;

    private static string Leer()
    {
        try
        {
            using Stream? flujo = typeof(Licencias).Assembly.GetManifestResourceStream(NombreDelRecurso);
            if (flujo is not null)
            {
                using var lector = new StreamReader(flujo, Encoding.UTF8);
                string texto = lector.ReadToEnd().Replace("\r\n", "\n").Trim();
                if (texto.Length > 0) return texto;
            }
        }
        catch (Exception)
        {
            // Solo puede fallar si el .exe está dañado. Entonces se dice dónde leerlas.
        }
        return "No se han podido leer las licencias de las piezas de otros. Están en " + EnInternet;
    }
}
