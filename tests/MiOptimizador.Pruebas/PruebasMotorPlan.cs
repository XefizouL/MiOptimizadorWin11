using Microsoft.Win32;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>
/// Lo que usa la ventana para cambiar cosas: preparar sin enseñar nada, aplicar solo lo marcado, deshacer un grupo,
/// revisar y reponer, el resumen del respaldo y el registro de actividad con varios hilos. Y que la consola sigue
/// enseñando y preguntando exactamente lo mismo que antes.
/// </summary>
public sealed class PruebasMotorPlan : PruebaSimulada
{
    /// <summary>Carpetas del Registro que ya existen en el Windows simulado (sin el «HKLM\» de delante).</summary>
    private const string Politicas = @"SOFTWARE\Policies\Microsoft";
    private const string Prioridad = @"SYSTEM\CurrentControlSet\Control\PriorityControl";
    private const string Precarga = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters";

    [Fact]
    public void Preparar_solo_lee_y_lo_deja_todo_en_el_plan()
    {
        Equipo equipo = DeMesa();
        List<Ajuste> ajustes = AjustesDelCaso();
        List<Accion> limpiezas = LimpiezasDelCaso();
        var pantalla = new Grabadora();
        DateTime antes = DateTime.Now;

        Plan plan;
        using (Consola.Usar(pantalla)) plan = Motor.Preparar("PRUEBA DE PANTALLA", ajustes, limpiezas, equipo);

        Assert.Empty(pantalla.Llamadas);
        Assert.Empty(Windows.Sucesos);
        Assert.False(Respaldo.Existe);
        Assert.Equal("PRUEBA DE PANTALLA", plan.Nombre);
        Assert.Same(equipo, plan.Equipo);
        Assert.InRange(plan.Leido, antes, DateTime.Now);

        Assert.Equal(
            ["Ajuste con pregunta", "Ajuste rechazado", "Ajuste sin pregunta"],
            plan.Ajustes.Select(a => a.Titulo).ToList());
        Assert.Equal("¿Seguro que lo quieres?", plan.Ajustes[0].Pregunta);
        Assert.Null(plan.Ajustes[2].Pregunta);
        Assert.Equal(new CambioPrevisto($"{Prefetch} → EnablePrefetcher", "3", "0"),
            Assert.Single(plan.Ajustes[0].Cambios));
        Assert.Equal(new CambioPrevisto($@"HKLM\{Politicas} → Nueva", "(no existe)", "1"),
            Assert.Single(plan.Ajustes[2].Cambios));
        Assert.Single(plan.Ajustes[0].Pendientes);
        Assert.Empty(plan.Ajustes[0].YaPuestos);
        Assert.Same(ajustes[0].Cambios[0], Assert.Single(plan.YaPuestos).Cambio);

        LimpiezaPrevista limpieza = Assert.Single(plan.Limpiezas);
        Assert.Same(limpiezas[0], limpieza.Accion);
        Assert.Equal("3 archivos, 12 MB", Assert.Single(limpieza.Detalle));

        Assert.Equal(
            [
                "Ajuste que ya está: ya está así",
                "Ajuste bloqueado: no sirve en este equipo",
                "Ajuste sin servicio: no existe o no está disponible en este equipo",
                "Limpieza vacía: no hace falta en este equipo",
                "Limpieza rota: no se puede preparar (disco ocupado)",
            ],
            plan.Notas.ToList());
        Assert.Equal("3 cambios y 1 limpieza", Motor.Total(plan.Ajustes, plan.Limpiezas));
    }

    [Fact]
    public void Ejecutar_ensena_y_pregunta_lo_mismo_que_la_version_anterior()
    {
        Motor.PuntoResuelto = true;
        // Sí al primer ajuste, no al segundo, sí a la limpieza y sí a «¿Aplico ahora…?».
        var pantalla = new Grabadora(true, false, true, true);

        Resultado resultado;
        using (Consola.Usar(pantalla))
            resultado = Motor.Ejecutar("PRUEBA DE PANTALLA", AjustesDelCaso(), LimpiezasDelCaso(), DeMesa());

        // Lo que enseñaba la versión 1.1.0 con este mismo caso, llamada a llamada y con sus colores.
        List<string> antes =
        [
            "Titulo|PRUEBA DE PANTALLA",
            "Linea|DarkGray|  Leyendo cómo está ahora tu equipo. Puede tardar unos segundos...",
            "Seccion|No hace falta tocar o no se puede en este equipo",
            "Parrafo|4|DarkGray|- Ajuste que ya está: ya está así",
            "Parrafo|4|DarkGray|- Ajuste bloqueado: no sirve en este equipo",
            "Parrafo|4|DarkGray|- Ajuste sin servicio: no existe o no está disponible en este equipo",
            "Parrafo|4|DarkGray|- Limpieza vacía: no hace falta en este equipo",
            "Parrafo|4|DarkGray|- Limpieza rota: no se puede preparar (disco ocupado)",
            "Seccion|¿Lo quieres? Ajuste con pregunta",
            "Parrafo|4||¿Seguro que lo quieres?",
            "Confirmar|¿Lo incluyo?|S",
            "Seccion|¿Lo quieres? Ajuste rechazado",
            "Parrafo|4||Este se contesta que no.",
            "Confirmar|¿Lo incluyo?|N",
            "Seccion|¿Lo quieres? Limpieza de prueba",
            "Parrafo|4||Se borran para siempre.",
            "Parrafo|4|Cyan|- 3 archivos, 12 MB",
            "Confirmar|¿Lo incluyo?|S",
            "Titulo|VISTA PREVIA: lo que cambiaría en tu equipo",
            "Seccion|" + Catalogo.NombreDelModulo(3),
            "Linea|Cyan|    Ajuste con pregunta",
            "Parrafo|6||Explicación del ajuste con pregunta.",
            $"Linea|DarkGray|      - {Prefetch} → EnablePrefetcher",
            "Linea|DarkGray|        ahora: 3   →   quedará: 0",
            "Seccion|" + Catalogo.NombreDelModulo(4),
            "Linea|Cyan|    Ajuste sin pregunta",
            "Parrafo|6||Explicación del ajuste sin pregunta.",
            $@"Linea|DarkGray|      - HKLM\{Politicas} → Nueva",
            "Linea|DarkGray|        ahora: (no existe)   →   quedará: 1",
            "Seccion|Limpiezas",
            "Linea|Cyan|    Limpieza de prueba  (no se puede deshacer)",
            "Linea|DarkGray|      - 3 archivos, 12 MB",
            "Linea||",
            "Confirmar|¿Aplico ahora 2 cambios y 1 limpieza?|S",
            "Seccion|Aplicando",
            $"Linea|Green|    [OK] {Prefetch} → EnablePrefetcher",
            $@"Linea|Green|    [OK] HKLM\{Politicas} → Nueva",
            "Linea|DarkGray|    Limpieza de prueba...",
            "Linea|Green|    [OK] Limpieza de prueba: borrados 3 archivos",
            "Linea||",
            "Bien|Terminado. Cambios aplicados y comprobados: 2.",
            $"Parrafo|2||El estado de antes está en {Rutas.ArchivoRespaldo}. No lo borres: hace falta para revertir.",
            "Aviso|Reinicia el equipo cuando te venga bien para que todo haga efecto.",
        ];
        Assert.Equal(antes, pantalla.Llamadas);
        Assert.Equal(Resultado.Correcto, resultado);

        Assert.Equal(0, Windows.Valor(Prefetch, "EnablePrefetcher"));
        Assert.Equal(1, Windows.Valor(@"HKLM\" + Politicas, "Nueva"));
        Assert.Equal(1, Windows.Valor(@"HKLM\" + Politicas, "Otra")); // Se contestó que no.
        Assert.Equal(2, Windows.Valor(@"HKLM\" + Prioridad, "Win32PrioritySeparation"));
        Assert.Contains("Limpieza de prueba: borrados 3 archivos", Assert.Single(Respaldo.AbrirOCrear().SinVueltaAtras));
    }

    [Fact]
    public void Quitar_apps_ensena_el_nombre_que_conoces_y_entre_parentesis_el_de_Windows()
    {
        List<Accion> acciones = Modulo2Bloatware.Limpiezas();
        // Sí a «Quitar apps sobrantes» y no a «¿Aplico ahora…?»: no se quita nada.
        var pantalla = new Grabadora(true, false);

        Resultado resultado;
        using (Consola.Usar(pantalla)) resultado = Motor.Ejecutar("PRUEBA DE APPS", [], acciones, DeMesa());

        // El Windows simulado solo tiene Noticias: sale con el nombre de la pregunta y, entre paréntesis, el de Windows.
        List<string> esperado =
        [
            "Titulo|PRUEBA DE APPS",
            "Linea|DarkGray|  Leyendo cómo está ahora tu equipo. Puede tardar unos segundos...",
            "Seccion|No hace falta tocar o no se puede en este equipo",
            "Parrafo|4|DarkGray|- Quitar la app Obtener ayuda: no hace falta en este equipo",
            "Seccion|¿Lo quieres? Quitar apps sobrantes",
            "Parrafo|4||" + acciones[0].Pregunta,
            "Parrafo|4|Cyan|- Noticias (Microsoft.BingNews)",
            "Confirmar|¿Lo incluyo?|S",
            "Titulo|VISTA PREVIA: lo que cambiaría en tu equipo",
            "Seccion|Limpiezas",
            "Linea|Cyan|    Quitar apps sobrantes  (no se puede deshacer)",
            "Linea|DarkGray|      - Noticias (Microsoft.BingNews)",
            "Linea||",
            "Confirmar|¿Aplico ahora 0 cambios y 1 limpieza?|N",
            "Linea||  No se ha cambiado nada.",
        ];
        Assert.Equal(esperado, pantalla.Llamadas);
        Assert.Equal(Resultado.NoSeHaHecho, resultado);
        Assert.Empty(Windows.Sucesos);

        // La vista previa de la ventana enseña las mismas líneas.
        Plan plan = Motor.Preparar("PRUEBA DE APPS", [], Modulo2Bloatware.Limpiezas(), DeMesa());
        Assert.Equal("Noticias (Microsoft.BingNews)", Assert.Single(Assert.Single(plan.Limpiezas).Detalle));
    }

    [Fact]
    public void Aplicar_el_plan_con_una_parte_solo_cambia_esa_parte()
    {
        Equipo equipo = DeMesa();
        Operacion seguro = Operaciones.PerfilSeguro(equipo);
        Plan plan = Motor.Preparar(seguro.Nombre, seguro.Ajustes, [], equipo);
        AjustePrevisto publicidad = plan.Ajustes.Single(a =>
            a.Cambios.Any(cambio => cambio.Ubicacion == $"{Publicidad} → SilentInstalledAppsEnabled"));
        Assert.True(plan.Ajustes.Count > 1);

        Assert.Equal(Resultado.Correcto, Motor.AplicarPlan(plan, [], [])); // Nada marcado: no se toca nada.
        Assert.Empty(Windows.Sucesos);

        Assert.Equal(Resultado.Correcto, Motor.AplicarPlan(plan, [publicidad], []));

        // Antes de cambiar nada se crea el punto de restauración, igual que en la consola.
        Assert.Contains("punto de restauración", Windows.Sucesos);
        Assert.True(Windows.Sucesos.IndexOf("punto de restauración")
            < Windows.Sucesos.FindIndex(suceso => suceso.EndsWith("|SilentInstalledAppsEnabled", StringComparison.Ordinal)));
        Assert.Equal(0, Windows.Valor(Publicidad, "SilentInstalledAppsEnabled"));
        Assert.Equal(1, Windows.Valor(Avanzado, "ShowCopilotButton")); // De otro ajuste: no se ha marcado.
        Assert.Equal(TipoInicio.Automatico, Windows.Servicio("DiagTrack").Inicio);
        Assert.Equal(
            publicidad.Pendientes.Select(p => p.Cambio.Id).Order().ToList(),
            Respaldo.AbrirOCrear().Entradas.Select(e => e.Id).Order().ToList());
    }

    [Fact]
    public void En_simulacion_aplicar_el_plan_no_escribe_nada()
    {
        Motor.Simulacion = true;
        Equipo equipo = DeMesa();
        var limpieza = new Accion
        {
            Titulo = "Limpieza de prueba",
            Preparar = () => ["algo que borrar"],
            Ejecutar = () => throw new InvalidOperationException("en simulación no se limpia nada"),
        };
        Plan plan = Motor.Preparar("PRUEBA", Catalogo.DelPerfil(Perfil.Gaming, equipo), [limpieza], equipo);
        List<string> antes = Windows.Foto();
        var pantalla = new Grabadora(true, true, true);

        Resultado resultado;
        using (Consola.Usar(pantalla)) resultado = Motor.AplicarPlan(plan, plan.Ajustes, plan.Limpiezas);

        Assert.Equal(Resultado.Correcto, resultado);
        Assert.Equal(
            [$"Aviso|SIMULACIÓN: se habrían hecho {Motor.Total(plan.Ajustes, plan.Limpiezas)}, pero no se ha escrito nada."],
            pantalla.Llamadas);
        Assert.EndsWith(" y 1 limpieza", Motor.Total(plan.Ajustes, plan.Limpiezas));
        Assert.Empty(Windows.Sucesos);
        Assert.Equal(antes, Windows.Foto());
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void Deshacer_un_grupo_desde_la_ventana_deja_los_demas_puestos()
    {
        List<string> original = Windows.Foto();
        string sysMain = GrupoDe(Opcionales.Ajustes()[0]);
        string prefetch = GrupoDe(Opcionales.Ajustes()[1]);
        Aplicar(Opcionales.Ajustes(), DeMesa());

        List<GrupoGuardado> grupos = Reversion.Grupos(Respaldo.AbrirOCrear(), DeMesa());
        Assert.Equal([sysMain, prefetch], grupos.Select(g => g.Titulo).ToList());
        EntradaGuardada servicio = Assert.Single(grupos[0].Entradas);
        Assert.Equal(("Servicio SysMain", "volverá a: automático, en marcha", (bool?)true),
            (servicio.Ubicacion, servicio.Destino, servicio.Aplicado));
        EntradaGuardada precarga = Assert.Single(grupos[1].Entradas);
        Assert.Equal(($"{Prefetch} → EnablePrefetcher", "volverá a: 3"), (precarga.Ubicacion, precarga.Destino));
        Assert.Equal(precarga.Fecha, grupos[1].Desde);

        var pantalla = new Grabadora();
        Resultado resultado;
        using (Consola.Usar(pantalla)) resultado = Reversion.Deshacer(DeMesa(), new HashSet<string> { sysMain });

        Assert.Equal(Resultado.Correcto, resultado);
        Assert.Equal(
            [
                "Seccion|Revirtiendo",
                "Linea|Green|    [OK] Servicio SysMain",
                "Linea||",
                "Bien|Ajustes devueltos a su estado original y comprobados uno a uno: 1.",
                "Parrafo|2||Reinicia el equipo para que todo haga efecto.",
            ],
            pantalla.Llamadas);
        Assert.Equal(new EstadoServicio(TipoInicio.Automatico, Retrasado: false, EnMarcha: true), Windows.Servicio("SysMain"));
        Assert.Equal(0, Windows.Valor(Prefetch, "EnablePrefetcher")); // El otro grupo sigue puesto.
        Assert.True(Respaldo.Existe);
        Assert.Equal([prefetch], Reversion.Grupos(Respaldo.AbrirOCrear(), DeMesa()).Select(g => g.Titulo).ToList());

        // «Revertir todo» de la ventana: lo mismo que la opción R después del «sí».
        Assert.Equal(Resultado.Correcto, Reversion.Deshacer(DeMesa(), null));
        Assert.False(Respaldo.Existe);
        Assert.Equal(original, Windows.Foto());

        var sinRespaldo = new Grabadora();
        using (Consola.Usar(sinRespaldo)) resultado = Reversion.Deshacer(DeMesa(), null);
        Assert.Equal(Resultado.Correcto, resultado);
        Assert.Equal([$"Aviso|No hay nada que revertir: no existe {Rutas.ArchivoRespaldo}."], sinRespaldo.Llamadas);
    }

    [Fact]
    public void Revisar_sin_respaldo_no_devuelve_nada_ni_escribe_en_la_pantalla()
    {
        var pantalla = new Grabadora();

        Revision.Informe? informe;
        using (Consola.Usar(pantalla)) informe = Revision.Revisar(DeMesa());

        Assert.Null(informe);
        Assert.Empty(pantalla.Llamadas);
    }

    [Fact]
    public void Revisar_y_reponer_desde_la_ventana_solo_vuelve_a_poner_lo_elegido()
    {
        Aplicar(Opcionales.Ajustes(), DeMesa());
        // Una actualización de Windows vuelve a encender los dos.
        Windows.PonerValor(Prefetch, "EnablePrefetcher", 3);
        Windows.PonerServicio("SysMain", new EstadoServicio(TipoInicio.Automatico, Retrasado: false, EnMarcha: true));
        Windows.Sucesos.Clear();
        var pantalla = new Grabadora();

        Revision.Informe? informe;
        using (Consola.Usar(pantalla)) informe = Revision.Revisar(DeMesa());

        Assert.Empty(pantalla.Llamadas);
        Assert.NotNull(informe);
        Assert.Equal(0, informe.Puestos);
        List<Revision.PerdidoVisible> perdidos = Revision.Describir(informe);
        Assert.Equal(2, perdidos.Count);
        Revision.PerdidoVisible precarga = perdidos.Single(p => p.Ubicacion == $"{Prefetch} → EnablePrefetcher");
        Assert.Equal((GrupoDe(Opcionales.Ajustes()[1]), "3", "0", true),
            (precarga.Titulo, precarga.Ahora, precarga.LoDejaste, precarga.EsSeguro));

        Motor.PuntoResuelto = true;
        Resultado resultado;
        using (Consola.Usar(pantalla)) resultado = Revision.Reponer(DeMesa(), new HashSet<string> { precarga.Id });

        Assert.Equal(Resultado.Correcto, resultado);
        Assert.Contains("Bien|Terminado. Cambios aplicados y comprobados: 1.", pantalla.Llamadas);
        Assert.Equal(0, Windows.Valor(Prefetch, "EnablePrefetcher"));
        Assert.Equal(TipoInicio.Automatico, Windows.Servicio("SysMain").Inicio); // No se ha elegido: se queda como está.
        Assert.Equal([$"escribir {Prefetch}|EnablePrefetcher"], Windows.Sucesos);

        var otraVez = new Grabadora();
        using (Consola.Usar(otraVez)) resultado = Revision.Reponer(DeMesa(), new HashSet<string> { precarga.Id });
        Assert.Equal(Resultado.Correcto, resultado);
        Assert.Equal(["Bien|Todo sigue como lo dejaste: no hay nada que volver a poner."], otraVez.Llamadas);
        Assert.Single(Windows.Sucesos);
    }

    [Fact]
    public void El_resumen_del_respaldo_no_escribe_nada_y_explica_lo_que_le_pasa()
    {
        var pantalla = new Grabadora();
        ResumenRespaldo sinRespaldo, danado, valido, deOtroEquipo;

        using (Consola.Usar(pantalla)) sinRespaldo = Respaldo.Resumir();
        File.WriteAllText(Rutas.ArchivoRespaldo, "{ esto no es un respaldo");
        using (Consola.Usar(pantalla)) danado = Respaldo.Resumir();
        File.Delete(Rutas.ArchivoRespaldo);
        DateTime antes = DateTime.Now;
        Aplicar(Opcionales.Ajustes(), DeMesa());
        using (Consola.Usar(pantalla)) valido = Respaldo.Resumir();
        Windows.PonerValor(@"HKLM\SOFTWARE\Microsoft\Cryptography", "MachineGuid", "otro equipo", RegistryValueKind.String);
        using (Consola.Usar(pantalla)) deOtroEquipo = Respaldo.Resumir();

        Assert.Empty(pantalla.Llamadas);
        Assert.Equal(new ResumenRespaldo(false, null, 0, null), sinRespaldo);
        Assert.True(danado is { Existe: true, Creado: null, Entradas: 0 });
        Assert.Contains("no se puede leer", danado.Problema);
        Assert.True(valido is { Existe: true, Entradas: 2, Problema: null });
        Assert.True(valido.Creado >= antes.AddMinutes(-1) && valido.Creado <= DateTime.Now.AddMinutes(1));
        Assert.True(deOtroEquipo is { Existe: true, Creado: null, Entradas: 0 });
        Assert.Contains("otro ordenador", deOtroEquipo.Problema);
    }

    [Fact]
    public void El_registro_de_actividad_sigue_apuntando_aunque_escriban_varios_a_la_vez()
    {
        Assert.Null(CarpetaDatos.Problema);
        Bitacora.Escribir("prueba antes");

        // Como la ventana cuando enseña el registro: lo tiene abierto mientras el motor y la ventana siguen escribiendo.
        using (new FileStream(Rutas.ArchivoBitacora, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            Thread[] hilos = Enumerable.Range(0, 8)
                .Select(numero => new Thread(() =>
                {
                    for (int linea = 0; linea < 50; linea++) Bitacora.Escribir($"prueba a la vez {numero}-{linea}");
                }))
                .ToArray();
            foreach (Thread hilo in hilos) hilo.Start();
            foreach (Thread hilo in hilos) hilo.Join();
        }
        Bitacora.Escribir("prueba después");

        string[] lineas = File.ReadAllLines(Rutas.ArchivoBitacora);
        List<string> aLaVez = lineas.Where(linea => linea.Contains("prueba a la vez ", StringComparison.Ordinal)).ToList();
        Assert.Equal(400, aLaVez.Count);
        Assert.Equal(400, aLaVez.Distinct().Count());
        Assert.EndsWith("  prueba después", lineas[^1]);
        // La marca UTF-8 va solo al principio, como antes.
        Assert.Equal("EF-BB-BF", BitConverter.ToString(File.ReadAllBytes(Rutas.ArchivoBitacora), 0, 3));
        // Comparación exacta, carácter a carácter: con la del idioma, la marca (un carácter invisible) «aparece» en
        // cualquier texto.
        Assert.False(File.ReadAllText(Rutas.ArchivoBitacora).Contains('\uFEFF'), "La marca UTF-8 está repetida dentro del registro.");
    }

    [Fact]
    public void Las_operaciones_de_la_ventana_son_las_mismas_que_las_del_menu()
    {
        Equipo equipo = Portatil();

        Comprobar(Operaciones.PerfilSeguro(equipo), "PERFIL SEGURO RECOMENDADO",
            Catalogo.DelPerfil(Perfil.Seguro, equipo), Catalogo.Limpiezas(equipo));
        Comprobar(Operaciones.PerfilGaming(equipo), "PERFIL GAMING / BAJA LATENCIA",
            Catalogo.DelPerfil(Perfil.Gaming, equipo), Catalogo.Limpiezas(equipo));
        Comprobar(Operaciones.DelModulo(equipo, 2), Catalogo.NombreDelModulo(2),
            Catalogo.DelModulo(2, equipo), Modulo2Bloatware.Limpiezas());
        Comprobar(Operaciones.DelModulo(equipo, 4), Catalogo.NombreDelModulo(4), Catalogo.DelModulo(4, equipo), []);
        Comprobar(Operaciones.DelModulo(6, equipo), Catalogo.NombreDelModulo(6),
            Catalogo.DelModulo(6, equipo), Modulo6Almacenamiento.Limpiezas(equipo));
        Comprobar(Operaciones.DeRiesgo(), "AJUSTES DE RIESGO, UNO POR UNO", Opcionales.Ajustes(), []);
        Comprobar(Operaciones.LimpiezaDelDisco(conComponentes: true), "LIMPIEZA PROFUNDA, COSA POR COSA",
            [], LimpiezaProfunda.Acciones(conComponentes: true));
        Comprobar(Operaciones.ParpadeosMpo(2), Modulo5Juegos.SolucionMpo, [Modulo5Juegos.OpcionesMpo()[2]], []);
        Comprobar(Operaciones.Multimedia(1), Multimedia.GrupoReserva, [Multimedia.Opciones()[1]], []);
        Comprobar(Operaciones.Multimedia(3), Multimedia.GrupoRed, [Multimedia.Opciones()[3]], []);
        Comprobar(Operaciones.MultimediaRapida(), "CONFIGURACIÓN MULTIMEDIA RÁPIDA", Multimedia.Rapida(), []);
        Assert.Throws<ArgumentOutOfRangeException>(() => Operaciones.DelModulo(equipo, 7));
    }

    private static void Comprobar(Operacion operacion, string nombre, IEnumerable<Ajuste> ajustes, IEnumerable<Accion> acciones)
    {
        Assert.Equal(nombre, operacion.Nombre);
        Assert.Equal(ajustes.Select(a => a.Titulo).ToList(), operacion.Ajustes.Select(a => a.Titulo).ToList());
        Assert.Equal(acciones.Select(a => a.Titulo).ToList(), operacion.Acciones.Select(a => a.Titulo).ToList());
    }

    /// <summary>El nombre con el que se deshace y se revisa un ajuste.</summary>
    private static string GrupoDe(Ajuste ajuste) => ajuste.Grupo ?? ajuste.Titulo;

    /// <summary>
    /// Un poco de todo: uno que ya está, uno bloqueado, uno cuyo servicio no existe, dos que preguntan (al primero se le
    /// contesta que sí y al segundo que no) y uno que no pregunta, de dos módulos distintos.
    /// </summary>
    private static List<Ajuste> AjustesDelCaso() =>
    [
        new Ajuste
        {
            Modulo = 3,
            Titulo = "Ajuste que ya está",
            Explicacion = "Ya está como se quiere.",
            Perfiles = Perfil.Ninguno,
            Cambios = [Hacer.EnEquipo(Prioridad, "Win32PrioritySeparation", 2)],
        },
        new Ajuste
        {
            Modulo = 3,
            Titulo = "Ajuste bloqueado",
            Explicacion = "No sirve en este equipo.",
            Perfiles = Perfil.Ninguno,
            Bloqueo = _ => "no sirve en este equipo",
            Cambios = [Hacer.EnEquipo(Politicas, "Otra", 7)],
        },
        new Ajuste
        {
            Modulo = 3,
            Titulo = "Ajuste sin servicio",
            Explicacion = "Su servicio no está en este equipo.",
            Perfiles = Perfil.Ninguno,
            Cambios = [new CambioServicio("ServicioQueNoExiste")],
        },
        new Ajuste
        {
            Modulo = 3,
            Titulo = "Ajuste con pregunta",
            Explicacion = "Explicación del ajuste con pregunta.",
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Pregunta = _ => "¿Seguro que lo quieres?",
            Cambios = [Hacer.EnEquipo(Precarga, "EnablePrefetcher", 0)],
        },
        new Ajuste
        {
            Modulo = 4,
            Titulo = "Ajuste rechazado",
            Explicacion = "A este se le contesta que no.",
            Perfiles = Perfil.Ninguno,
            Pregunta = _ => "Este se contesta que no.",
            Cambios = [Hacer.EnEquipo(Politicas, "Otra", 5)],
        },
        new Ajuste
        {
            Modulo = 4,
            Titulo = "Ajuste sin pregunta",
            Explicacion = "Explicación del ajuste sin pregunta.",
            Perfiles = Perfil.Ninguno,
            Cambios = [Hacer.EnEquipo(Politicas, "Nueva", 1)],
        },
    ];

    /// <summary>Una limpieza que pregunta y no se puede deshacer, otra sin nada que hacer y otra que falla al prepararse.</summary>
    private static List<Accion> LimpiezasDelCaso() =>
    [
        new Accion
        {
            Titulo = "Limpieza de prueba",
            Pregunta = "Se borran para siempre.",
            SinVueltaAtras = true,
            Preparar = () => ["3 archivos, 12 MB"],
            Ejecutar = () => "borrados 3 archivos",
        },
        new Accion
        {
            Titulo = "Limpieza vacía",
            Preparar = () => [],
            Ejecutar = () => throw new InvalidOperationException("no hay nada que hacer"),
        },
        new Accion
        {
            Titulo = "Limpieza rota",
            Preparar = () => throw new IOException("disco ocupado"),
            Ejecutar = () => throw new InvalidOperationException("no se ha podido preparar"),
        },
    ];

    /// <summary>
    /// Apunta cada cosa que se enseña, con su tipo y su color, y contesta por orden a las preguntas de sí o no. Cuando se
    /// acaban las respuestas, contesta que no.
    /// </summary>
    private sealed class Grabadora : IPantalla
    {
        private readonly Queue<bool> _respuestas;

        public Grabadora(params bool[] respuestas) => _respuestas = new Queue<bool>(respuestas);

        public List<string> Llamadas { get; } = [];

        public void Titulo(string texto) => Llamadas.Add("Titulo|" + texto);

        public void Seccion(string texto) => Llamadas.Add("Seccion|" + texto);

        public void Linea(string texto, ConsoleColor? color) => Llamadas.Add($"Linea|{color}|{texto}");

        public void Parrafo(string texto, int sangria, ConsoleColor? color) => Llamadas.Add($"Parrafo|{sangria}|{color}|{texto}");

        public void Escribir(string texto, ConsoleColor? color) => Llamadas.Add($"Escribir|{color}|{texto}");

        public void Campo(string nombre, string valor, ConsoleColor? color) => Llamadas.Add($"Campo|{nombre}|{valor}");

        public void Opcion(string tecla, string texto) => Llamadas.Add($"Opcion|{tecla}|{texto}");

        public void Bien(string texto) => Llamadas.Add("Bien|" + texto);

        public void Aviso(string texto) => Llamadas.Add("Aviso|" + texto);

        public void Error(string texto) => Llamadas.Add("Error|" + texto);

        public string? LeerOpcion(string mensaje)
        {
            Llamadas.Add("LeerOpcion|" + mensaje);
            return null;
        }

        public bool Confirmar(string pregunta, bool sinNadie)
        {
            bool si = _respuestas.TryDequeue(out bool respuesta) && respuesta;
            Llamadas.Add($"Confirmar|{pregunta}|{(si ? "S" : "N")}");
            return si;
        }

        public void Pausa() => Llamadas.Add("Pausa");
    }
}
