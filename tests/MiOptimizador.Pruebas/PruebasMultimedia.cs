using Microsoft.Win32;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>MMCSS (opciones O3 y O4): sus cuatro opciones, el respaldo sin signo, revisar, deshacer y el menú.</summary>
public sealed class PruebasMultimedia : PruebaSimulada
{
    private const string Ruta = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string Reserva = "SystemResponsiveness";
    private const string Red = "NetworkThrottlingIndex";
    private const string IdReserva = "registro:" + Mmcss + "|" + Reserva;
    private const string IdRed = "registro:" + Mmcss + "|" + Red;

    [Fact]
    public void Sin_limite_se_escribe_como_0xFFFFFFFF_y_el_respaldo_lo_guarda_sin_signo()
    {
        Aplicar([Multimedia.Opciones()[3]], DeMesa());

        Assert.Equal(-1, Windows.Valor(Mmcss, Red));
        EntradaRespaldo entrada = Entrada(IdRed);
        Assert.Equal(("DWord", "10", "4294967295"), (entrada.TipoValor, entrada.Valor, entrada.Objetivo));
        Assert.Equal(20, Windows.Valor(Mmcss, Reserva)); // La otra no se toca.
    }

    [Fact]
    public void Revisar_vuelve_a_poner_la_reserva_que_se_eligio()
    {
        Aplicar([Multimedia.Opciones()[1]], DeMesa());
        Windows.PonerValor(Mmcss, Reserva, 20); // Otro programa o una actualización la devuelve al 20 %.

        Assert.Equal(Resultado.Correcto, Revisar(contestar: "S"));

        Assert.Equal(10, Windows.Valor(Mmcss, Reserva));
    }

    [Fact]
    public void Si_se_cambia_de_opcion_vale_la_ultima()
    {
        Aplicar([Multimedia.Opciones()[1]], DeMesa());
        Windows.PonerValor(Mmcss, Reserva, 20);
        Aplicar([Multimedia.Opciones()[0]], DeMesa()); // Ya está en 20, pero ahora lo ha elegido la persona.

        Assert.Equal("20", Entrada(IdReserva).Objetivo);
        Assert.Empty(Revision.Comparar(Respaldo.AbrirOCrear(), DeMesa()).Perdidos);
        Assert.Equal(Resultado.Correcto, Revisar(contestar: "S"));
        Assert.Equal(20, Windows.Valor(Mmcss, Reserva));
    }

    [Fact]
    public void La_configuracion_rapida_se_revierte_entera()
    {
        Windows.PonerValor(Mmcss, Reserva, 10); // Así cambian los dos valores.
        List<string> antes = Windows.Foto();

        Aplicar(Multimedia.Rapida(), DeMesa());
        Assert.Equal(20, Windows.Valor(Mmcss, Reserva));
        Assert.Equal(-1, Windows.Valor(Mmcss, Red));

        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(antes, Windows.Foto());
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void Cada_opcion_deja_un_valor_distinto_y_todas_se_reconocen_al_deshacer()
    {
        ILookup<string, Conocido> conocidos = Catalogo.Conocidos(DeMesa());

        string[] objetivosReserva = ["20", "10"];
        string[] objetivosRed = ["10", "4294967295"];
        Assert.Equal(objetivosReserva, conocidos[IdReserva].Select(c => c.Cambio.Objetivo));
        Assert.Equal(objetivosRed, conocidos[IdRed].Select(c => c.Cambio.Objetivo));
        // H y U enseñan una sola línea por valor, sea cual sea la opción elegida.
        Assert.All(conocidos[IdReserva], c => Assert.Equal(Multimedia.GrupoReserva, c.Titulo));
        Assert.All(conocidos[IdRed], c => Assert.Equal(Multimedia.GrupoRed, c.Titulo));
    }

    [Fact]
    public void H_deshace_la_reserva_y_la_deja_como_estaba()
    {
        List<string> antes = Windows.Foto();
        Aplicar([Multimedia.Opciones()[1]], DeMesa());
        Assert.Equal(10, Windows.Valor(Mmcss, Reserva));

        Deshacer(Multimedia.GrupoReserva);

        Assert.Equal(antes, Windows.Foto());
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void Si_otro_programa_ya_quito_el_limite_se_guarda_sin_signo_y_vuelve_igual()
    {
        Windows.PonerValor(Mmcss, Red, unchecked((int)0xFFFFFFFF));
        List<string> antes = Windows.Foto();

        Aplicar([Multimedia.Opciones()[2]], DeMesa()); // Volver al 10 de Windows.
        Assert.Equal(10, Windows.Valor(Mmcss, Red));
        EntradaRespaldo entrada = Entrada(IdRed);
        Assert.Equal(("4294967295", "10"), (entrada.Valor, entrada.Objetivo));

        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(-1, Windows.Valor(Mmcss, Red));
        Assert.Equal(antes, Windows.Foto());
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void Describir_da_el_numero_en_decimal_y_en_hexadecimal()
    {
        Assert.Equal("20 (0x14)", Multimedia.Describir(20u));
        Assert.Equal("10 (0xA)", Multimedia.Describir(10u)); // Igual que la vista previa de los cambios.
        Assert.Equal("4294967295 (0xFFFFFFFF)", Multimedia.Describir(0xFFFFFFFF));
        Assert.Equal("0 (0x0)", Multimedia.Describir(0u));
        Assert.Equal("(no existe)", Multimedia.Describir(null));
    }

    [Fact]
    public void ValorActual_lee_el_numero_sin_signo()
    {
        Assert.Equal(20u, Multimedia.ValorActual(reserva: true));
        Assert.Equal(10u, Multimedia.ValorActual(reserva: false));

        Windows.PonerValor(Mmcss, Red, unchecked((int)0xFFFFFFFF)); // El Registro lo devuelve como -1.
        Assert.Equal(4294967295u, Multimedia.ValorActual(reserva: false));

        Windows.BorrarValor(false, Ruta, Reserva);
        Assert.Null(Multimedia.ValorActual(reserva: true));
        Windows.PonerValor(Mmcss, Reserva, "20", RegistryValueKind.String); // Un número guardado como texto no vale.
        Assert.Null(Multimedia.ValorActual(reserva: true));
    }

    [Fact]
    public void Ninguna_opcion_pone_un_0_ni_borra_el_valor()
    {
        List<Ajuste> opciones = Multimedia.Opciones();

        Assert.Equal(4, opciones.Count);
        Assert.All(opciones, opcion =>
        {
            string objetivo = Assert.Single(opcion.Cambios).Objetivo;
            Assert.NotEqual("0", objetivo);
            Assert.NotEqual("(borrado)", objetivo); // Sin SystemResponsiveness, Windows podría apagar MMCSS.
        });
    }

    [Fact]
    public void Todas_las_opciones_dicen_que_ganas_que_pierdes_y_de_donde_sale()
    {
        List<Ajuste> opciones = Multimedia.Opciones();

        Assert.All(opciones, opcion =>
        {
            Assert.Equal((Multimedia.Numero, Perfil.Ninguno, true), (opcion.Modulo, opcion.Perfiles, opcion.Reinicio));
            Assert.False(string.IsNullOrWhiteSpace(opcion.Ganas));
            Assert.False(string.IsNullOrWhiteSpace(opcion.Pierdes));
            Assert.Contains("Microsoft", opcion.Fuente);
        });
        // Solo piden un «sí» aparte las que se salen de lo normal de Windows.
        bool[] conPregunta = [false, true, false, true];
        Assert.Equal(conPregunta, opciones.Select(opcion => opcion.Pregunta(DeMesa()) is not null));
    }

    [Fact]
    public void La_configuracion_rapida_lleva_una_sola_opcion_de_cada_valor()
    {
        List<Ajuste> opciones = Multimedia.Opciones();
        List<Ajuste> rapida = Multimedia.Rapida();

        string[] titulos = [opciones[0].Titulo, opciones[3].Titulo];
        Assert.Equal(titulos, rapida.Select(ajuste => ajuste.Titulo));
        string[] ids = [IdReserva, IdRed];
        Assert.Equal(ids, rapida.SelectMany(ajuste => ajuste.Cambios).Select(cambio => cambio.Id));
    }

    [Fact]
    public void No_esta_en_los_perfiles_ni_en_la_opcion_O()
    {
        List<string> ids = Catalogo.Ajustes(DeMesa()).SelectMany(ajuste => ajuste.Cambios).Select(cambio => cambio.Id).ToList();

        Assert.DoesNotContain(ids, id => id.Contains(Ruta, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("MULTIMEDIA (MMCSS): audio, vídeo y red", Catalogo.NombreDelModulo(Multimedia.Numero));
    }

    [Fact]
    public void Explica_lo_que_hace_Windows_con_los_numeros_que_no_son_lo_que_parecen()
    {
        Assert.Contains("usa el 20 %", Multimedia.QueHaceWindows(reserva: true, valor: 0u));
        Assert.Contains("usa el 20 %", Multimedia.QueHaceWindows(reserva: true, valor: 0xFFFFFFFF));
        Assert.Contains("apagado", Multimedia.QueHaceWindows(reserva: true, valor: 100u));
        Assert.Contains("usa el 10 %", Multimedia.QueHaceWindows(reserva: true, valor: 15u));
        Assert.Null(Multimedia.QueHaceWindows(reserva: true, valor: 20u));
        Assert.Null(Multimedia.QueHaceWindows(reserva: true, valor: 10u));

        Assert.Contains("con 10", Multimedia.QueHaceWindows(reserva: false, valor: null));
        Assert.Contains("Sin límite", Multimedia.QueHaceWindows(reserva: false, valor: 0xFFFFFFFF));
        Assert.Null(Multimedia.QueHaceWindows(reserva: false, valor: 10u));
        Assert.NotNull(Multimedia.QueHaceWindows(reserva: false, valor: 0u));
    }

    [Fact]
    public void El_menu_ensena_los_dos_valores_y_volver_no_cambia_nada()
    {
        Windows.PonerValor(Mmcss, Reserva, 0); // Lo dejó así una guía de Internet.
        Windows.PonerValor(Mmcss, Red, unchecked((int)0xFFFFFFFF));
        Escribir("0");

        string pantalla = Mirar(() => Multimedia.Menu(DeMesa(), reserva: true));

        Assert.Contains("SystemResponsiveness: 0 (0x0)", pantalla);
        Assert.Contains("NetworkThrottlingIndex: 4294967295 (0xFFFFFFFF)", pantalla);
        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void El_menu_avisa_si_el_valor_no_es_un_numero()
    {
        Windows.PonerValor(Mmcss, Red, "10", RegistryValueKind.String);
        Escribir("");

        string pantalla = Mirar(() => Multimedia.Menu(DeMesa(), reserva: false));

        Assert.Contains("NetworkThrottlingIndex: no es un número", pantalla);
        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void El_menu_de_la_red_pone_la_opcion_elegida()
    {
        Escribir("2", "S", "S"); // Sin límite, «¿Lo incluyo?» y «¿Aplico ahora…?».

        Multimedia.Menu(DeMesa(), reserva: false);

        Assert.Equal(-1, Windows.Valor(Mmcss, Red));
        Assert.Equal(20, Windows.Valor(Mmcss, Reserva));
    }

    [Fact]
    public void La_opcion_3_del_menu_pone_la_configuracion_rapida()
    {
        Windows.PonerValor(Mmcss, Reserva, 10);
        Escribir("3", "S", "S"); // «¿Lo incluyo?» solo lo pregunta la red; después, «¿Aplico ahora 2 cambios…?».

        Multimedia.Menu(DeMesa(), reserva: true);

        Assert.Equal(20, Windows.Valor(Mmcss, Reserva));
        Assert.Equal(-1, Windows.Valor(Mmcss, Red));
    }

    private static EntradaRespaldo Entrada(string id) => Respaldo.AbrirOCrear().Entradas.Single(e => e.Id == id);

    private static Resultado Revisar(string contestar)
    {
        Motor.PuntoResuelto = true;
        Escribir(contestar);
        return Revision.Ejecutar(DeMesa());
    }

    /// <summary>Busca en la lista de H el número de ese ajuste, como haría la persona, y lo deshace desde el menú.</summary>
    private static void Deshacer(string titulo)
    {
        ILookup<string, Conocido> conocidos = Catalogo.Conocidos(DeMesa());
        List<string> titulos = Respaldo.AbrirOCrear().Entradas
            .Select(entrada => conocidos.ParaDeshacer(entrada)!.Titulo)
            .Distinct()
            .ToList();
        int numero = titulos.IndexOf(titulo) + 1;
        Assert.NotEqual(0, numero);

        Escribir(numero.ToString(), "S", "", "0");
        Reversion.MenuDeshacerUno(DeMesa());
    }

    /// <summary>Lo que el programa escribe en la consola mientras hace eso.</summary>
    private static string Mirar(Action hacer)
    {
        var pantalla = new StringWriter();
        TextWriter consola = Console.Out;
        Console.SetOut(pantalla);
        try
        {
            hacer();
        }
        finally
        {
            Console.SetOut(consola);
        }
        return pantalla.ToString();
    }
}
