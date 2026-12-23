using System.Text.RegularExpressions;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>Opcionales de riesgo, revisar lo que ha cambiado Windows y deshacer un solo ajuste.</summary>
public sealed class PruebasRevision : PruebaSimulada
{
    private const string Ventanas = @"HKLM\SOFTWARE\Microsoft\Windows\Dwm";
    private const string Sensor = @"HKCU\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy";

    [Fact]
    public void SysMain_y_Prefetch_se_apagan_y_vuelven_a_como_estaban()
    {
        List<string> antes = Windows.Foto();

        Aplicar(Opcionales.Ajustes(), DeMesa());

        Assert.Equal(new EstadoServicio(TipoInicio.Deshabilitado, Retrasado: false, EnMarcha: false), Windows.Servicio("SysMain"));
        Assert.Equal(0, Windows.Valor(Prefetch, "EnablePrefetcher"));
        IReadOnlyList<EntradaRespaldo> entradas = Respaldo.AbrirOCrear().Entradas;
        EntradaRespaldo sysMain = entradas.Single(e => e.Id == "servicio:SysMain");
        Assert.Equal((TipoInicio.Automatico, true), (sysMain.InicioServicio, sysMain.EstabaEnMarcha));
        Assert.Equal("3", entradas.Single(e => e.Id.EndsWith("|EnablePrefetcher", StringComparison.Ordinal)).Valor);

        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void Los_opcionales_no_se_ponen_si_no_se_contesta_que_si()
    {
        Escribir("", ""); // Intro en las dos preguntas.

        Opcionales.Menu(DeMesa());

        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Con_SysMain_apagado_no_se_guarda_una_compresion_falsa()
    {
        Aplicar([Opcionales.Ajustes()[0]], DeMesa());
        Ajuste compresion = Catalogo.Ajustes(DeMesa()).Single(a => a.Cambios[0] is CambioCompresionMemoria);

        Assert.NotNull(compresion.Bloqueo(DeMesa()));
        Assert.False(compresion.Cambios[0].Capturar().Existia);
    }

    [Fact]
    public void Gaming_y_opcionales_juntos_se_revierten_enteros()
    {
        List<string> antes = Windows.Foto();
        Aplicar(Catalogo.DelPerfil(Perfil.Gaming, DeMesa()), DeMesa());
        Aplicar(Opcionales.Ajustes(), DeMesa());
        Assert.False(Windows.CompresionDeMemoria);

        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));

        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void Revisar_encuentra_lo_que_ha_vuelto_y_repone_solo_eso()
    {
        List<string> original = Windows.Foto();
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        Aplicar(Opcionales.Ajustes(), DeMesa());
        List<string> aplicado = Windows.Foto();
        Assert.Equal(Resultado.Correcto, Revisar(contestar: ""));

        // Una actualización de Windows vuelve a encender cosas.
        Windows.PonerServicio("SysMain", new EstadoServicio(TipoInicio.Automatico, Retrasado: false, EnMarcha: true));
        Windows.PonerValor(Prefetch, "EnablePrefetcher", 3);
        Windows.PonerTarea(Compatibilidad, habilitada: true);
        Windows.BorrarValor(false, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled");
        Windows.Sucesos.Clear();

        Assert.Equal(Resultado.HayCambios, Revisar(contestar: "N"));
        Assert.Empty(Windows.Sucesos);

        Assert.Equal(Resultado.Correcto, Revisar(contestar: "S"));
        string[] esperado =
        [
            $"escribir {Edge}|StartupBoostEnabled",
            $"escribir {Prefetch}|EnablePrefetcher",
            "inicio de SysMain = 4",
            "detener SysMain",
            $"tarea {Compatibilidad} = False",
        ];
        Assert.Equal(esperado.Order(), Windows.Sucesos.Order());
        Assert.Equal(aplicado, Windows.Foto());
        Assert.Equal(Resultado.Correcto, Revisar(contestar: ""));

        ContestarSiATodo();
        Reversion.Ejecutar(DeMesa()); // Los originales siguen siendo los primeros.
        Assert.Equal(original, Windows.Foto());
    }

    [Fact]
    public void Sin_nadie_delante_revisar_solo_mira()
    {
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        Windows.PonerTarea(Compatibilidad, habilitada: true);
        Windows.Sucesos.Clear();

        Console.SetIn(new StringReader(""));
        Assert.Equal(Resultado.HayCambios, LineaDeComandos.Ejecutar(["--revisar"], DeMesa));

        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Lo_que_Windows_nunca_dejo_cambiar_no_cuenta_como_perdido()
    {
        Windows.Protegidos.Add($"{Buscador}|IsDynamicSearchBoxEnabled");
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);

        Revision.Informe informe = Revision.Comparar(Respaldo.AbrirOCrear(), DeMesa());

        Assert.Empty(informe.Perdidos);
        Assert.Contains(informe.Notas, nota => nota.Contains("IsDynamicSearchBoxEnabled"));
    }

    [Fact]
    public void Entiende_un_respaldo_de_la_version_1_0()
    {
        List<string> original = Windows.Foto();
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        Aplicar([Modulo5Juegos.OpcionesMpo()[1]], DeMesa());
        DejarElRespaldoComoLaVersion1_0();

        Windows.PonerTarea(Compatibilidad, habilitada: true);
        Windows.BorrarValor(false, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode");
        Revision.Informe informe = Revision.Comparar(Respaldo.AbrirOCrear(), DeMesa());

        Assert.Equal($"tarea:{Compatibilidad}", Assert.Single(informe.Perdidos).Conocido.Cambio.Id);
        Assert.Contains(informe.Notas, nota => nota.Contains("OverlayTestMode")); // No se sabe cuál de las tres opciones era.
        Reversion.Ejecutar(DeMesa());
        Assert.Equal(original, Windows.Foto());
    }

    [Fact]
    public void La_opcion_de_MPO_que_se_repone_es_la_que_se_eligio()
    {
        Aplicar([Modulo5Juegos.OpcionesMpo()[1]], DeMesa());
        Windows.BorrarValor(false, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode");

        Assert.Equal(Resultado.Correcto, Revisar(contestar: "S"));

        Assert.Equal(5, Windows.Valor(Ventanas, "OverlayTestMode"));
    }

    [Fact]
    public void Si_se_cambia_de_opcion_de_MPO_vale_la_ultima()
    {
        Aplicar([Modulo5Juegos.OpcionesMpo()[1]], DeMesa());
        Windows.BorrarValor(false, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode");
        Aplicar([Modulo5Juegos.OpcionesMpo()[0]], DeMesa()); // «Por defecto»: ya está así, pero lo ha elegido la persona.

        Assert.Equal(Resultado.Correcto, Revisar(contestar: "S"));

        Assert.Null(Windows.Valor(Ventanas, "OverlayTestMode"));
    }

    [Fact]
    public void Lo_que_no_se_pudo_cambiar_se_deja_como_lo_haya_puesto_la_persona()
    {
        Windows.Protegidos.Add($"{Buscador}|IsDynamicSearchBoxEnabled");
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        Windows.PonerValor(Buscador, "IsDynamicSearchBoxEnabled", 0); // Lo apaga ella en Configuración.

        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--revertir"], DeMesa));

        Assert.Equal(0, Windows.Valor(Buscador, "IsDynamicSearchBoxEnabled"));
        Assert.False(Respaldo.Existe); // No se queda pendiente para siempre.
    }

    [Fact]
    public void Si_se_corta_al_repetir_lo_que_antes_no_se_pudo_tambien_se_revierte()
    {
        List<string> original = Windows.Foto();
        Windows.Protegidos.Add($"{Buscador}|IsDynamicSearchBoxEnabled");
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        Windows.Protegidos.Clear();

        // Ahora Windows sí deja, pero la ventana se cierra antes de apuntar el resultado.
        Cambio cambio = Catalogo.Ajustes(DeMesa())
            .SelectMany(ajuste => ajuste.Cambios)
            .Single(c => c.Id.EndsWith("|IsDynamicSearchBoxEnabled", StringComparison.Ordinal));
        EntradaRespaldo actual = cambio.Capturar();
        Respaldo.AbrirOCrear().GuardarOriginales([actual]);
        cambio.Aplicar(actual);

        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(original, Windows.Foto());
    }

    [Fact]
    public void Si_no_se_puede_reponer_no_se_pierde_el_original()
    {
        List<string> original = Windows.Foto();
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        DejarElRespaldoComoLaVersion1_0(); // Se aplicó, pero no consta.
        Windows.PonerValor(Buscador, "IsDynamicSearchBoxEnabled", 2);
        Windows.Protegidos.Add($"{Buscador}|IsDynamicSearchBoxEnabled");
        Assert.Equal(Resultado.ConAvisos, Revisar(contestar: "S"));
        Windows.Protegidos.Clear();

        ContestarSiATodo();
        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(original, Windows.Foto());
    }

    [Fact]
    public void Si_el_plan_de_energia_se_crea_pero_no_se_activa_al_revertir_no_queda_la_copia()
    {
        List<string> original = Windows.Foto();
        Windows.AntesDeCambiar = suceso =>
        {
            if (suceso.StartsWith("activar el plan", StringComparison.Ordinal)) throw new InvalidOperationException("Windows no deja");
        };
        ContestarSiATodo();
        Assert.Equal(Resultado.ConAvisos, Motor.Ejecutar("Prueba", Catalogo.DelModulo(4, DeMesa()), [], DeMesa()));
        Windows.AntesDeCambiar = null;
        Windows.Activar(WindowsSimulado.PlanAltoRendimiento); // Lo cambia la persona.

        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(original, Windows.Foto());
    }

    [Fact]
    public void La_compresion_se_puede_deshacer_aunque_SysMain_este_apagado()
    {
        Aplicar(Catalogo.DelPerfil(Perfil.Gaming, DeMesa()), DeMesa());
        Aplicar([Opcionales.Ajustes()[0]], DeMesa());

        Deshacer("Desactivar la compresión de memoria");

        Assert.True(Windows.CompresionDeMemoria);
        Assert.DoesNotContain(Respaldo.AbrirOCrear().Entradas, e => e.Id == "memoria:compresion");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void El_limite_de_OneDrive_se_queda_mientras_lo_use_el_Sensor_de_otra_cuenta(bool existeLaOtra)
    {
        const string normas = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\StorageSense";
        Aplicar(Catalogo.DelModulo(6, DeMesa()), DeMesa());
        EntradaRespaldo suyo = Respaldo.AbrirOCrear().Entradas.Single(e => e.Id.EndsWith("StoragePolicy|01", StringComparison.Ordinal));
        Respaldo.AbrirOCrear().GuardarOriginales([new EntradaRespaldo { Id = suyo.Id, Tipo = suyo.Tipo, UsuarioSid = "S-1-5-21-otra" }]);
        if (existeLaOtra)
            Windows.PonerValor(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\S-1-5-21-otra", "State", 0);

        Assert.Equal(existeLaOtra ? Resultado.ConAvisos : Resultado.Correcto, Reversion.Ejecutar(DeMesa()));

        Assert.Null(Windows.Valor(Sensor, "01")); // El de esta cuenta se deshace siempre.
        Assert.Equal(existeLaOtra ? 0 : null, Windows.Valor(normas, "ConfigStorageSenseCloudContentDehydrationThreshold"));
        Assert.Equal(existeLaOtra, Respaldo.Existe); // Lo de una cuenta borrada no se queda pendiente para siempre.
    }

    [Fact]
    public void Si_no_se_puede_saber_si_un_ajuste_conviene_se_salta_y_se_sigue()
    {
        Ajuste otro = Opcionales.Ajustes()[1];
        var raro = new Ajuste
        {
            Modulo = otro.Modulo,
            Titulo = "Raro",
            Explicacion = "",
            Perfiles = Perfil.Ninguno,
            Bloqueo = _ => throw new InvalidOperationException("Windows no contesta"),
            Cambios = [new CambioServicio("DiagTrack")],
        };

        Aplicar([raro, otro], DeMesa());

        Assert.Equal(TipoInicio.Automatico, Windows.Servicio("DiagTrack").Inicio);
        Assert.Equal(0, Windows.Valor(Prefetch, "EnablePrefetcher"));
    }

    [Fact]
    public void Deshacer_uno_solo_deja_los_demas_puestos()
    {
        LineaDeComandos.Ejecutar(["--aplicar-seguro"], DeMesa);
        int guardados = Respaldo.AbrirOCrear().Entradas.Count;

        Deshacer("Quitar publicidad y sugerencias");

        Assert.Equal(1, Windows.Valor(Publicidad, "SilentInstalledAppsEnabled"));
        Assert.Equal(1, Windows.Valor(Avanzado, "ShowSyncProviderNotifications"));
        Assert.Equal(0, Windows.Valor(Avanzado, "ShowCopilotButton")); // De otro ajuste: sigue puesto.
        Assert.Equal(TipoInicio.Deshabilitado, Windows.Servicio("DiagTrack").Inicio);
        Assert.InRange(Respaldo.AbrirOCrear().Entradas.Count, 1, guardados - 1);
        Assert.Equal(Resultado.Correcto, Revisar(contestar: "")); // Lo deshecho a propósito no se reclama.
    }

    [Fact]
    public void El_Sensor_de_almacenamiento_se_deshace_entero()
    {
        Aplicar(Catalogo.DelModulo(6, DeMesa()), DeMesa());
        Assert.Equal(1, Windows.Valor(Sensor, "01"));

        Deshacer("Sensor de almacenamiento");

        // Si solo se quitaran los límites, el Sensor encendido vaciaría la papelera.
        Assert.Null(Windows.Valor(Sensor, "01"));
        Assert.Null(Windows.Valor(Sensor, "08"));
        Assert.Equal("10", Windows.Valor(@"HKCU\Control Panel\Desktop", "MenuShowDelay"));
    }

    [Fact]
    public void Deshacer_el_ultimo_archiva_el_respaldo()
    {
        List<string> original = Windows.Foto();
        Aplicar(Opcionales.Ajustes(), DeMesa());

        Deshacer("Desactivar SysMain");
        Assert.True(Respaldo.Existe);
        Deshacer("Desactivar Prefetch");

        Assert.False(Respaldo.Existe);
        Assert.Equal(original, Windows.Foto());
    }

    /// <summary>Aquella versión no apuntaba ni qué se puso ni si se pudo.</summary>
    private static void DejarElRespaldoComoLaVersion1_0()
    {
        string json = File.ReadAllText(Rutas.ArchivoRespaldo);
        File.WriteAllText(Rutas.ArchivoRespaldo, Regex.Replace(json, """,\s*"(Aplicado|Objetivo)": ("[^"]*"|true|false)""", ""));
        Assert.All(Respaldo.AbrirOCrear().Entradas, e => Assert.True(e is { Aplicado: null, Objetivo: null }));
    }

    private static Resultado Revisar(string contestar)
    {
        Motor.PuntoResuelto = true;
        Escribir(contestar);
        return Revision.Ejecutar(DeMesa());
    }

    /// <summary>Busca en la lista el número de ese ajuste, como haría la persona, y lo deshace desde el menú.</summary>
    private static void Deshacer(string titulo)
    {
        ILookup<string, Conocido> conocidos = Catalogo.Conocidos(DeMesa());
        List<string> titulos = Respaldo.AbrirOCrear().Entradas
            .Select(entrada => conocidos.ParaDeshacer(entrada)!.Titulo)
            .Distinct()
            .ToList();
        int numero = titulos.FindIndex(t => t.StartsWith(titulo, StringComparison.Ordinal)) + 1;
        Assert.NotEqual(0, numero);

        Escribir(numero.ToString(), "S", "", "0");
        Reversion.MenuDeshacerUno(DeMesa());
    }
}
