using System.Text;
using Microsoft.Win32;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>
/// Cómo está cada ajuste (lo que enseñan la ventana y --estado), la medida de antes y después, y la carpeta temporal de
/// la persona en las apps de inicio.
/// </summary>
public sealed class PruebasEstado : PruebaSimulada
{
    private const string Ruta = @"Software\MiOptimizadorWin11\Pruebas";
    private const string Clave = @"HKCU\" + Ruta;
    private const string ClaveMmcss = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";

    [Fact]
    public void Cada_ajuste_dice_si_esta_puesto_pendiente_o_a_medias()
    {
        Windows.PonerValor(Clave, "Uno", 1);
        Windows.PonerValor(Clave, "Dos", 0);
        Ajuste puesto = Crear("Puesto", Hacer.EnUsuario(Ruta, "Uno", 1));
        Ajuste pendiente = Crear("Pendiente", Hacer.EnUsuario(Ruta, "Dos", 1), Hacer.EnUsuario(Ruta, "Tres", 1));
        Ajuste aMedias = Crear("A medias", Hacer.EnUsuario(Ruta, "Uno", 1), Hacer.EnUsuario(Ruta, "Dos", 1));

        IReadOnlyList<EstadoDeAjuste> estados =
            EstadoAjustes.Calcular(DeMesa(), [puesto, pendiente, aMedias], respaldo: null, conBloqueos: true);

        Assert.Equal([EstadoAjuste.YaAplicado, EstadoAjuste.Pendiente, EstadoAjuste.AMedias], estados.Select(e => e.Estado));
        Assert.All(estados, estado => Assert.Null(estado.Motivo));
        Assert.Equal((2, 1), (estados[2].Existentes, estados[2].Puestos));
        EstadoDeCambio dos = estados[2].Cambios[1];
        Assert.Equal(("0", "1", "1"), (dos.Ahora, dos.Quedara, dos.Objetivo));
        Assert.True(dos is { Leido: true, Existe: true, Puesto: false, EsDeUsuario: true, Proteccion: null, Guardada: null, Error: null });
        Assert.Equal(Clave + " → Dos", dos.Ubicacion);
        Assert.Equal("(no existe)", estados[1].Cambios[1].Ahora);
        Assert.False(estados[0].SePuedeDeshacer); // Sin respaldo no hay nada que deshacer.
        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Lo_que_Windows_protege_se_sabe_antes_de_intentarlo()
    {
        Ajuste protegido = Crear("Protegido", new CambioProtegido(Ruta, "Uno"), Hacer.EnUsuario(Ruta, "Dos", 1));

        EstadoDeAjuste estado = Assert.Single(EstadoAjustes.Calcular(DeMesa(), [protegido], respaldo: null, conBloqueos: true));

        Assert.Equal((EstadoAjuste.ProtegidoPorWindows, CambioProtegido.Motivo), (estado.Estado, estado.Motivo));
        Assert.Equal(CambioProtegido.Motivo, estado.Cambios[0].Proteccion);
        Assert.Null(estado.Cambios[1].Proteccion);

        // Los Widgets, cuando Windows los protege (UCPD): no salen como «no disponible aquí», sino como protegidos.
        Windows.PonerServicio("UCPD", new EstadoServicio(Inicio: 1, Retrasado: false, EnMarcha: true));
        EstadoDeAjuste widgets = EstadoAjustes.Calcular(DeMesa(), conBloqueos: false)
            .First(e => e.Cambios.Any(c => c.Ubicacion.EndsWith("→ AllowNewsAndInterests", StringComparison.Ordinal)));
        Assert.Equal(EstadoAjuste.ProtegidoPorWindows, widgets.Estado);
        Assert.NotNull(widgets.Motivo);
        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Si_Windows_no_lo_dejo_cambiar_la_ultima_vez_sale_como_protegido()
    {
        Windows.PonerValor(Clave, "Uno", 0);
        Windows.Protegidos.Add(Clave + "|Uno");
        Ajuste ajuste = Crear("Protegido al aplicarlo", Hacer.EnUsuario(Ruta, "Uno", 1));
        ContestarSiATodo();
        Assert.Equal(Resultado.ConAvisos, Motor.Ejecutar("Prueba", [ajuste], [], DeMesa()));

        EstadoDeAjuste estado = Assert.Single(EstadoAjustes.Calcular(DeMesa(), [ajuste], Respaldo.AbrirOCrear(), conBloqueos: true));

        Assert.Equal((EstadoAjuste.ProtegidoPorWindows, "Windows no dejó cambiarlo la última vez"), (estado.Estado, estado.Motivo));
        Assert.True(estado.Cambios[0].Guardada is { Aplicado: false });
        Assert.True(estado.SePuedeDeshacer);
        // Sin el respaldo no se puede saber: parece uno pendiente más.
        Assert.Equal(EstadoAjuste.Pendiente, EstadoAjustes.Calcular(DeMesa(), [ajuste], respaldo: null, conBloqueos: true)[0].Estado);
    }

    [Fact]
    public void Lo_que_no_hay_aqui_o_no_conviene_sale_con_su_motivo()
    {
        Ajuste sinServicio = Crear("Sin servicio", new CambioServicio("ServicioQueNoExiste"));
        Ajuste ilegible = Crear("Ilegible", new CambioIlegible(Ruta, "Uno"));
        Ajuste mezcla = Crear("Mezcla", new CambioServicio("ServicioQueNoExiste"), new CambioIlegible(Ruta, "Dos"));
        var noConviene = new Ajuste
        {
            Modulo = 3,
            Titulo = "No conviene",
            Explicacion = "Solo para la prueba.",
            Perfiles = Perfil.Ninguno,
            Cambios = [Hacer.EnUsuario(Ruta, "Uno", 1)],
            Bloqueo = _ => "este equipo no lo necesita",
        };
        var sinRespuesta = new Ajuste
        {
            Modulo = 3,
            Titulo = "Sin respuesta",
            Explicacion = "Solo para la prueba.",
            Perfiles = Perfil.Ninguno,
            Cambios = [Hacer.EnUsuario(Ruta, "Uno", 1)],
            Bloqueo = _ => throw new InvalidOperationException("no contesta"),
        };

        IReadOnlyList<EstadoDeAjuste> estados = EstadoAjustes.Calcular(
            DeMesa(), [sinServicio, ilegible, mezcla, noConviene, sinRespuesta], respaldo: null, conBloqueos: true);

        Assert.Equal(
            [EstadoAjuste.NoDisponibleAqui, EstadoAjuste.NoSeSabe, EstadoAjuste.NoDisponibleAqui, EstadoAjuste.NoSeOfrece, EstadoAjuste.NoSeOfrece],
            estados.Select(e => e.Estado));
        Assert.Null(estados[0].Motivo);
        Assert.True(estados[0].Cambios[0] is { Leido: true, Existe: false, Ahora: null, Error: null });
        Assert.Equal("Acceso denegado.", estados[1].Motivo);
        Assert.True(estados[1].Cambios[0] is { Leido: false, Existe: false, Ahora: null, Quedara: null, Error: "Acceso denegado." });
        Assert.Equal("Acceso denegado.", estados[2].Motivo); // Uno no existe y el otro no se puede leer.
        Assert.Equal("este equipo no lo necesita", estados[3].Motivo);
        Assert.Equal("no se puede saber si conviene, así que no se toca (no contesta)", estados[4].Motivo);
        Assert.All(estados, estado => Assert.Equal(0, estado.Puestos));

        // Sin mirar si conviene, como hace --estado, sale como cualquier otro.
        Assert.Equal(EstadoAjuste.Pendiente,
            EstadoAjustes.Calcular(DeMesa(), [noConviene], respaldo: null, conBloqueos: false)[0].Estado);
    }

    [Fact]
    public void Todo_el_catalogo_con_el_respaldo_dice_que_se_puede_deshacer()
    {
        Windows.PonerValor(ClaveMmcss, "NetworkThrottlingIndex", 10);
        Ajuste sinLimite = Multimedia.Opciones()[3];
        Aplicar([sinLimite], DeMesa());

        IReadOnlyList<EstadoDeAjuste> estados = EstadoAjustes.Calcular(DeMesa(), conBloqueos: false);

        int esperados = Catalogo.Ajustes(DeMesa()).Count() + Modulo5Juegos.OpcionesMpo().Count() + Multimedia.Opciones().Count();
        Assert.Equal(esperados, estados.Count);
        EstadoDeAjuste puesto = Assert.Single(estados, e => e.Ajuste.Titulo == sinLimite.Titulo);
        Assert.Equal(EstadoAjuste.YaAplicado, puesto.Estado);
        Assert.True(puesto.SePuedeDeshacer);
        Assert.Equal(sinLimite.Grupo, puesto.GrupoDeDeshacer);
        Assert.Equal("10", puesto.Cambios[0].Guardada?.Valor); // Cómo estaba antes de cambiarlo.
        Assert.DoesNotContain(estados, e => e.Ajuste.Modulo == 2 && e.SePuedeDeshacer); // De eso no hay nada guardado.
    }

    [Fact]
    public void Estado_ensena_lo_de_siempre_y_ademas_Multimedia()
    {
        Windows.PonerValor(ClaveMmcss, "SystemResponsiveness", 20);
        Windows.PonerValor(ClaveMmcss, "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF));
        Equipo equipo = DeMesa();
        string nl = Environment.NewLine;

        string texto = LoQueSaleEnPantalla(() => EstadoAjustes.Mostrar(equipo));

        // Lo de la versión 1.1.0, letra por letra...
        var esperado = new StringBuilder();
        int modulo = 0;
        foreach (Ajuste ajuste in Catalogo.Ajustes(equipo))
        {
            if (ajuste.Modulo != modulo)
            {
                modulo = ajuste.Modulo;
                esperado.Append(nl).Append("  ").Append(Catalogo.NombreDelModulo(modulo)).Append(nl);
            }
            esperado.Append(ComoEnLaVersion1(ajuste));
        }
        esperado.Append(nl).Append("  SOLUCIÓN DE PARPADEOS (MPO)").Append(nl).Append(ComoEnLaVersion1(Modulo5Juegos.OpcionesMpo()[0]));
        // ...después, lo nuevo de Multimedia...
        IReadOnlyList<Ajuste> opciones = Multimedia.Opciones();
        esperado.Append(nl).Append("  MULTIMEDIA (MMCSS)").Append(nl)
            .Append(ComoEnLaVersion1(opciones[0]))
            .Append(ComoEnLaVersion1(opciones[2]))
            .Append("    Valores exactos de ahora:").Append(nl)
            .Append("      SystemResponsiveness: ").Append(Multimedia.Describir(20u)).Append(nl)
            .Append("      NetworkThrottlingIndex: ").Append(Multimedia.Describir(0xFFFFFFFFu)).Append(nl);
        // ...y al final el respaldo, como siempre.
        esperado.Append(nl).Append("  RESPALDO").Append(nl)
            .Append("    No hay respaldo guardado, así que no hay nada que revertir.").Append(nl);

        Assert.EndsWith(esperado.ToString(), texto);
        Assert.Matches(@"^\r?\n═+\r?\n  CÓMO ESTÁ CADA AJUSTE \(solo lectura\)\r?\n═+\r?\n$", texto[..^esperado.Length]);
        Assert.Contains("    [puesto] " + opciones[0].Titulo + nl, texto);
        Assert.Contains("    [sin poner] " + opciones[2].Titulo + nl, texto);
        Assert.Contains("NetworkThrottlingIndex: 4294967295 (0xFFFFFFFF)", texto);
        Assert.Empty(Windows.Sucesos);
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void La_medida_no_cuenta_este_programa()
    {
        uint propio = (uint)Environment.ProcessId;

        DatosMedicion medida = Medicion.Contar(
        [
            Proceso(propio, "MiOptimizadorWin11.exe", @"C:\Programas\MiOptimizadorWin11.exe", 300_000_000, ventana: true),
            Proceso(propio + 1, "notas.exe", @"C:\Programas\Notas\notas.exe", 50_000_000, ventana: true),
            Proceso(propio + 2, "servicio.exe", Rutas.System32 + @"\servicio.exe", 10_000_000, ventana: false),
        ]);

        Assert.Equal((2, 60_000_000L, 1), (medida.Procesos, medida.MemoriaPrivada, medida.AppsAbiertas));
    }

    [Fact]
    public void La_comparacion_tiene_los_mismos_numeros_que_la_consola()
    {
        var antes = new DatosMedicion
        {
            Fecha = new DateTime(2026, 12, 20, 10, 0, 0),
            MemoriaPrivada = 2L << 30,
            Procesos = 150,
            AppsAbiertas = 3,
            DiscoLibre = 100L << 30,
            ArranqueMs = 65356,
            Arranque = "2026-12-20T02:57:08.4629016Z",
        };
        var ahora = new DatosMedicion
        {
            Fecha = new DateTime(2026, 12, 20, 11, 0, 0),
            MemoriaPrivada = 1L << 30,
            Procesos = 140,
            AppsAbiertas = 4,
            DiscoLibre = 101L << 30,
            ArranqueMs = 65356,
            Arranque = "2026-12-20T02:57:08.4629016Z",
        };

        ComparacionMedicion comparacion = Medicion.Comparar(antes, ahora);

        Assert.True(comparacion is { HayArranque: true, MismoArranque: true, AppsDistintas: true });
        Assert.Equal(4, comparacion.Filas.Count);
        Assert.Equal(-1024.0, comparacion.Filas[0].Diferencia); // MB
        Assert.Equal(-10.0, comparacion.Filas[1].Diferencia);
        Assert.Equal(1.0, comparacion.Filas[2].Diferencia); // GB
        Assert.Null(comparacion.Filas[3].Ahora); // Un arranque no se compara consigo mismo.
        Assert.Null(comparacion.Filas[3].Diferencia);
        Assert.True(Medicion.Comparar(null, ahora) is { Antes: null, AppsDistintas: false, MismoArranque: false });

        string texto = LoQueSaleEnPantalla(() => Medicion.Mostrar(antes, ahora));
        Assert.Matches(@"Último arranque\s+65[.,]4 s\s+—\s+—", texto);
        Assert.Contains("Antes había 3 programas con ventana y ahora hay 4", texto);
        Assert.Contains("Windows no ha medido ningún arranque nuevo", texto);
    }

    [Fact]
    public void La_medida_se_guarda_entera_o_no_se_guarda()
    {
        var medida = new DatosMedicion { Fecha = DateTime.Now, MemoriaPrivada = 1, Procesos = 2, AppsAbiertas = 3, DiscoLibre = 4 };

        Assert.Null(Medicion.Guardar(medida));
        Assert.False(File.Exists(Rutas.ArchivoMedicion + ".tmp")); // El archivo de paso ya no está.
        Assert.Contains("\"Procesos\": 2", File.ReadAllText(Rutas.ArchivoMedicion)); // Los nombres de siempre.
        Assert.Equal(2, Medicion.LeerConError().Medida?.Procesos);

        File.WriteAllText(Rutas.ArchivoMedicion, "{ esto no es una medida");
        (DatosMedicion? rota, string? error) = Medicion.LeerConError();
        Assert.Null(rota);
        Assert.NotNull(error);

        File.Delete(Rutas.ArchivoMedicion);
        Directory.CreateDirectory(Rutas.ArchivoMedicion); // Algo ocupa su sitio: no se puede guardar, pero no se rompe nada.
        Assert.NotNull(Medicion.Guardar(medida));
    }

    [Fact]
    public void TEMP_es_la_carpeta_temporal_de_la_persona_y_no_la_del_administrador()
    {
        string perfil = Sesion.Actual.Perfil;
        // Sin nada apuntado, la de siempre.
        Assert.Equal(Path.Combine(perfil, @"AppData\Local\Temp\app.exe"), Arranque.Expandir(@"%TEMP%\app.exe"));

        Windows.PonerValor(@"HKCU\Environment", "TEMP", @"%USERPROFILE%\Temporales", RegistryValueKind.ExpandString);
        Assert.Equal(Path.Combine(perfil, @"Temporales\app.exe"), Arranque.Expandir(@"%TEMP%\app.exe"));
        Assert.Equal(Path.Combine(perfil, @"Temporales\app.exe"), Arranque.Expandir(@"%tmp%\app.exe"));

        Windows.PonerValor(@"HKCU\Environment", "TEMP", "", RegistryValueKind.ExpandString);
        Windows.PonerValor(@"HKCU\Environment", "TMP", @"%LOCALAPPDATA%\Temp", RegistryValueKind.ExpandString);
        Assert.Equal(Path.Combine(perfil, @"AppData\Local\Temp\app.exe"), Arranque.Expandir(@"%TMP%\app.exe"));
        Assert.Equal(Path.Combine(perfil, @"AppData\Roaming\app.exe"), Arranque.Expandir(@"%APPDATA%\app.exe"));
        Assert.Empty(Windows.Sucesos);
    }

    private static Ajuste Crear(string titulo, params Cambio[] cambios) => new()
    {
        Modulo = 3,
        Titulo = titulo,
        Explicacion = "Solo para la prueba.",
        Perfiles = Perfil.Ninguno,
        Cambios = cambios,
    };

    private static ProcesoInfo Proceso(uint pid, string nombre, string ruta, long bytes, bool ventana) =>
        new() { Pid = pid, PidPadre = 1, Nombre = nombre, Ruta = ruta, Bytes = bytes, TieneVentana = ventana };

    /// <summary>Lo que escribía --estado en la versión 1.1.0 para un ajuste, copiado tal cual, para comparar.</summary>
    private static string ComoEnLaVersion1(Ajuste ajuste)
    {
        int existentes = 0, puestos = 0;
        var detalle = new List<string>();
        foreach (Cambio cambio in ajuste.Cambios)
        {
            try
            {
                EntradaRespaldo actual = cambio.Capturar();
                if (!cambio.ExisteAqui(actual))
                {
                    detalle.Add($"{cambio.Ubicacion}: no existe o no está disponible en este equipo");
                    continue;
                }
                existentes++;
                if (cambio.YaAplicado(actual)) puestos++;
                detalle.Add($"{cambio.Ubicacion}: {cambio.Describir(actual)}");
            }
            catch (Exception e)
            {
                detalle.Add($"{cambio.Ubicacion}: no se puede leer ({e.Message})");
            }
        }

        string marca = existentes == 0 ? "[no disponible aquí]"
            : puestos == existentes ? "[puesto]"
            : puestos == 0 ? "[sin poner]"
            : "[a medias]";
        var texto = new StringBuilder();
        texto.Append(Consola.QuitarCaracteresDeControl($"    {marca} {ajuste.Titulo}")).Append(Environment.NewLine);
        foreach (string linea in detalle) texto.Append(Consola.QuitarCaracteresDeControl("      " + linea)).Append(Environment.NewLine);
        return texto.ToString();
    }

    /// <summary>Lo que el programa escribe en la consola mientras hace eso.</summary>
    private static string LoQueSaleEnPantalla(Action hacer)
    {
        var pantalla = new StringWriter();
        TextWriter consola = Console.Out;
        Console.SetOut(pantalla);
        try
        {
            hacer();
        }
        finally
        {
            Console.SetOut(consola);
        }
        return pantalla.ToString();
    }

    /// <summary>Como el de los Widgets cuando Windows los protege: se puede leer, pero no cambiar.</summary>
    private sealed class CambioProtegido(string ruta, string nombre)
        : CambioRegistro(true, ruta, nombre, RegistryValueKind.DWord, 1)
    {
        public const string Motivo = "Windows no deja que otros programas lo cambien";

        public override string? Proteccion(EntradaRespaldo actual) => Motivo;
    }

    /// <summary>Uno que Windows no deja ni leer.</summary>
    private sealed class CambioIlegible(string ruta, string nombre)
        : CambioRegistro(true, ruta, nombre, RegistryValueKind.DWord, 1)
    {
        public override EntradaRespaldo Capturar() => throw new UnauthorizedAccessException("Acceso denegado.");
    }
}
