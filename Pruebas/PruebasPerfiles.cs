using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>Qué entra en cada perfil y cómo se adapta a cada equipo.</summary>
public sealed class PruebasPerfiles : PruebaSimulada
{
    private const string FrenoDeEnergia =
        @"registro:HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling|PowerThrottlingOff";

    [Fact]
    public void El_perfil_Gaming_entero_se_puede_revertir()
    {
        List<string> antes = Windows.Foto();
        Equipo equipo = DeMesa();
        ContestarSiATodo();

        // Sin limpiezas: esas sí borrarían archivos temporales del equipo donde se pasa la prueba.
        Assert.Equal(Resultado.Correcto,
            Motor.Ejecutar("Gaming", Catalogo.DelPerfil(Perfil.Gaming, equipo), [], equipo));
        Assert.False(Windows.CompresionDeMemoria);
        Assert.NotEqual(WindowsSimulado.PlanEquilibrado, Windows.PlanActivo());
        Assert.Equal(TipoInicio.Deshabilitado, Windows.Servicio("WSAIFabricSvc").Inicio);
        Assert.Equal("VRROptimizeEnable=0;SwapEffectUpgradeEnable=1;",
            Windows.Valor(Graficos, "DirectXUserGlobalSettings"));

        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(equipo));
        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void El_perfil_Seguro_no_toca_la_energia_ni_los_juegos()
    {
        List<string> ids = Ids(Catalogo.DelPerfil(Perfil.Seguro, DeMesa()));

        string[] soloGaming =
        [
            "energia:plan", "memoria:compresion", "PowerThrottlingOff", "Win32PrioritySeparation", "HwSchMode",
            "GameDVR", "GameBar", "DirectXUserGlobalSettings",
        ];
        Assert.DoesNotContain(ids, id => soloGaming.Any(id.Contains));
    }

    [Fact]
    public void Ningun_perfil_toca_MPO()
    {
        List<string> ids = Ids(Catalogo.DelPerfil(Perfil.Ambos, DeMesa()));

        Assert.DoesNotContain(ids, id => id.Contains("OverlayTestMode") || id.Contains("DisableOverlays"));
    }

    [Fact]
    public void Lo_prohibido_no_esta_en_el_programa()
    {
        string[] prohibido =
        [
            "CDPSvc", "CDPUserSvc", "MSISupported", "Windows Defender", "SmartScreen", "WindowsUpdate", "wuauserv",
            "PagingFiles",
        ];

        Assert.DoesNotContain(Catalogo.PorId(DeMesa()).Keys, id => prohibido.Any(id.Contains));
    }

    [Theory]
    [InlineData(8, false)]
    [InlineData(12, false)]
    [InlineData(16, true)]
    [InlineData(32, true)]
    public void La_compresion_de_memoria_solo_se_ofrece_desde_16_GB(double ram, bool seOfrece)
    {
        var equipo = new Equipo { RamInstaladaGb = ram };
        Ajuste ajuste = Buscar(equipo, "memoria:compresion");

        Assert.Equal(seOfrece, ajuste.Bloqueo(equipo) is null);
        Assert.NotNull(ajuste.Pregunta(equipo));
    }

    [Fact]
    public void El_freno_de_energia_solo_pide_confirmacion_en_portatiles()
    {
        Assert.NotNull(Buscar(Portatil(), FrenoDeEnergia).Pregunta(Portatil()));
        Assert.Null(Buscar(DeMesa(), FrenoDeEnergia).Pregunta(DeMesa()));
    }

    [Fact]
    public void El_plan_de_energia_se_adapta_al_equipo()
    {
        Ajuste deMesa = Buscar(DeMesa(), "energia:plan");
        Ajuste portatil = Buscar(Portatil(), "energia:plan");

        Assert.Null(deMesa.Pregunta(DeMesa()));
        Assert.Contains("S0", portatil.Pregunta(Portatil()));
        Assert.Equal("Máximo rendimiento", Objetivo(deMesa));
        Assert.Equal("Alto rendimiento", Objetivo(portatil));
    }

    [Fact]
    public void ReTrim_solo_se_ofrece_si_hay_un_SSD()
    {
        Assert.Single(PrepararReTrim(TipoDisco.Ssd));
        Assert.Empty(PrepararReTrim(TipoDisco.Hdd));
        Assert.Empty(PrepararReTrim(TipoDisco.Desconocido));
    }

    private static List<string> PrepararReTrim(TipoDisco disco) =>
        Modulo6Almacenamiento.Limpiezas(new Equipo { Disco = disco }).Single(a => a.Titulo.Contains("ReTrim")).Preparar();

    private static string Objetivo(Ajuste ajuste) => ajuste.Cambios[0].DescribirObjetivo(ajuste.Cambios[0].Capturar());

    private static Ajuste Buscar(Equipo equipo, string id) =>
        Catalogo.Ajustes(equipo).Single(ajuste => ajuste.Cambios.Any(cambio => cambio.Id == id));

    private static List<string> Ids(List<Ajuste> ajustes) =>
        ajustes.SelectMany(ajuste => ajuste.Cambios).Select(cambio => cambio.Id).ToList();

    private static void ContestarSiATodo()
    {
        Consola.Desatendida = false;
        Console.SetIn(new StringReader(string.Concat(Enumerable.Repeat("S\n", 100))));
    }
}
