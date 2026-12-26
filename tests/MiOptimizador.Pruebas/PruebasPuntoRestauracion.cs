using Microsoft.Win32;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>
/// Cuando Windows no deja crear el punto de restauración: se enseña entero lo que dice Windows, se mira la causa sin
/// cambiar nada (una directiva, un servicio deshabilitado o la Protección del sistema apagada) y se deja elegir qué hacer.
/// </summary>
public sealed class PruebasPuntoRestauracion : PruebaSimulada
{
    private const string Directivas = @"HKLM\" + PuntoRestauracion.RutaDirectivas;

    // ---------- Lo que se ve, solo mirando ----------

    [Fact]
    public void Con_todo_en_orden_el_diagnostico_no_encuentra_nada_y_no_cambia_nada()
    {
        List<string> antes = Windows.Foto();

        DiagnosticoDelPunto diagnostico = PuntoRestauracion.Diagnosticar();

        Assert.Equal(Rutas.DiscoWindows, diagnostico.Disco);
        Assert.Empty(diagnostico.Directivas);
        Assert.Empty(diagnostico.Deshabilitados);
        Assert.True(diagnostico.ProteccionEncendida);
        Assert.True(diagnostico.SinCausa);
        Assert.Empty(Windows.Sucesos);
        Assert.Equal(antes, Windows.Foto());
    }

    [Theory]
    [InlineData("DisableSR", "DisableConfig")]
    [InlineData("DisableConfig", "DisableSR")]
    public void Ve_las_directivas_de_Restaurar_sistema_que_estan_puestas(string puesta, string aCero)
    {
        Windows.PonerValor(Directivas, puesta, 1);
        Windows.PonerValor(Directivas, aCero, 0); // A 0 es como si no estuviera.

        Assert.Equal(new[] { puesta }, PuntoRestauracion.Diagnosticar().Directivas);
    }

    [Theory]
    [InlineData("VSS")]
    [InlineData("swprv")]
    [InlineData("EventSystem")]
    public void Ve_cual_de_los_servicios_que_hacen_falta_esta_deshabilitado(string servicio)
    {
        Deshabilitar(servicio);

        Assert.Equal(servicio, Assert.Single(PuntoRestauracion.Diagnosticar().Deshabilitados).Nombre);
    }

    [Fact]
    public void La_Proteccion_del_sistema_se_mira_en_el_disco_de_Windows()
    {
        Assert.True(PuntoRestauracion.ProteccionEncendida(Rutas.DiscoWindows));
        Assert.False(PuntoRestauracion.ProteccionEncendida('Q')); // Otro disco: no está en la lista.

        Windows.ProteccionDelSistema = false; // Sin ningún disco protegido, Windows quita la lista entera.
        Assert.False(PuntoRestauracion.ProteccionEncendida(Rutas.DiscoWindows));

        // Algo que no se entiende no es «apagada»: no se sabe.
        Windows.PonerValor(WindowsSimulado.DiscosProtegidos, PuntoRestauracion.ValorDiscosProtegidos, "C:", RegistryValueKind.String);
        Assert.Null(PuntoRestauracion.ProteccionEncendida(Rutas.DiscoWindows));
    }

    // ---------- Sin nadie delante (--aplicar-seguro) ----------

    [Fact]
    public void Con_la_directiva_DisableSR_dice_cual_es_y_no_cambia_nada()
    {
        Windows.PonerValor(Directivas, "DisableSR", 1);
        List<string> antes = Windows.Foto();
        var persona = new Persona();

        Assert.Equal(Resultado.NoSeHaHecho, Probar(persona));

        Assert.Contains("«Desactivar Restaurar sistema» (DisableSR)", persona.Todo);
        Assert.Contains(@"HKLM\" + PuntoRestauracion.RutaDirectivas, persona.Todo);
        Assert.Contains("Este programa no cambia directivas.", persona.Todo);
        Assert.DoesNotContain("La Protección del sistema está apagada", persona.Todo);
        Assert.Contains("Linea|DarkGray|  Sin nadie delante no sigo sin punto de restauración.", persona.Llamadas);
        NoHaCambiadoNada(antes);
    }

    [Fact]
    public void Con_DisableConfig_no_enciende_la_Proteccion_aunque_este_apagada()
    {
        Windows.PonerValor(Directivas, "DisableConfig", 1);
        Windows.ProteccionDelSistema = false;
        List<string> antes = Windows.Foto();
        var persona = new Persona();

        Assert.Equal(Resultado.NoSeHaHecho, Probar(persona));

        Assert.Contains("«Desactivar configuración» (DisableConfig)", persona.Todo);
        Assert.Contains($"La Protección del sistema está apagada en el disco {Rutas.DiscoWindows}:.", persona.Todo);
        Assert.Contains("Cuando esté arreglado lo de arriba, habrá que encender también la Protección del sistema", persona.Todo);
        Assert.DoesNotContain(Windows.Sucesos, suceso => suceso.StartsWith("encender", StringComparison.Ordinal));
        NoHaCambiadoNada(antes);
    }

    [Theory]
    [InlineData("VSS", "Instantáneas de volumen", "Manual")]
    [InlineData("swprv", "Proveedor de instantáneas de software de Microsoft", "Manual")]
    [InlineData("EventSystem", "Sistema de eventos COM+", "Automático")]
    public void Con_un_servicio_deshabilitado_dice_cual_y_como_suele_estar_sin_cambiarlo(
        string servicio, string visible, string normal)
    {
        Deshabilitar(servicio);
        List<string> antes = Windows.Foto();
        var persona = new Persona();

        Assert.Equal(Resultado.NoSeHaHecho, Probar(persona));

        Assert.Contains($"El servicio «{visible}» ({servicio}) está deshabilitado.", persona.Todo);
        Assert.Contains($"normalmente está en «{normal}»", persona.Todo);
        Assert.Contains("Este programa no cambia esos servicios por su cuenta.", persona.Todo);
        Assert.DoesNotContain("La Protección del sistema está apagada", persona.Todo);
        Assert.Equal(TipoInicio.Deshabilitado, Windows.Servicio(servicio).Inicio);
        Assert.DoesNotContain(Windows.Sucesos, suceso => suceso.StartsWith("inicio de ", StringComparison.Ordinal));
        NoHaCambiadoNada(antes);
    }

    [Fact]
    public void Si_solo_falta_la_Proteccion_la_enciende_en_el_disco_de_Windows_y_sigue()
    {
        Windows.ProteccionDelSistema = false;
        var persona = new Persona();

        Assert.Equal(Resultado.Correcto, Probar(persona));

        int encender = Windows.Sucesos.IndexOf($"encender la Protección del sistema en {Rutas.DiscoWindows}:");
        int punto = Windows.Sucesos.IndexOf("punto de restauración");
        Assert.True(encender >= 0 && encender < punto);
        Assert.True(punto < Windows.Sucesos.FindIndex(suceso => suceso.EndsWith("|SilentInstalledAppsEnabled", StringComparison.Ordinal)));
        Assert.True(Windows.ProteccionDelSistema);
        Assert.Contains("Bien|Punto de restauración creado: «Antes de MiOptimizadorWin11».", persona.Llamadas);
    }

    [Fact]
    public void Si_aun_asi_no_se_puede_crear_no_cambia_nada()
    {
        Windows.SePuedenCrearPuntos = false;
        List<string> antes = Windows.Foto();
        var persona = new Persona();

        Assert.Equal(Resultado.NoSeHaHecho, Probar(persona));

        Assert.Contains("No he encontrado nada que lo impida", persona.Todo);
        NoHaCambiadoNada(antes);
    }

    // ---------- Con alguien delante ----------

    [Fact]
    public void Con_la_Proteccion_apagada_ofrece_encenderla_y_aclara_que_da_igual_donde_este_el_programa()
    {
        Consola.Desatendida = false;
        Windows.ProteccionDelSistema = false;
        var persona = new Persona("E");

        Assert.Equal(Resultado.Correcto, Probar(persona));

        string disco = Rutas.DiscoWindows + ":";
        Assert.Contains($"La Protección del sistema está apagada en el disco {disco}.", persona.Todo);
        Assert.Contains($"solo hace falta en el disco donde está instalado Windows, el {disco}.", persona.Todo);
        Assert.Contains("Da igual en qué disco o carpeta tengas este programa: no hace falta moverlo.", persona.Todo);
        Assert.Contains($"Opcion|E|Encender la Protección del sistema en el disco {disco} y volver a intentarlo", persona.Llamadas);
        Assert.Contains($"encender la Protección del sistema en {disco}", Windows.Sucesos);
        Assert.Contains("punto de restauración", Windows.Sucesos);
        Assert.Equal(0, Windows.Valor(Publicidad, "SilentInstalledAppsEnabled"));
    }

    [Fact]
    public void Los_textos_usan_la_letra_de_verdad_del_disco_de_Windows()
    {
        Rutas.DiscoWindows = 'D'; // Como un equipo con Windows instalado en D:.
        Consola.Desatendida = false;
        var persona = new Persona("E");

        Assert.Equal(Resultado.Correcto, Probar(persona));

        Assert.Contains("La Protección del sistema está apagada en el disco D:.", persona.Todo);
        Assert.Contains("solo hace falta en el disco donde está instalado Windows, el D:.", persona.Todo);
        Assert.Contains("Opcion|E|Encender la Protección del sistema en el disco D: y volver a intentarlo", persona.Llamadas);
        Assert.Contains("encender la Protección del sistema en D:", Windows.Sucesos);
        Assert.DoesNotContain("disco C:", persona.Todo);
    }

    [Fact]
    public void Se_puede_seguir_sin_punto_solo_con_el_respaldo()
    {
        Consola.Desatendida = false;
        Windows.SePuedenCrearPuntos = false;
        var persona = new Persona("C");

        Assert.Equal(Resultado.Correcto, Probar(persona));

        Assert.Contains($"el respaldo de {Rutas.Datos} (backup_original.json) sí te deja deshacer", persona.Todo);
        Assert.Contains("«Revertir todo» (la R del menú principal)", persona.Todo);
        Assert.Contains("no sustituye a un punto de restauración completo", persona.Todo);
        Assert.Contains("Linea|DarkGray|  Sigo sin punto de restauración, solo con el respaldo.", persona.Llamadas);
        Assert.DoesNotContain("punto de restauración", Windows.Sucesos);
        Assert.True(Respaldo.Existe);
        Assert.Equal(0, Windows.Valor(Publicidad, "SilentInstalledAppsEnabled"));
    }

    [Fact]
    public void Sin_la_Proteccion_como_unica_causa_no_ofrece_encenderla()
    {
        Consola.Desatendida = false;
        Windows.SePuedenCrearPuntos = false;
        var persona = new Persona("E", "V", "");

        Assert.Equal(Resultado.NoSeHaHecho, Probar(persona));

        Assert.Equal(new[] { "P", "I", "C" }, persona.Teclas.Distinct());
        // E y V no están en el menú: se toman como letras desconocidas y se vuelve a preguntar.
        Assert.Equal(2, persona.Llamadas.Count(llamada => llamada.Contains("No conozco esa opción", StringComparison.Ordinal)));
        Assert.DoesNotContain(Windows.Sucesos, suceso => suceso.StartsWith("encender", StringComparison.Ordinal));
        Assert.DoesNotContain(Windows.Sucesos, suceso => suceso.StartsWith("abrir", StringComparison.Ordinal));
    }

    [Fact]
    public void Pulsar_solo_Intro_no_sigue_y_no_cambia_nada()
    {
        Consola.Desatendida = false;
        Windows.SePuedenCrearPuntos = false;
        List<string> antes = Windows.Foto();
        var persona = new Persona("");

        Assert.Equal(Resultado.NoSeHaHecho, Probar(persona));

        Assert.Contains("Linea||  Cancelado. No se ha cambiado nada.", persona.Llamadas);
        NoHaCambiadoNada(antes);
    }

    [Fact]
    public void Abre_las_ventanas_de_Windows_y_lo_intenta_otra_vez_cuando_esta_arreglado()
    {
        Consola.Desatendida = false;
        Deshabilitar("swprv");
        var persona = new Persona("P", "V", "I")
        {
            // Antes de pedir que lo intente otra vez, la persona arregla el servicio en «Servicios».
            AlElegir = letra =>
            {
                if (letra == "I") Windows.PonerServicio("swprv", Windows.Servicio("swprv") with { Inicio = TipoInicio.Manual });
            },
        };

        Assert.Equal(Resultado.Correcto, Probar(persona));

        Assert.Contains("Opcion|V|Abrir «Servicios» de Windows", persona.Llamadas);
        Assert.DoesNotContain("E", persona.Teclas);
        Assert.Contains("abrir " + Path.Combine(Rutas.System32, "SystemPropertiesProtection.exe"), Windows.Sucesos);
        Assert.Contains("abrir " + Path.Combine(Rutas.System32, "services.msc"), Windows.Sucesos);
        Assert.Contains("punto de restauración", Windows.Sucesos);
        Assert.Equal(0, Windows.Valor(Publicidad, "SilentInstalledAppsEnabled"));
    }

    [Fact]
    public void En_la_ventana_pregunta_con_botones_y_dice_donde_esta_Revertir_todo()
    {
        Consola.Desatendida = false;
        Consola.EnVentana = true;
        try
        {
            Windows.SePuedenCrearPuntos = false;
            var persona = new Persona(); // Pulsa «Cancelar».

            Assert.Equal(Resultado.NoSeHaHecho, Probar(persona));

            Assert.Contains("LeerOpcion|No se ha podido crear el punto de restauración. ¿Qué hago?|", persona.Llamadas);
            Assert.Contains("«Revertir todo» (en «Medir y revisar»)", persona.Todo);
            Assert.False(Respaldo.Existe);
        }
        finally
        {
            Consola.EnVentana = false;
        }
    }

    // ---------- Lo que dice Windows, entero ----------

    [Fact]
    public void El_error_de_PowerShell_partido_en_varias_lineas_se_junta_entero_con_su_codigo()
    {
        var resultado = new ResultadoProceso(1, "",
            "Checkpoint-Computer : Este comando no se puede ejecutar debido al siguiente error: No se puede iniciar el servicio,\r\n" +
            "ya sea porque está deshabilitado o porque no tiene dispositivos habilitados asociados a él.\r\n" +
            "En línea: 1 Carácter: 1\r\n" +
            "+ Checkpoint-Computer -Description 'Prueba'\r\n" +
            "+ ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~\r\n" +
            "    + CategoryInfo          : NotSpecified: (:) [Checkpoint-Computer], ArgumentException\r\n" +
            "    + FullyQualifiedErrorId : ServiceDisabled,Microsoft.PowerShell.Commands.CheckpointComputerCommand\r\n");

        FalloDeWindows fallo = resultado.Fallo();

        Assert.Equal("Checkpoint-Computer : " + WindowsSimulado.ServicioDeshabilitado, fallo.Mensaje);
        Assert.Equal("ServiceDisabled", fallo.Codigo);
        // Así salió cortado en un equipo de verdad: solo la primera línea.
        Assert.DoesNotContain("deshabilitado", resultado.Motivo);
    }

    [Fact]
    public void Un_mensaje_largo_explicado_por_las_ordenes_no_se_recorta()
    {
        string largo = Largo();
        var resultado = new ResultadoProceso(2, $"Algo antes\r\n{ResultadoProceso.Marca}ServiceDisabled|{largo}\r\n", "");

        FalloDeWindows fallo = resultado.Fallo();

        Assert.Equal(largo, fallo.Mensaje);
        Assert.Equal("ServiceDisabled", fallo.Codigo);
        Assert.Equal($"{largo} (código: ServiceDisabled)", fallo.ToString());
    }

    [Fact]
    public void Sin_nada_escrito_dice_el_codigo_con_el_que_ha_terminado()
    {
        FalloDeWindows fallo = new ResultadoProceso(5, "", "").Fallo();

        Assert.Equal("ha terminado con el código 5, sin decir por qué", fallo.Mensaje);
        Assert.Null(fallo.Codigo);
    }

    [Fact]
    public void Ensena_y_apunta_el_mensaje_entero_de_Windows_aunque_sea_largo()
    {
        string largo = Largo();
        Windows.SePuedenCrearPuntos = false;
        Windows.FalloAlCrearPuntos = new ResultadoProceso(2, $"{ResultadoProceso.Marca}ServiceDisabled|{largo}", "");
        var persona = new Persona();

        Assert.Equal(Resultado.NoSeHaHecho, Probar(persona));

        Assert.Contains($"Parrafo|4|DarkGray|Lo que dice Windows: «{largo}» (código: ServiceDisabled).", persona.Llamadas);
        Assert.Contains($"Punto de restauración no creado: {largo} (código: ServiceDisabled).", File.ReadAllText(Rutas.ArchivoBitacora));
        // Windows dice que está desactivado, pero no se ve por qué: se dice dónde mirarlo.
        Assert.Contains("Windows dice que Restaurar sistema está desactivado", persona.Todo);
    }

    // ---------- Ayudantes ----------

    /// <summary>Cambia un ajuste de la persona, así que necesita punto de restauración y respaldo.</summary>
    private static Resultado Probar(Persona persona)
    {
        var ajuste = new Ajuste
        {
            Modulo = 3,
            Titulo = "Ajuste de prueba",
            Explicacion = "Para probar el punto de restauración.",
            Perfiles = Perfil.Ninguno,
            Cambios = [Hacer.EnUsuario(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0)],
        };
        using (Consola.Usar(persona)) return Motor.Ejecutar("PRUEBA DEL PUNTO", [ajuste], [], DeMesa());
    }

    private void Deshabilitar(string servicio) =>
        Windows.PonerServicio(servicio, Windows.Servicio(servicio) with { Inicio = TipoInicio.Deshabilitado, EnMarcha = false });

    private void NoHaCambiadoNada(List<string> antes)
    {
        Assert.Equal(antes, Windows.Foto());
        Assert.False(Respaldo.Existe);
        Assert.DoesNotContain("punto de restauración", Windows.Sucesos);
    }

    /// <summary>Más largo que los 200 caracteres a los que se recortaba antes.</summary>
    private static string Largo()
    {
        string largo = "Este comando no se puede ejecutar debido al siguiente error: " +
            string.Join(' ', Enumerable.Range(1, 60).Select(numero => $"parte{numero}")) + ".";
        Assert.True(largo.Length > 400);
        return largo;
    }

    /// <summary>
    /// Apunta lo que se enseña y contesta por orden: al «¿Qué hago?», con las letras dadas (cuando se acaban, como si se
    /// cerrara); a las preguntas de sí o no, que sí. Antes de contestar con una letra llama a <see cref="AlElegir"/>, para
    /// cambiar el Windows simulado como lo haría la persona.
    /// </summary>
    private sealed class Persona(params string[] letras) : IPantalla
    {
        private readonly Queue<string> _letras = new(letras);

        public List<string> Llamadas { get; } = [];

        public Action<string?>? AlElegir { get; init; }

        public string Todo => string.Join('\n', Llamadas);

        /// <summary>Las letras de las opciones que se han ofrecido, en orden.</summary>
        public List<string> Teclas => Llamadas
            .Where(llamada => llamada.StartsWith("Opcion|", StringComparison.Ordinal))
            .Select(llamada => llamada.Split('|')[1])
            .ToList();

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
            string? letra = _letras.TryDequeue(out string? siguiente) ? siguiente : null;
            Llamadas.Add($"LeerOpcion|{mensaje}|{letra}");
            AlElegir?.Invoke(letra);
            return letra;
        }

        public bool Confirmar(string pregunta, bool sinNadie)
        {
            Llamadas.Add("Confirmar|" + pregunta);
            return true;
        }

        public void Pausa() => Llamadas.Add("Pausa");
    }
}
