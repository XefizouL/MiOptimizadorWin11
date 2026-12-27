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

    [Fact]
    public void Los_exe_llevan_dentro_la_licencia_del_programa()
    {
        string texto = Licencias.Texto;

        // La licencia PolyForm Noncommercial pide que quien reparta el programa dé también sus términos, o su
        // enlace, y las líneas «Required Notice:». Así van dentro de cada copia del .exe.
        Assert.Contains("PolyForm Noncommercial 1.0.0", texto, StringComparison.Ordinal);
        Assert.Contains("https://polyformproject.org/licenses/noncommercial/1.0.0", texto, StringComparison.Ordinal);
        Assert.Contains("Required Notice: Copyright 2026 XefizouL (https://github.com/XefizouL/MiOptimizadorWin11)", texto,
            StringComparison.Ordinal);
        Assert.DoesNotContain("tiene [licencia MIT]", texto, StringComparison.Ordinal);
    }
}
