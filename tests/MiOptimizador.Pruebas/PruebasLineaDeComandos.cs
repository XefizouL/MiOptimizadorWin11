using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>Las opciones sin menú, de principio a fin, sobre el Windows simulado.</summary>
public sealed class PruebasLineaDeComandos : PruebaSimulada
{
    [Fact]
    public void Simular_no_cambia_nada()
    {
        List<string> antes = Windows.Foto();

        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--simular"], DeMesa));

        Assert.Empty(Windows.Sucesos);
        Assert.Equal(antes, Windows.Foto());
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void Estado_no_cambia_nada()
    {
        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--estado"], DeMesa));
        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--revisar"], DeMesa)); // Sin respaldo no hay qué revisar.

        Assert.Empty(Windows.Sucesos);
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void Seguridad_solo_mira_y_termina_bien_aunque_encuentre_riesgos()
    {
        IFuentesSeguridad antes = Auditoria.Fuentes;
        Auditoria.Fuentes = new FuentesSeguridadSimuladas();
        try
        {
            Windows.PonerValor(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA", 0); // Un riesgo de verdad.
            List<string> foto = Windows.Foto();

            Resultado resultado = LineaDeComandos.Ejecutar(["--seguridad"],
                () => throw new InvalidOperationException("La auditoría no necesita analizar el equipo."));

            Assert.Equal(Resultado.Correcto, resultado);
            Assert.True(Auditoria.Revisar().Rojos > 0);
            Assert.Empty(Windows.Sucesos);
            Assert.Equal(foto, Windows.Foto());
            Assert.False(Respaldo.Existe);
        }
        finally
        {
            Auditoria.Fuentes = antes;
        }
    }

    [Fact]
    public void Aplicar_y_revertir_deja_todo_como_estaba()
    {
        List<string> antes = Windows.Foto();

        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa));
        Assert.Equal(TipoInicio.Deshabilitado, Windows.Servicio("DiagTrack").Inicio);
        Assert.False(Windows.Servicio("DiagTrack").EnMarcha);
        Assert.False(Windows.Tarea(Compatibilidad));
        Assert.Equal(0, Windows.Valor(Dsh, "AllowNewsAndInterests"));
        Assert.Equal("10", Windows.Valor(@"HKCU\Control Panel\Desktop", "MenuShowDelay"));
        Assert.True(Respaldo.Existe);

        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--revertir"], DeMesa));
        Assert.Equal(antes, Windows.Foto());
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void Antes_del_primer_cambio_ya_hay_punto_de_restauracion_y_respaldo()
    {
        bool? todoListo = null;
        Windows.AntesDeCambiar = suceso =>
        {
            if (suceso.Contains("SystemRestore") || suceso == "punto de restauración") return;
            todoListo ??= Windows.Sucesos.Contains("punto de restauración") && Respaldo.Existe;
        };

        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);

        Assert.True(todoListo);
    }

    [Fact]
    public void Lo_que_Windows_protege_se_avisa_y_no_estorba_al_revertir()
    {
        Windows.Protegidos.Add($"{Buscador}|IsDynamicSearchBoxEnabled");
        List<string> antes = Windows.Foto();

        Assert.Equal(Resultado.ConAvisos, LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa));
        Assert.Equal(0, Windows.Valor(Avanzado, "ShowCopilotButton")); // El resto se ha aplicado igualmente.

        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--revertir"], DeMesa));
        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void Si_Windows_protege_los_Widgets_no_lo_intenta_y_hace_lo_demas()
    {
        Windows.PonerServicio("UCPD", new EstadoServicio(Inicio: 1, Retrasado: false, EnMarcha: true));
        Windows.Protegidos.Add($"{Dsh}|AllowNewsAndInterests");
        List<string> antes = Windows.Foto();

        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa));
        Assert.DoesNotContain(Windows.Sucesos, suceso => suceso.Contains(Dsh));
        Assert.Equal(0, Windows.Valor(Avanzado, "ShowCopilotButton"));

        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--revertir"], DeMesa));
        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void Sin_nadie_delante_no_hace_lo_que_pide_confirmacion()
    {
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);

        Assert.Equal(TipoInicio.Manual, Windows.Servicio("WSAIFabricSvc").Inicio);
        Assert.Null(Windows.Valor(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "AllowRecallEnablement"));
        Assert.Null(Windows.Valor(
            @"HKCU\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled"));
        Assert.DoesNotContain("quitar apps", Windows.Sucesos);
    }

    [Fact]
    public void Si_la_proteccion_del_sistema_esta_apagada_la_enciende()
    {
        Windows.ProteccionDelSistema = false;

        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa));

        Assert.Contains("punto de restauración", Windows.Sucesos);
    }

    [Fact]
    public void Sin_punto_de_restauracion_no_cambia_ningun_ajuste()
    {
        Windows.SePuedenCrearPuntos = false;
        List<string> antes = Windows.Foto();

        Assert.Equal(Resultado.NoSeHaHecho, LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa));

        Assert.Equal(antes, Windows.Foto());
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void En_Windows_Server_se_niega_sin_tocar_nada()
    {
        Assert.Equal(Resultado.NoSeHaHecho, LineaDeComandos.Ejecutar(["--aplicar-seguro"], Servidor));

        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Revertir_sin_respaldo_no_es_un_error()
    {
        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--revertir"], DeMesa));

        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Licencias_solo_ensena_el_texto()
    {
        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--licencias"], DeMesa));

        Assert.Empty(Windows.Sucesos);
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void Una_opcion_desconocida_no_hace_nada()
    {
        Assert.Equal(Resultado.OpcionDesconocida, LineaDeComandos.Ejecutar(["--aplicar"], DeMesa));
        Assert.Equal(Resultado.OpcionDesconocida, LineaDeComandos.Ejecutar(["--simular", "--revertir"], DeMesa));

        Assert.Empty(Windows.Sucesos);
    }
}
