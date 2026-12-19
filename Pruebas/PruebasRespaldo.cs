using System.Globalization;
using Microsoft.Win32;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>El respaldo guarda lo justo para volver atrás y no se fía de archivos dañados o ajenos.</summary>
public sealed class PruebasRespaldo : PruebaSimulada
{
    [Fact]
    public void Apunta_lo_que_habia_y_lo_que_no_existia()
    {
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        IReadOnlyList<EntradaRespaldo> entradas = Respaldo.AbrirOCrear().Entradas;

        EntradaRespaldo existia = entradas.Single(e => e.Id.EndsWith("|ShowCopilotButton", StringComparison.Ordinal));
        Assert.True(existia.Existia);
        Assert.Equal("1", existia.Valor);

        EntradaRespaldo noExistia = entradas.Single(e => e.Id.EndsWith("|AllowNewsAndInterests", StringComparison.Ordinal));
        Assert.False(noExistia.Existia);
        Assert.Equal(@"SOFTWARE\Policies\Microsoft\Dsh", Assert.Single(noExistia.ClavesQueNoExistian ?? []));
    }

    [Fact]
    public void Aplicar_dos_veces_conserva_el_primer_original()
    {
        List<string> antes = Windows.Foto();
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        Windows.PonerValor(Avanzado, "ShowCopilotButton", 5); // Otro programa lo cambia entre medias.

        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        LineaDeComandos.Ejecutar(["--revertir"], DeMesa);

        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void Repetir_un_perfil_no_cambia_nada_ni_crea_otro_punto_de_restauracion()
    {
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        List<string> trasLaPrimera = Windows.Foto();
        Windows.Sucesos.Clear();
        Motor.PuntoResuelto = false; // Como si se cerrara el programa y se abriera otra vez.

        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa));

        Assert.Empty(Windows.Sucesos);
        Assert.Equal(trasLaPrimera, Windows.Foto());
    }

    [Fact]
    public void Un_respaldo_danado_no_se_usa_ni_se_pisa()
    {
        File.WriteAllText(Rutas.ArchivoRespaldo, "{ esto no es un respaldo");

        Assert.Equal(Resultado.NoSeHaHecho, LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa));
        Assert.Equal(Resultado.NoSeHaHecho, LineaDeComandos.Ejecutar(["--revertir"], DeMesa));

        Assert.Empty(Windows.Sucesos);
        Assert.Equal("{ esto no es un respaldo", File.ReadAllText(Rutas.ArchivoRespaldo));
    }

    [Fact]
    public void Un_respaldo_de_otro_ordenador_no_se_usa()
    {
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        Windows.PonerValor(@"HKLM\SOFTWARE\Microsoft\Cryptography", "MachineGuid", "otro equipo", RegistryValueKind.String);
        List<string> antes = Windows.Foto();

        Assert.Equal(Resultado.NoSeHaHecho, LineaDeComandos.Ejecutar(["--revertir"], DeMesa));

        Assert.Equal(antes, Windows.Foto());
        Assert.True(Respaldo.Existe);
    }

    [Fact]
    public void Revertir_respeta_las_otras_opciones_graficas()
    {
        var cambio = new CambioJuegosEnVentana();
        EntradaRespaldo original = cambio.Capturar();
        cambio.Aplicar(original);
        Windows.PonerValor(Graficos, "DirectXUserGlobalSettings",
            "VRROptimizeEnable=1;SwapEffectUpgradeEnable=1;", RegistryValueKind.String); // La persona cambia otra opción.

        cambio.Restaurar(original);

        Assert.Equal("VRROptimizeEnable=1;", Windows.Valor(Graficos, "DirectXUserGlobalSettings"));
    }

    [Theory]
    [InlineData(0x80000002, false)] // Lo decide Windows: se anota.
    [InlineData(0x80000003, true)] // Lo decide Windows: no se anota.
    [InlineData(0x80000000, false)]
    [InlineData(0x80000001, true)]
    public void Entiende_como_guarda_Windows_el_ultimo_acceso(uint valor, bool yaEstaba)
    {
        Windows.PonerValor(Disco, "NtfsDisableLastAccessUpdate", unchecked((int)valor));
        var cambio = new CambioUltimoAcceso();

        EntradaRespaldo actual = cambio.Capturar();

        Assert.Equal(valor.ToString(CultureInfo.InvariantCulture), actual.Valor);
        Assert.Equal(yaEstaba, cambio.YaAplicado(actual));
    }

    [Fact]
    public void Cualquier_tipo_de_valor_vuelve_igual()
    {
        Comprobar(unchecked((int)0xFFFFFFFE), RegistryValueKind.DWord);
        Comprobar(long.MinValue, RegistryValueKind.QWord);
        Comprobar(@"%TEMP%\ñandú", RegistryValueKind.ExpandString);
        Comprobar(new[] { "uno", "", "dos;tres" }, RegistryValueKind.MultiString);
        Comprobar(new byte[] { 0, 255, 16 }, RegistryValueKind.Binary);

        static void Comprobar(object valor, RegistryValueKind tipo) =>
            Assert.Equal(valor, ValorRegistro.DeTexto(ValorRegistro.ATexto(valor, tipo), tipo));
    }
}
