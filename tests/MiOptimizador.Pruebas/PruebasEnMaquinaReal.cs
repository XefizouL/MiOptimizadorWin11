using System.Security.AccessControl;
using System.Security.Principal;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>Prueba que solo se pasa en las máquinas virtuales de GitHub, que se destruyen al terminar.</summary>
public sealed class SoloEnGitHubAttribute : FactAttribute
{
    public SoloEnGitHubAttribute(string motivo)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            Skip = $"Solo se pasa en GitHub: {motivo}.";
    }
}

/// <summary>
/// Estas pruebas cambian Windows de verdad. La máquina de GitHub es un Windows Server: lo que solo existe en
/// Windows 11 (Tienda, Recall, WSAIFabricSvc, puntos de restauración) se salta en vez de fallar.
/// </summary>
public sealed class PruebasEnMaquinaReal : IDisposable
{
    public PruebasEnMaquinaReal()
    {
        Plataforma.Registro = new RegistroDeWindows();
        Plataforma.Servicios = new ServiciosDeWindows();
        Plataforma.Tareas = new TareasDeWindows();
        Plataforma.Energia = new EnergiaDeWindows();
        Plataforma.Herramientas = new HerramientasDeWindows();
        Motor.Simulacion = false;
        Consola.Desatendida = true;
        UsarOtraCarpeta();
    }

    public void Dispose()
    {
        // Deja una carpeta en buen estado para las pruebas que vengan después.
        UsarOtraCarpeta();
        CarpetaDatos.Preparar();
    }

    [SoloEnGitHub("cambia Windows de verdad")]
    public void Aplica_lo_que_existe_aqui_y_lo_devuelve_a_su_sitio()
    {
        CarpetaDatos.Preparar();
        Assert.Null(CarpetaDatos.Problema);
        // Si un valor tiene varias opciones (MPO, Multimedia), se prueba la primera: la de Windows.
        Dictionary<string, Cambio> catalogo = Catalogo.Conocidos(Equipo.Analizar()).ToDictionary(c => c.Key, c => c.First().Cambio);
        foreach (Cambio inventado in CrearServicioYTarea()) catalogo.Add(inventado.Id, inventado);
        List<Pendiente> pendientes = LeerPendientes(catalogo.Values);

        Respaldo respaldo = Respaldo.AbrirOCrear();
        respaldo.GuardarOriginales(pendientes.Select(p => p.Actual));
        (int hechos, int fallidos) = Motor.Aplicar(pendientes, respaldo);
        List<Cambio> aplicados = pendientes.Select(p => p.Cambio).Where(c => c.YaAplicado(c.Capturar())).ToList();
        respaldo = Respaldo.AbrirOCrear();
        (_, int sinRevertir) = Reversion.Restaurar(respaldo, respaldo.Entradas, e => catalogo.GetValueOrDefault(e.Id));

        Assert.True(hechos >= 20, $"Solo se han podido aplicar {hechos} cambios; han fallado {fallidos}.");
        Assert.Contains(aplicados, cambio => cambio is CambioServicio);
        Assert.Contains(aplicados, cambio => cambio is CambioTarea);
        Assert.Equal(0, sinRevertir);
        Assert.All(pendientes, p =>
        {
            EntradaRespaldo ahora = p.Cambio.Capturar();
            Assert.True(p.Cambio.EstaRestaurado(ahora, p.Actual),
                $"{p.Cambio.Ubicacion}: estaba {p.Cambio.Describir(p.Actual)} y ha quedado {p.Cambio.Describir(ahora)}");
        });
    }

    [SoloEnGitHub("cambia permisos de carpetas")]
    public void Solo_un_administrador_puede_escribir_en_la_carpeta_de_datos()
    {
        CarpetaDatos.Preparar();
        Assert.Null(CarpetaDatos.Problema);

        DirectorySecurity permisos = new DirectoryInfo(Rutas.Datos).GetAccessControl();
        Assert.True(permisos.AreAccessRulesProtected);
        var administradores = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var sistema = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        const FileSystemRights escribir = FileSystemRights.Write | FileSystemRights.Delete |
            FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
        foreach (FileSystemAccessRule regla in permisos.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (regla.IdentityReference.Equals(administradores) || regla.IdentityReference.Equals(sistema)) continue;
            Assert.Equal((FileSystemRights)0, regla.FileSystemRights & escribir);
        }
    }

    [SoloEnGitHub("cambia permisos de carpetas")]
    public void No_usa_una_carpeta_de_datos_creada_por_otra_cuenta()
    {
        Directory.CreateDirectory(Rutas.Datos);
        File.WriteAllText(Rutas.ArchivoRespaldo, "{}");
        ResultadoProceso cambio = Ejecutor.Sistema("icacls.exe", Rutas.Datos, "/setowner", "*S-1-5-32-545"); // «Usuarios»
        Assert.True(cambio.Correcto, cambio.Motivo);

        CarpetaDatos.Preparar();

        Assert.NotNull(CarpetaDatos.Problema);
        Assert.Equal(Resultado.NoSeHaHecho, Reversion.Ejecutar(new Equipo()));
    }

    [SoloEnGitHub("lee la seguridad de un Windows de verdad")]
    public void La_auditoria_de_seguridad_revisa_un_Windows_de_verdad_sin_fallar()
    {
        IFuentesSeguridad antes = Auditoria.Fuentes;
        Auditoria.Fuentes = new FuentesDeWindows();
        try
        {
            // Sin comprobar colores: la máquina de GitHub es un Windows Server y tiene puntos en rojo.
            InformeSeguridad informe = Auditoria.Revisar();
            Assert.Equal(informe.Perfil!.EsGaming ? 44 : 43, informe.Puntos.Count);
            Assert.All(informe.Puntos, punto => Assert.False(string.IsNullOrWhiteSpace(punto.Resumen)));

            // Un error que la auditoría no espera es un fallo del programa, no del equipo: aquí se ve cuál y por qué.
            List<string> inesperados = informe.Puntos
                .Where(punto => punto.Detalle.Any(linea => linea.StartsWith("Error inesperado", StringComparison.Ordinal)))
                .Select(punto => $"{punto.Titulo}: {string.Join(" | ", punto.Detalle)}")
                .ToList();
            Assert.True(inesperados.Count == 0, "Errores inesperados:" + Environment.NewLine + string.Join(Environment.NewLine, inesperados));

            // Lo que se lee de un Windows de verdad sin depender de la edición ni del idioma tiene que salir siempre.
            string[] deTodoWindows =
            [
                "Administradores del equipo", "Cuenta de invitado", "Disco del sistema (GPT y UEFI)", "Archivo hosts",
                "Tareas programadas", "Suscripciones de WMI", "Programas desviados (IFEO)", "Servicios con la ruta sin comillas",
                "Registros de eventos borrados", "Cortafuegos apagado", "Cifrado de las conexiones (TLS)", "Firma SMB",
            ];
            Assert.Empty(deTodoWindows.Except(informe.Puntos.Select(punto => punto.Titulo))); // Si cambia un título, que se note.
            List<string> sinDatos = informe.Puntos
                .Where(punto => deTodoWindows.Contains(punto.Titulo) && punto.Estado == Semaforo.SinDatos)
                .Select(punto => $"{punto.Titulo}: {punto.Resumen} {string.Join(" | ", punto.Detalle)}")
                .ToList();
            Assert.True(sinDatos.Count == 0, "Sin datos en un Windows de verdad:" + Environment.NewLine + string.Join(Environment.NewLine, sinDatos));

            // Y el informe para compartir no lleva el nombre de la máquina ni el de la cuenta, como palabras sueltas (así
            // los quita el programa: «PC» no se quitaría de «PCI»).
            string paraCompartir = informe.ComoTexto();
            foreach (string nombre in new[] { Environment.MachineName, Environment.UserName }.Where(nombre => nombre.Length >= 3))
                Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex(@"(?<![\p{L}\p{N}_\-])" +
                    System.Text.RegularExpressions.Regex.Escape(nombre) + @"(?![\p{L}\p{N}_\-])",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase), paraCompartir);
        }
        finally
        {
            Auditoria.Fuentes = antes;
        }
    }

    [SoloEnGitHub("vacía de verdad la memoria en espera de baja prioridad")]
    public void Vaciar_de_verdad_la_memoria_en_espera_de_baja_prioridad_funciona()
    {
        IListasDeMemoria listasAntes = LimpiadorMemoria.Listas;
        bool simulacionAntes = Motor.Simulacion;
        LimpiadorMemoria.Listas = new ListasDeMemoriaDeWindows();
        Motor.Simulacion = false;
        try
        {
            // Solo la orden 5, la del botón «Suave»: es la que menos molesta. La 4, la 3 y la 2 no se prueban aquí.
            ResultadoMemoria resultado = LimpiadorMemoria.Ejecutar(OrdenMemoria.VaciarEnEsperaBaja);

            Assert.True(resultado.Hecho, resultado.Mensaje);
            Assert.Equal(OrdenMemoria.VaciarEnEsperaBaja, resultado.Orden);
            Assert.False(string.IsNullOrWhiteSpace(resultado.Mensaje));
        }
        finally
        {
            LimpiadorMemoria.Listas = listasAntes;
            Motor.Simulacion = simulacionAntes;
        }
    }

    private static void UsarOtraCarpeta() => Rutas.Datos = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), $"MiOptimizadorWin11_{Guid.NewGuid():N}");

    private static List<Pendiente> LeerPendientes(IEnumerable<Cambio> cambios)
    {
        var pendientes = new List<Pendiente>();
        foreach (Cambio cambio in cambios)
        {
            try
            {
                Encender(cambio);
                EntradaRespaldo actual = cambio.Capturar();
                if (cambio.ExisteAqui(actual) && !cambio.YaAplicado(actual)) pendientes.Add(new Pendiente(cambio, actual));
            }
            catch (Exception e)
            {
                // El programa tampoco toca lo que no puede leer; aquí solo se deja constancia.
                Consola.Aviso($"{cambio.Ubicacion}: no se puede probar en esta máquina ({e.Message})");
            }
        }
        return pendientes;
    }

    /// <summary>GitHub trae apagados los servicios y tareas de verdad: se encienden para poder apagarlos y revertirlos.</summary>
    private static void Encender(Cambio cambio)
    {
        if (cambio is not (CambioServicio or CambioTarea)) return;
        EntradaRespaldo estado = cambio.Capturar();
        if (!cambio.YaAplicado(estado)) return;
        estado.InicioServicio = TipoInicio.Automatico;
        estado.EstabaEnMarcha = true;
        estado.TareaHabilitada = true;
        cambio.Restaurar(estado);
    }

    /// <summary>Un servicio y una tarea inventados: así la prueba no depende de los que traiga la máquina de GitHub.</summary>
    private static Cambio[] CrearServicioYTarea()
    {
        const string nombre = "MiOptimizadorWin11Prueba";
        string programa = Path.Combine(Rutas.System32, "cmd.exe");
        Ejecutor.Sistema("sc.exe", "create", nombre, "binPath=", programa, "start=", "auto");
        Ejecutor.Sistema("schtasks.exe", "/create", "/tn", nombre, "/tr", programa,
            "/sc", "daily", "/st", "03:00", "/ru", "SYSTEM", "/f");
        return [new CambioServicio(nombre), new CambioTarea(@"\", nombre)];
    }
}
