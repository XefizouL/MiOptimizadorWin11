using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>El escáner reparte los procesos de WebView2 entre las apps que los usan.</summary>
public sealed class PruebasProcesos
{
    private const string WebView2 = "msedgewebview2.exe";

    // Los números de proceso de Windows son múltiplos de 4: con impares no se confunden con los de verdad.
    private readonly ProcesoInfo _explorador = Proceso(11, 1, "explorer.exe", Rutas.Windows + @"\explorer.exe", 100);

    [Fact]
    public void WebView2_se_suma_a_la_app_que_lo_abre()
    {
        List<GrupoApp> apps = Procesos.Agrupar(
        [
            _explorador,
            Proceso(21, 11, "correo.exe", @"C:\Apps\correo.exe", 50),
            Proceso(23, 21, WebView2, @"C:\Edge\" + WebView2, 200),
            Proceso(25, 23, WebView2, @"C:\Edge\" + WebView2, 300),
            Proceso(31, 11, "musica.exe", @"C:\Apps\musica.exe", 70),
            Proceso(33, 31, WebView2, @"C:\Edge\" + WebView2, 80),
        ]);

        GrupoApp correo = apps.Single(app => app.Ejecutable == "correo.exe");
        Assert.Equal((2, 500L, 550L), (correo.CuantosWebView2, correo.BytesWebView2, correo.Bytes));
        Assert.Equal(1, apps.Single(app => app.Ejecutable == "musica.exe").CuantosWebView2);
        Assert.DoesNotContain(apps, app => app.Ejecutable == WebView2);
        Assert.Equal("correo.exe", apps[0].Ejecutable); // Ordenadas de más a menos memoria.
    }

    [Fact]
    public void Si_lo_abre_Windows_se_mira_para_que_app_es()
    {
        ProcesoInfo servicio = Proceso(13, 1, "svchost.exe", Rutas.System32 + @"\svchost.exe", 10);
        ProcesoInfo webView = Proceso(41, 13, WebView2, @"C:\Edge\" + WebView2, 90);
        webView.LineaDeComandos = @"""C:\Edge\msedgewebview2.exe"" --webview-exe-name=notas.exe --lang=es";

        List<GrupoApp> apps = Procesos.Agrupar([servicio, webView]);

        Assert.Equal(90, apps.Single(app => app.Ejecutable == "notas.exe").BytesWebView2);
    }

    [Fact]
    public void Un_padre_mas_nuevo_que_el_hijo_no_es_su_padre()
    {
        // Windows reutiliza los números de proceso cuando el padre original ya se ha cerrado.
        ProcesoInfo impostor = Proceso(91, 11, "impostor.exe", @"C:\Apps\impostor.exe", 10);
        ProcesoInfo huerfano = Proceso(51, 91, "huerfano.exe", @"C:\Apps\huerfano.exe", 10);

        List<GrupoApp> apps = Procesos.Agrupar([_explorador, impostor, huerfano]);

        Assert.Contains(apps, app => app.Ejecutable == "huerfano.exe");
    }

    /// <summary>La hora de creación es el propio número: a más número, más nuevo.</summary>
    private static ProcesoInfo Proceso(uint pid, uint padre, string nombre, string ruta, long bytes) => new()
    {
        Pid = pid,
        PidPadre = padre,
        Nombre = nombre,
        Ruta = ruta,
        Bytes = bytes,
        Creacion = pid,
    };
}
