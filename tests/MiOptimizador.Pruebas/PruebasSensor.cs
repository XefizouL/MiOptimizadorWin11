using System.Text.RegularExpressions;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>
/// «Encender el Sensor de almacenamiento para los temporales» respeta lo que ya tenía la persona: si el Sensor ya estaba
/// encendido no se toca, y la frecuencia (el valor 2048) solo se pone si no había ninguna. Lo que encendió este programa,
/// también con las versiones 1.x, se sigue viendo como ya aplicado y se revierte igual que antes.
/// </summary>
public sealed class PruebasSensor : PruebaSimulada
{
    private const string Sensor = @"HKCU\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy";

    /// <summary>La misma clave sin el «HKCU\» de delante, como la escriben los módulos.</summary>
    private const string RutaSensor = @"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy";

    [Fact]
    public void Con_el_Sensor_apagado_y_sin_frecuencia_lo_pone_una_vez_al_mes()
    {
        List<string> original = Windows.Foto();

        // La vista previa enseña los tres cambios: la frecuencia no existe, así que se pone una vez al mes.
        AjustePrevisto previsto = Assert.Single(Motor.Preparar("Prueba", [Encender()], [], DeMesa()).Ajustes);
        Assert.Equal(new CambioPrevisto($"{Sensor} → 2048", "(no existe)", "30 (0x1E)"), previsto.Cambios[2]);
        Aplicar([Encender()], DeMesa());

        Assert.Equal(1, Windows.Valor(Sensor, "01"));
        Assert.Equal(1, Windows.Valor(Sensor, "04"));
        Assert.Equal(30, Windows.Valor(Sensor, "2048"));
        Assert.True(Guardada("2048") is { Existia: false, Aplicado: true, Objetivo: "30" }); // No existía: al revertir se borra.

        ContestarSiATodo();
        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(original, Windows.Foto());
    }

    [Theory]
    [InlineData(0)] // Solo cuando queda poco espacio: lo que suele traer Windows.
    [InlineData(1)] // Cada día.
    [InlineData(7)] // Cada semana.
    [InlineData(30)] // Cada mes.
    public void Con_el_Sensor_apagado_respeta_la_frecuencia_que_ya_habia(int frecuencia)
    {
        Windows.PonerValor(Sensor, "2048", frecuencia);
        List<string> original = Windows.Foto();

        // La vista previa solo enseña el interruptor y los temporales: la frecuencia ya está como se quiere.
        AjustePrevisto previsto = Assert.Single(Motor.Preparar("Prueba", [Encender()], [], DeMesa()).Ajustes);
        Assert.Equal([$"{Sensor} → 01", $"{Sensor} → 04"], previsto.Cambios.Select(c => c.Ubicacion).ToList());
        Assert.Equal(Id("2048"), Assert.Single(previsto.YaPuestos).Cambio.Id);
        Aplicar([Encender()], DeMesa());

        Assert.Equal(1, Windows.Valor(Sensor, "01"));
        Assert.Equal(1, Windows.Valor(Sensor, "04"));
        Assert.Equal(frecuencia, Windows.Valor(Sensor, "2048"));
        Assert.DoesNotContain(Windows.Sucesos, suceso => suceso.EndsWith("|2048", StringComparison.Ordinal));
        Assert.DoesNotContain(Respaldo.AbrirOCrear().Entradas, e => e.Id == Id("2048")); // No se cambia: no se guarda.

        ContestarSiATodo();
        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(original, Windows.Foto());
    }

    [Fact]
    public void Si_el_Sensor_ya_estaba_encendido_no_se_toca_nada()
    {
        Windows.PonerValor(Sensor, "01", 1);
        Windows.PonerValor(Sensor, "04", 0); // Sin los temporales...
        Windows.PonerValor(Sensor, "2048", 7); // ...y una vez por semana: así lo tiene la persona.
        // Lo que este programa guardó del Sensor de otra cuenta no cuenta para esta.
        Respaldo.AbrirOCrear().GuardarOriginales(
            [new EntradaRespaldo { Id = Id("01"), Tipo = "Registro", UsuarioSid = "S-1-5-21-otra" }]);
        List<string> original = Windows.Foto();

        string? motivo = Encender().Bloqueo(DeMesa());

        Assert.NotNull(motivo);
        Assert.Contains("ya está encendido", motivo, StringComparison.Ordinal);
        Assert.Contains("cada cuánto", motivo, StringComparison.Ordinal);
        Plan plan = Motor.Preparar("Prueba", GrupoDelSensor(), [], DeMesa());
        Assert.Empty(plan.Ajustes);
        Assert.Contains($"{Encender().Titulo}: {motivo}", plan.Notas);
        // En la ventana, el mismo motivo.
        EstadoDeAjuste estado = EstadoEnLaVentana(Respaldo.AbrirOCrear());
        Assert.Equal((EstadoAjuste.NoSeOfrece, motivo), (estado.Estado, estado.Motivo));

        Aplicar(GrupoDelSensor(), DeMesa());
        Assert.Empty(Windows.Sucesos);
        Assert.Equal(original, Windows.Foto());
    }

    [Fact]
    public void Si_lo_encendio_este_programa_se_sigue_viendo_como_ya_aplicado()
    {
        Aplicar(GrupoDelSensor(), DeMesa());
        Windows.Sucesos.Clear();

        Assert.Null(Encender().Bloqueo(DeMesa()));
        Assert.Contains($"{Encender().Titulo}: ya está así", Motor.Preparar("Prueba", [Encender()], [], DeMesa()).Notas);
        EstadoDeAjuste estado = EstadoEnLaVentana(Respaldo.AbrirOCrear());
        Assert.Equal(EstadoAjuste.YaAplicado, estado.Estado);
        Assert.True(estado.SePuedeDeshacer);

        Aplicar(GrupoDelSensor(), DeMesa()); // Repetirlo no cambia nada.
        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Con_el_Sensor_apagado_la_frecuencia_que_hay_sale_como_puesta()
    {
        Windows.PonerValor(Sensor, "2048", 7);

        EstadoDeAjuste estado = EstadoEnLaVentana(respaldo: null);

        // Faltan el interruptor y los temporales; la frecuencia ya está y se queda igual.
        EstadoDeCambio frecuencia = estado.Cambios.Single(c => c.Id == Id("2048"));
        Assert.True(frecuencia is { Existe: true, Puesto: true, Ahora: "7", Quedara: "7" });
        Assert.Equal((EstadoAjuste.AMedias, 3, 1), (estado.Estado, estado.Existentes, estado.Puestos));
        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Si_aparece_una_frecuencia_entre_la_vista_previa_y_el_si_se_respeta()
    {
        Plan plan = Motor.Preparar("Prueba", [Encender()], [], DeMesa());
        Assert.Equal(3, Assert.Single(plan.Ajustes).Pendientes.Count);
        Windows.PonerValor(Sensor, "2048", 7); // La persona la elige en Configuración mientras mira la vista previa.

        Assert.Equal(Resultado.Correcto, Motor.AplicarPlan(plan, plan.Ajustes, []));

        Assert.Equal(1, Windows.Valor(Sensor, "01"));
        Assert.Equal(7, Windows.Valor(Sensor, "2048"));
        Assert.DoesNotContain(Windows.Sucesos, suceso => suceso.EndsWith("|2048", StringComparison.Ordinal));
    }

    [Fact]
    public void Revisar_no_echa_en_falta_una_frecuencia_que_no_se_toco()
    {
        Windows.PonerValor(Sensor, "2048", 7);
        Aplicar([Encender()], DeMesa());
        Windows.PonerValor(Sensor, "2048", 1); // Después, la persona elige «cada día» en Configuración.
        Windows.Sucesos.Clear();

        Revision.Informe informe = Revision.Comparar(Respaldo.AbrirOCrear(), DeMesa());

        Assert.Empty(informe.Perdidos);
        Assert.Empty(informe.Notas);
        Assert.Equal(2, informe.Puestos); // El interruptor y los temporales: la frecuencia no está en el respaldo.
        Console.SetIn(new StringReader(""));
        Assert.Equal(Resultado.Correcto, LineaDeComandos.Ejecutar(["--revisar"], DeMesa));
        Assert.Empty(Windows.Sucesos);
        Assert.Equal(1, Windows.Valor(Sensor, "2048"));
    }

    [Fact]
    public void La_frecuencia_que_puso_el_programa_solo_se_echa_en_falta_si_desaparece()
    {
        List<string> original = Windows.Foto();
        Aplicar([Encender()], DeMesa());
        Windows.PonerValor(Sensor, "2048", 7); // La persona elige «cada semana»: se respeta.
        Assert.Empty(Revision.Comparar(Respaldo.AbrirOCrear(), DeMesa()).Perdidos);

        Windows.BorrarValor(true, RutaSensor, "2048"); // Algo la borra.
        Revision.PerdidoVisible perdido = Assert.Single(Revision.Describir(Revision.Comparar(Respaldo.AbrirOCrear(), DeMesa())));
        Assert.Equal((Id("2048"), "(no existe)", "30 (0x1E)"), (perdido.Id, perdido.Ahora, perdido.LoDejaste));
        Motor.PuntoResuelto = true;
        Assert.Equal(Resultado.Correcto, Revision.Reponer(DeMesa(), null));
        Assert.Equal(30, Windows.Valor(Sensor, "2048"));

        ContestarSiATodo();
        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(original, Windows.Foto());
    }

    [Fact]
    public void Deshacer_el_Sensor_con_H_deja_la_frecuencia_que_habia()
    {
        Windows.PonerValor(Sensor, "2048", 7);
        List<string> original = Windows.Foto();
        Aplicar(Catalogo.DelModulo(6, DeMesa()), DeMesa());
        Assert.Equal(0, Windows.Valor(Sensor, "08"));

        DeshacerConH(Encender().Grupo!);

        Assert.Null(Windows.Valor(Sensor, "01"));
        Assert.Null(Windows.Valor(Sensor, "04"));
        Assert.Null(Windows.Valor(Sensor, "08"));
        Assert.Equal(7, Windows.Valor(Sensor, "2048"));
        Assert.Equal("10", Windows.Valor(@"HKCU\Control Panel\Desktop", "MenuShowDelay")); // De otro ajuste: sigue puesto.

        ContestarSiATodo();
        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(original, Windows.Foto());
    }

    [Theory]
    [InlineData(true, true)] // 1.1.0, con el Sensor encendido por Windows y la frecuencia en 0, como en la máquina virtual.
    [InlineData(false, true)] // 1.0.0 y 1.0.1, en el mismo equipo.
    [InlineData(true, false)] // 1.1.0, con el Sensor apagado y sin frecuencia.
    [InlineData(false, false)] // 1.0.0 y 1.0.1, en el mismo equipo.
    public void Un_respaldo_de_las_versiones_1_se_revierte_igual_que_antes(bool apuntaElResultado, bool encendidoPorWindows)
    {
        if (encendidoPorWindows)
        {
            Windows.PonerValor(Sensor, "01", 1);
            Windows.PonerValor(Sensor, "2048", 0);
        }
        List<string> original = Windows.Foto();
        Aplicar([ComoEnLasVersiones1()], DeMesa()); // Las 1.x ponían 30 aunque ya hubiera una frecuencia.
        Assert.Equal(30, Windows.Valor(Sensor, "2048"));
        Assert.Equal(encendidoPorWindows ? "0" : null, Guardada("2048").Valor);
        if (!apuntaElResultado) DejarElRespaldoComoLaVersion1_0();

        // La 2.0 sabe que lo puso este programa: no lo salta, lo ve ya aplicado y no echa nada en falta.
        Assert.Null(Encender().Bloqueo(DeMesa()));
        Assert.Contains($"{Encender().Titulo}: ya está así", Motor.Preparar("Prueba", [Encender()], [], DeMesa()).Notas);
        Revision.Informe informe = Revision.Comparar(Respaldo.AbrirOCrear(), DeMesa());
        Assert.Empty(informe.Perdidos);
        Assert.Empty(informe.Notas);
        Assert.Equal(encendidoPorWindows ? 2 : 3, informe.Puestos);

        ContestarSiATodo();
        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(original, Windows.Foto());
        Assert.False(Respaldo.Existe);
    }

    /// <summary>«Encender el Sensor de almacenamiento para los temporales», tal como está en el catálogo.</summary>
    private static Ajuste Encender() =>
        Modulo6Almacenamiento.Ajustes().Single(a => a.Titulo == "Encender el Sensor de almacenamiento para los temporales");

    /// <summary>Cómo enseña la ventana «Encender el Sensor…» en la página «Ajustes», mirando también si conviene.</summary>
    private static EstadoDeAjuste EstadoEnLaVentana(Respaldo? respaldo) =>
        Assert.Single(EstadoAjustes.Calcular(DeMesa(), [Encender()], respaldo, conBloqueos: true));

    /// <summary>Los dos ajustes del Sensor, que van en grupo: también «Que el Sensor… solo toque los temporales».</summary>
    private static List<Ajuste> GrupoDelSensor()
    {
        string? grupo = Encender().Grupo;
        Assert.NotNull(grupo);
        return Modulo6Almacenamiento.Ajustes().Where(a => a.Grupo == grupo).ToList();
    }

    /// <summary>
    /// «Encender el Sensor…» como era en las versiones 1.0.0, 1.0.1 y 1.1.0: los mismos identificadores, pero la frecuencia
    /// se ponía en 30 aunque ya hubiera otra.
    /// </summary>
    private static Ajuste ComoEnLasVersiones1() => new()
    {
        Modulo = 6,
        Titulo = "Encender el Sensor de almacenamiento para los temporales",
        Explicacion = "Windows borrará los archivos temporales una vez al mes.",
        Perfiles = Perfil.Ambos,
        Cambios =
        [
            Hacer.EnUsuario(RutaSensor, "01", 1),
            Hacer.EnUsuario(RutaSensor, "04", 1),
            Hacer.EnUsuario(RutaSensor, "2048", 30),
        ],
    };

    /// <summary>El identificador de un valor del Sensor, el mismo desde la versión 1.0.0.</summary>
    private static string Id(string nombre) => $"registro:{Sensor}|{nombre}";

    /// <summary>Lo que guarda el respaldo de ese valor del Sensor.</summary>
    private static EntradaRespaldo Guardada(string nombre) => Respaldo.AbrirOCrear().Entradas.Single(e => e.Id == Id(nombre));

    /// <summary>Aquellas versiones no apuntaban ni qué se puso ni si se pudo.</summary>
    private static void DejarElRespaldoComoLaVersion1_0()
    {
        string json = File.ReadAllText(Rutas.ArchivoRespaldo);
        File.WriteAllText(Rutas.ArchivoRespaldo, Regex.Replace(json, """,\s*"(Aplicado|Objetivo)": ("[^"]*"|true|false)""", ""));
        Assert.All(Respaldo.AbrirOCrear().Entradas, e => Assert.True(e is { Aplicado: null, Objetivo: null }));
    }

    /// <summary>Busca en la lista de la opción H el número de ese grupo, como haría la persona, y lo deshace.</summary>
    private static void DeshacerConH(string titulo)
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
}
