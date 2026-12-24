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
        File.SetAttributes(antiguo, FileAttributes.ReadOnly);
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
    public void Lo_que_esta_en_uso_se_deja()
    {
        string abierto = Crear("abierto.tmp", dias: 10);
        using FileStream enUso = File.OpenRead(abierto);

        Assert.Equal(new ResumenLimpieza(0, 0, EnUso: 1), Limpieza.Recorrer(_temporal, borrar: true));

        Assert.True(File.Exists(abierto));
    }

    [Fact]
    public void Contar_no_borra_nada()
    {
        string antiguo = Crear("antiguo.tmp", dias: 10);

        Assert.Equal(1, Limpieza.Recorrer(_temporal, borrar: false).Archivos);

        Assert.True(File.Exists(antiguo));
    }

    [Fact]
    public void La_carpeta_net_de_arriba_no_se_toca()
    {
        // Ahí descomprimen sus piezas los programas .NET de un solo archivo, como la ventana de este mismo programa.
        string pieza = Crear(@".net\programa\pieza.dll", dias: 10);
        // Más adentro, una carpeta con ese nombre es una más.
        string otra = Crear(@"otra\.net\antiguo.tmp", dias: 10);
        foreach (string carpeta in new[] { ".net", @".net\programa", "otra", @"otra\.net" })
            Directory.SetCreationTimeUtc(Path.Combine(_temporal, carpeta), DateTime.UtcNow.AddDays(-10));

        ResumenLimpieza resumen = Limpieza.Recorrer(_temporal, borrar: true);

        Assert.Equal(1, resumen.Archivos);
        Assert.True(File.Exists(pieza));
        Assert.False(File.Exists(otra));
    }

    [SoloEnGitHub("crear enlaces pide permiso de administrador")]
    public void No_sigue_enlaces_a_otras_carpetas()
    {
        string ajena = _raiz.CreateSubdirectory("Documentos").FullName;
        string documento = Path.Combine(ajena, "no_tocar.txt");
        Escribir(documento, dias: 10);
        Directory.CreateSymbolicLink(Path.Combine(_temporal, "enlace"), ajena);

        Assert.Equal(0, Limpieza.Recorrer(_temporal, borrar: true).Archivos);
        // Ni aunque el enlace esté en el sitio de la propia carpeta.
        Assert.Equal(0, Limpieza.Recorrer(Path.Combine(_temporal, "enlace"), borrar: true).Archivos);

        Assert.True(File.Exists(documento));
    }

    [SoloEnGitHub("crear enlaces pide permiso de administrador")]
    public void No_borra_a_traves_de_un_enlace_que_aparece_a_mitad()
    {
        string ajena = _raiz.CreateSubdirectory("Documentos").FullName;
        string documento = Path.Combine(ajena, "no_tocar.txt");
        Escribir(documento, dias: 10);
        string vacia = Directory.CreateDirectory(Path.Combine(ajena, "vacia")).FullName;
        string deVerdad = Crear(@"carpeta\antiguo.tmp", dias: 10);
        string dentroDe = Limpieza.RutaReal(_temporal);

        // Con la lista ya hecha, otro programa cambia la carpeta por un enlace con el mismo nombre.
        string enlace = Path.Combine(_temporal, "enlace");
        Directory.CreateSymbolicLink(enlace, ajena);
        Assert.Throws<IOException>(() => Limpieza.Borrar(Path.Combine(enlace, "no_tocar.txt"), dentroDe));
        Assert.Throws<IOException>(() => Limpieza.Borrar(Path.Combine(enlace, "vacia"), dentroDe));
        Assert.True(File.Exists(documento));
        Assert.True(Directory.Exists(vacia));

        // Lo que sí está dentro se borra, y la propia carpeta no cuenta como «dentro».
        Assert.Throws<IOException>(() => Limpieza.Borrar(_temporal, dentroDe));
        Assert.Throws<IOException>(() => Limpieza.Borrar(Path.GetDirectoryName(deVerdad)!, dentroDe)); // No está vacía.
        Limpieza.Borrar(deVerdad, dentroDe);
        Limpieza.Borrar(Path.GetDirectoryName(deVerdad)!, dentroDe);
        Assert.False(Directory.Exists(Path.GetDirectoryName(deVerdad)));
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
