using System.Text;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>
/// El tope del registro de actividad: cuando optimizador_log.txt pasa del tope, pasa a llamarse
/// optimizador_log.anterior.txt y se empieza uno nuevo. Las pruebas bajan el tope para no tener que escribir 5 MB.
/// </summary>
public sealed class PruebasBitacora : PruebaSimulada, IDisposable
{
    /// <summary>Cómo empieza la línea que avisa de que no se ha podido apartar el registro.</summary>
    private const string NoSeHaPodido = "No se ha podido apartar este registro";

    /// <summary>Deja el tope de siempre para las pruebas que vengan después.</summary>
    public new void Dispose()
    {
        Bitacora.Tope = Bitacora.TopeNormal;
        base.Dispose();
    }

    [Fact]
    public void Mientras_no_pasa_del_tope_no_se_aparta()
    {
        Assert.Null(CarpetaDatos.Problema);
        Bitacora.Tope = 1_000;
        for (int numero = 0; numero < 10; numero++) Bitacora.Escribir($"línea {numero}");

        // Justo en el tope, tampoco: tiene que pasar de él.
        Bitacora.Tope = new FileInfo(Rutas.ArchivoBitacora).Length;
        Bitacora.Escribir("justo en el tope");

        Assert.False(File.Exists(Rutas.ArchivoBitacoraAnterior));
        List<string> esperadas = [.. Enumerable.Range(0, 10).Select(numero => $"línea {numero}"), "justo en el tope"];
        Assert.Equal(esperadas, Textos(Rutas.ArchivoBitacora));
    }

    [Fact]
    public void Al_pasar_del_tope_se_aparta_entero_antes_de_escribir_la_linea_siguiente()
    {
        Assert.Null(CarpetaDatos.Problema);
        Bitacora.Escribir("primera");
        Bitacora.Escribir("segunda");
        string lleno = Convert.ToHexString(File.ReadAllBytes(Rutas.ArchivoBitacora));
        Bitacora.Tope = new FileInfo(Rutas.ArchivoBitacora).Length - 1;

        Bitacora.Escribir("tercera");

        // El de antes, tal cual, con el otro nombre. La línea nueva ya va en el registro nuevo.
        Assert.Equal(lleno, Convert.ToHexString(File.ReadAllBytes(Rutas.ArchivoBitacoraAnterior)));
        Assert.Equal([Bitacora.AvisoDeContinuacion, "tercera"], Textos(Rutas.ArchivoBitacora));
    }

    [Fact]
    public void Solo_queda_un_registro_anterior_y_no_se_toca_ningun_otro_archivo()
    {
        Assert.Null(CarpetaDatos.Problema);
        const string respaldo = "{ \"Programa\": \"MiOptimizadorWin11\", \"Formato\": 1 }";
        File.WriteAllText(Rutas.ArchivoRespaldo, respaldo);
        File.WriteAllText(Rutas.ArchivoMedicion, "{}");

        Bitacora.Escribir("primer registro");
        EscribirYaPasadoDelTope("segundo registro");
        EscribirYaPasadoDelTope("tercer registro");

        // El primero ya no está: el anterior es el segundo, y no hay ningún registro más.
        Assert.Equal([Bitacora.AvisoDeContinuacion, "segundo registro"], Textos(Rutas.ArchivoBitacoraAnterior));
        Assert.Equal([Bitacora.AvisoDeContinuacion, "tercer registro"], Textos(Rutas.ArchivoBitacora));
        Assert.Equal(
            ["backup_original.json", "medicion_antes.json", "optimizador_log.anterior.txt", "optimizador_log.txt"],
            new DirectoryInfo(Rutas.Datos).GetFiles().Select(archivo => archivo.Name).Order(StringComparer.Ordinal));
        // El respaldo y la medición, sin tocar.
        Assert.Equal(respaldo, File.ReadAllText(Rutas.ArchivoRespaldo));
        Assert.Equal("{}", File.ReadAllText(Rutas.ArchivoMedicion));
    }

    [Fact]
    public void El_registro_nuevo_empieza_con_el_aviso_y_la_marca_UTF8_va_solo_al_principio()
    {
        Assert.Null(CarpetaDatos.Problema);
        Bitacora.Escribir("antes de apartar");
        EscribirYaPasadoDelTope("después de apartar");
        Bitacora.Escribir("una más");

        string[] lineas = File.ReadAllLines(Rutas.ArchivoBitacora, Encoding.UTF8);
        Assert.Equal(3, lineas.Length);
        Assert.EndsWith("  " + Bitacora.AvisoDeContinuacion, lineas[0], StringComparison.Ordinal);
        Assert.Contains("optimizador_log.anterior.txt", lineas[0], StringComparison.Ordinal);
        Assert.EndsWith("  después de apartar", lineas[1], StringComparison.Ordinal);
        Assert.EndsWith("  una más", lineas[2], StringComparison.Ordinal);
        foreach (string archivo in new[] { Rutas.ArchivoBitacora, Rutas.ArchivoBitacoraAnterior })
        {
            Assert.Equal("EF-BB-BF", BitConverter.ToString(File.ReadAllBytes(archivo), 0, 3));
            // Comparación exacta: con la del idioma, la marca (un carácter invisible) «aparece» en cualquier texto.
            Assert.DoesNotContain("\uFEFF", File.ReadAllText(archivo), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Varios_hilos_a_la_vez_no_pierden_ninguna_linea_al_apartar()
    {
        Assert.Null(CarpetaDatos.Problema);
        // 400 líneas de unos 32 bytes, unos 12.700 en total: con este tope se aparta una sola vez, más o menos a la mitad.
        Bitacora.Tope = 7_500;
        Bitacora.Escribir("antes de los hilos");

        // Otro programa lo está leyendo y deja cambiarle el nombre, como el propio registro al escribir: lo tiene abierto
        // mientras los demás escriben y mientras se aparta.
        using (new FileStream(Rutas.ArchivoBitacora, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            Thread[] hilos = Enumerable.Range(0, 8)
                .Select(numero => new Thread(() =>
                {
                    for (int linea = 0; linea < 50; linea++) Bitacora.Escribir($"hilo {numero}-{linea}");
                }))
                .ToArray();
            foreach (Thread hilo in hilos) hilo.Start();
            foreach (Thread hilo in hilos) hilo.Join();
        }

        List<string> anterior = Textos(Rutas.ArchivoBitacoraAnterior);
        List<string> actual = Textos(Rutas.ArchivoBitacora);
        Assert.Equal("antes de los hilos", anterior[0]);
        Assert.Equal(Bitacora.AvisoDeContinuacion, actual[0]);
        List<string> deLosHilos = [.. anterior.Skip(1), .. actual.Skip(1)];
        Assert.Equal(400, deLosHilos.Count);
        for (int numero = 0; numero < 8; numero++)
        {
            // Las 50 de cada hilo, sin que falte ni sobre ninguna y en su orden, aunque unas queden en cada registro.
            string hilo = $"hilo {numero}-";
            Assert.Equal(Enumerable.Range(0, 50).Select(linea => hilo + linea),
                deLosHilos.Where(texto => texto.StartsWith(hilo, StringComparison.Ordinal)));
        }
        foreach (string archivo in new[] { Rutas.ArchivoBitacora, Rutas.ArchivoBitacoraAnterior })
            Assert.DoesNotContain("\uFEFF", File.ReadAllText(archivo), StringComparison.Ordinal);
    }

    [Fact]
    public void Si_no_se_puede_apartar_sigue_en_el_mismo_lo_apunta_una_vez_y_lo_vuelve_a_intentar()
    {
        Assert.Null(CarpetaDatos.Problema);
        Bitacora.Escribir("primer registro");
        EscribirYaPasadoDelTope("segundo registro");
        string anterior = Convert.ToHexString(File.ReadAllBytes(Rutas.ArchivoBitacoraAnterior));

        // Otro programa tiene abierto el registro anterior y no deja borrarlo.
        using (new FileStream(Rutas.ArchivoBitacoraAnterior, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Bitacora.Tope = new FileInfo(Rutas.ArchivoBitacora).Length - 1;
            for (int numero = 1; numero <= 3; numero++) Bitacora.Escribir($"bloqueado {numero}");
        }

        // Nada apartado ni borrado: todo sigue en el mismo registro, con el problema apuntado una sola vez.
        Assert.Equal(anterior, Convert.ToHexString(File.ReadAllBytes(Rutas.ArchivoBitacoraAnterior)));
        List<string> mientras = Textos(Rutas.ArchivoBitacora);
        Assert.Equal(6, mientras.Count);
        Assert.Equal([Bitacora.AvisoDeContinuacion, "segundo registro"], mientras.Take(2));
        Assert.StartsWith(NoSeHaPodido, mientras[2], StringComparison.Ordinal);
        Assert.Equal(["bloqueado 1", "bloqueado 2", "bloqueado 3"], mientras.Skip(3));

        // Ya sin el bloqueo, la línea siguiente lo aparta.
        Bitacora.Escribir("ya sin bloqueo");

        Assert.Equal(mientras, Textos(Rutas.ArchivoBitacoraAnterior));
        Assert.Equal([Bitacora.AvisoDeContinuacion, "ya sin bloqueo"], Textos(Rutas.ArchivoBitacora));
    }

    [Fact]
    public void Si_en_el_sitio_del_anterior_hay_una_carpeta_no_la_toca_y_sigue_en_el_mismo()
    {
        Assert.Null(CarpetaDatos.Problema);
        // Una carpeta, con algo dentro, que se llama como el registro anterior: ni se borra ni se sustituye.
        Directory.CreateDirectory(Rutas.ArchivoBitacoraAnterior);
        string dentro = Path.Combine(Rutas.ArchivoBitacoraAnterior, "no_tocar.txt");
        File.WriteAllText(dentro, "no se toca");
        Bitacora.Escribir("primera");

        EscribirYaPasadoDelTope("segunda");

        Assert.Equal("no se toca", File.ReadAllText(dentro));
        List<string> textos = Textos(Rutas.ArchivoBitacora);
        Assert.Equal(3, textos.Count);
        Assert.Equal("primera", textos[0]);
        Assert.StartsWith(NoSeHaPodido, textos[1], StringComparison.Ordinal);
        Assert.Equal("segunda", textos[2]);
    }

    [SoloEnGitHub("crear enlaces pide permiso de administrador")]
    public void No_borra_ni_sustituye_nada_a_traves_de_un_enlace()
    {
        Assert.Null(CarpetaDatos.Problema);
        string ajeno = Path.Combine(CarpetaDePrueba("ajena"), "no_tocar.txt");
        File.WriteAllText(ajeno, "no se toca");
        // Alguien ha puesto, en el sitio del registro anterior, un enlace que lleva a otro archivo.
        File.CreateSymbolicLink(Rutas.ArchivoBitacoraAnterior, ajeno);
        Bitacora.Escribir("primera");

        EscribirYaPasadoDelTope("segunda");

        Assert.Equal("no se toca", File.ReadAllText(ajeno));
        Assert.NotNull(new FileInfo(Rutas.ArchivoBitacoraAnterior).LinkTarget); // El enlace sigue ahí, sin tocar.
        List<string> textos = Textos(Rutas.ArchivoBitacora);
        Assert.Equal(3, textos.Count);
        Assert.Equal("primera", textos[0]);
        Assert.StartsWith(NoSeHaPodido, textos[1], StringComparison.Ordinal);
        Assert.Contains("enlace", textos[1], StringComparison.Ordinal);
        Assert.Equal("segunda", textos[2]);
    }

    /// <summary>
    /// Escribe esa línea con el registro ya pasado del tope, así que antes lo aparta. Después deja el tope de siempre.
    /// </summary>
    private static void EscribirYaPasadoDelTope(string texto)
    {
        Bitacora.Tope = new FileInfo(Rutas.ArchivoBitacora).Length - 1;
        Bitacora.Escribir(texto);
        Bitacora.Tope = Bitacora.TopeNormal;
    }

    /// <summary>Lo apuntado en ese archivo, línea a línea, sin la fecha y la hora de delante.</summary>
    private static List<string> Textos(string archivo) => File.ReadAllLines(archivo, Encoding.UTF8)
        .Select(linea => linea[(linea.IndexOf("  ", StringComparison.Ordinal) + 2)..])
        .ToList();
}
