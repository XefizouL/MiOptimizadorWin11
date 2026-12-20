using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>Limpieza profunda, la Tienda y la medición de antes y después.</summary>
public sealed class PruebasLimpiezaProfunda : PruebaSimulada
{
    private const string Dism = "Dism.exe /Online /English /Cleanup-Image /StartComponentCleanup";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Windows_Update_se_para_un_momento_y_queda_como_estaba(bool estabaEnMarcha)
    {
        var antes = new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: estabaEnMarcha);
        Windows.PonerServicio("wuauserv", antes);
        string archivo = CrearArchivo(LimpiezaProfunda.Descargas, dias: 5);
        string deHoy = CrearArchivo(LimpiezaProfunda.Descargas, dias: 0);
        bool? paradoAlBorrar = null;
        Windows.AntesDeCambiar = suceso =>
        {
            if (suceso == "detener wuauserv") Assert.True(File.Exists(archivo));
            if (suceso == "arrancar wuauserv") paradoAlBorrar = !File.Exists(archivo);
        };

        Limpiar(conComponentes: false);

        Assert.False(File.Exists(archivo));
        Assert.True(File.Exists(deHoy)); // Podría ser de una descarga a medias.
        Assert.Equal(antes, Windows.Servicio("wuauserv"));
        Assert.Equal(estabaEnMarcha, paradoAlBorrar ?? false); // Si ya estaba parado, no se arranca.
        Assert.DoesNotContain(Windows.Sucesos, suceso => suceso.StartsWith("inicio de", StringComparison.Ordinal));
    }

    [Fact]
    public void Si_hay_una_actualizacion_a_medias_no_se_toca()
    {
        Windows.PonerServicio("wuauserv", new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: true));
        string archivo = CrearArchivo(LimpiezaProfunda.Descargas, dias: 5);
        Windows.ReinicioPendiente = true;

        Limpiar(conComponentes: false);
        Windows.ReinicioPendiente = false;
        Windows.Ocupados.Add("wuauserv"); // Está trabajando y no se deja parar.
        Limpiar(conComponentes: false);

        Assert.True(File.Exists(archivo));
        Assert.True(Windows.Servicio("wuauserv").EnMarcha);
    }

    [Fact]
    public void Las_caches_se_vacian_sin_gastar_un_punto_de_restauracion()
    {
        string sombreador = CrearArchivo(LimpiezaProfunda.Sombreadores, dias: 0);
        Windows.CacheDeDistribucion = 50_000_000;

        Limpiar(conComponentes: false);

        Assert.False(File.Exists(sombreador));
        Assert.Equal(["vaciar Optimización de distribución"], Windows.Sucesos);
        Assert.False(Respaldo.Existe); // No hay nada que deshacer.
    }

    [Fact]
    public void DISM_solo_si_Windows_lo_recomienda_y_con_punto_de_restauracion()
    {
        Windows.LimpiezaRecomendada = "No";
        Limpiar(conComponentes: true);
        Assert.Empty(Windows.Sucesos);

        Windows.LimpiezaRecomendada = "Yes";
        List<string> detalle = LimpiezaProfunda.Acciones(conComponentes: true)[^1].Preparar();
        Assert.Contains(detalle, linea => linea.Contains("3.74 GB"));
        Limpiar(conComponentes: true);

        Assert.True(Windows.Sucesos.IndexOf("punto de restauración") is int punto and >= 0 && punto < Windows.Sucesos.IndexOf(Dism));
        Assert.Contains("DISM", Assert.Single(Respaldo.AbrirOCrear().SinVueltaAtras));
    }

    [Fact]
    public void Todo_pregunta_antes_y_en_simulacion_no_se_borra_nada()
    {
        Windows.PonerServicio("wuauserv", new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: true));
        string[] archivos = [CrearArchivo(LimpiezaProfunda.Descargas, 5), CrearArchivo(LimpiezaProfunda.Sombreadores, 5)];
        Windows.CacheDeDistribucion = 50_000_000;
        Assert.All(LimpiezaProfunda.Acciones(conComponentes: true), accion => Assert.NotNull(accion.Pregunta));

        Escribir(Enumerable.Repeat("N", 10).ToArray());
        Motor.Ejecutar("Prueba", [], LimpiezaProfunda.Acciones(conComponentes: true), DeMesa());
        Motor.Simulacion = true;
        Limpiar(conComponentes: true);

        Assert.Empty(Windows.Sucesos);
        Assert.All(archivos, archivo => Assert.True(File.Exists(archivo)));
    }

    [Fact]
    public void La_Tienda_se_abre_en_la_pagina_de_la_app_elegida()
    {
        int numero = Array.FindIndex(Modulo2Bloatware.AppsOpcionales, app => app.Nombre == "Solitario") + 1;

        Escribir(numero.ToString(), "99", "0");
        Tienda.Menu();

        Assert.Equal(["abrir ms-windows-store://pdp/?ProductId=9WZDNCRFHWD2"], Windows.Sucesos);
    }

    [Fact]
    public void La_medida_se_guarda_y_lee_el_arranque_del_evento_100()
    {
        // Recortado de un Windows 11 25H2.
        Windows.EventoDeArranque = "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><EventData>" +
            "<Data Name='BootTsVersion'>2</Data><Data Name='BootStartTime'>2026-12-20T02:57:08.4629016Z</Data>" +
            "<Data Name='BootTime'>65356</Data><Data Name='MainPathBootTime'>19056</Data></EventData></Event>";

        Escribir("S");
        Medicion.Menu();

        DatosMedicion medida = Assert.IsType<DatosMedicion>(Medicion.Leer());
        Assert.Equal((65356, "2026-12-20T02:57:08.4629016Z"), (medida.ArranqueMs, medida.Arranque));
        Assert.True(medida is { MemoriaPrivada: > 0, Procesos: > 0, DiscoLibre: > 0 });
        Assert.Empty(Windows.Sucesos);

        // Sin reiniciar, ese arranque es el de «antes»: todavía no hay otro con el que compararlo.
        var pantalla = new StringWriter();
        TextWriter consola = Console.Out;
        Console.SetOut(pantalla);
        Escribir("N");
        Medicion.Menu();
        Console.SetOut(consola);
        Assert.Matches(@"Último arranque\s+65[.,]4 s\s+—\s+—", pantalla.ToString());

        Windows.EventoDeArranque = ""; // Windows no siempre lo apunta.
        Assert.Null(Medicion.Medir().ArranqueMs);
    }

    private static void Limpiar(bool conComponentes)
    {
        ContestarSiATodo();
        Motor.Ejecutar("Prueba", [], LimpiezaProfunda.Acciones(conComponentes), DeMesa());
    }

    private static string CrearArchivo(string carpeta, int dias)
    {
        string ruta = Path.Combine(carpeta, $"archivo{dias}.bin");
        File.WriteAllText(ruta, "prueba");
        DateTime fecha = DateTime.UtcNow.AddDays(-dias).AddMinutes(-1);
        File.SetCreationTimeUtc(ruta, fecha);
        File.SetLastWriteTimeUtc(ruta, fecha);
        return ruta;
    }
}
