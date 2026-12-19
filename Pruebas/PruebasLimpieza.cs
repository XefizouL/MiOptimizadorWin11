using MiOptimizadorWin11.Modulos;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>La limpieza, sobre una carpeta de mentira: borra lo antiguo y respeta todo lo demás.</summary>
public sealed class PruebasLimpieza : IDisposable
{
    private readonly DirectoryInfo _raiz = Directory.CreateTempSubdirectory("MiOptimizadorWin11_");
    private readonly string _temporal;

    public PruebasLimpieza() => _temporal = _raiz.CreateSubdirectory("Temp").FullName;

    public void Dispose() => _raiz.Delete(recursive: true);

    [Fact]
    public void Borra_lo_antiguo_y_respeta_lo_reciente()
    {
        string antiguo = Crear(@"antigua\antiguo.tmp", dias: 10);
        Directory.SetCreationTimeUtc(Path.Combine(_temporal, "antigua"), DateTime.UtcNow.AddDays(-10));
        string reciente = Crear("reciente.tmp", dias: 0);
        // Algunos instaladores ponen fechas antiguas a lo que acaban de descomprimir.
        string deInstalador = Crear(@"nueva\instalador.tmp", dias: 10);

        ResumenLimpieza resumen = Limpieza.Recorrer(_temporal, borrar: true);

        Assert.Equal(1, resumen.Archivos);
        Assert.False(File.Exists(antiguo));
        Assert.True(File.Exists(reciente));
        Assert.True(File.Exists(deInstalador));
    }

    [Fact]
    public void Contar_no_borra_nada()
    {
        string antiguo = Crear("antiguo.tmp", dias: 10);

        Assert.Equal(1, Limpieza.Recorrer(_temporal, borrar: false).Archivos);

        Assert.True(File.Exists(antiguo));
    }

    [SoloEnGitHub("crear enlaces pide permiso de administrador")]
    public void No_sigue_enlaces_a_otras_carpetas()
    {
        string ajena = _raiz.CreateSubdirectory("Documentos").FullName;
        string documento = Path.Combine(ajena, "no_tocar.txt");
        Escribir(documento, dias: 10);
        Directory.CreateSymbolicLink(Path.Combine(_temporal, "enlace"), ajena);

        Assert.Equal(0, Limpieza.Recorrer(_temporal, borrar: true).Archivos);

        Assert.True(File.Exists(documento));
    }

    private string Crear(string nombre, int dias)
    {
        string ruta = Path.Combine(_temporal, nombre);
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        Escribir(ruta, dias);
        return ruta;
    }

    private static void Escribir(string ruta, int dias)
    {
        File.WriteAllText(ruta, "prueba");
        DateTime fecha = DateTime.UtcNow.AddDays(-dias);
        File.SetCreationTimeUtc(ruta, fecha);
        File.SetLastWriteTimeUtc(ruta, fecha);
    }
}
