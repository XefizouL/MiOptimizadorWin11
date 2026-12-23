using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>Las licencias de las piezas de otros van dentro del motor, y por tanto dentro de los dos .exe.</summary>
public sealed class PruebasLicencias
{
    [Fact]
    public void Los_exe_llevan_dentro_el_aviso_de_cada_licencia()
    {
        string texto = Licencias.Texto;

        // Comparación exacta, carácter a carácter (con la del idioma, un carácter invisible «aparece» en cualquier texto).
        Assert.Contains("WPF-UI", texto, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) 2021-2025 Leszek Pomianowski and WPF UI Contributors", texto, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) .NET Foundation and Contributors", texto, StringComparison.Ordinal);
        Assert.Contains("The above copyright notice and this permission notice shall be included", texto,
            StringComparison.Ordinal);
        Assert.DoesNotContain("No se han podido leer", texto, StringComparison.Ordinal);
    }
}
