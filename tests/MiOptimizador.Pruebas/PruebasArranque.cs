using Microsoft.Win32;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>Apps de inicio: se apagan con la marca de Windows, sin borrarlas, y vuelven exactamente a como estaban.</summary>
public sealed class PruebasArranque : PruebaSimulada
{
    private const string Run = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunDeTodos = @"HKLM\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32 = @"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Marcas = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    private const string MarcasDeTodos = @"HKLM\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    private readonly string _apps;

    public PruebasArranque()
    {
        _apps = CarpetaDePrueba("Apps");
        Windows.PonerValor(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer", "Otra", 1);
        Windows.PonerValor(@"HKLM\Software\Microsoft\Windows\CurrentVersion\Explorer", "Otra", 1);
    }

    [Theory]
    [InlineData("Run", true)]
    [InlineData("Run", false)]
    [InlineData("Run32", false)]
    [InlineData("StartupFolder", true)]
    [InlineData("StartupFolder", false)]
    public void Apagar_una_app_cambia_solo_su_marca_y_se_puede_deshacer(string grupo, bool deUsuario)
    {
        string nombre = CrearApp(grupo, deUsuario);
        List<string> antes = Windows.Foto();
        AppDeInicio app = Assert.Single(Arranque.Listar());
        Assert.True(app.Habilitada);

        Elegir("1");

        byte[] marca = Assert.IsType<byte[]>(Windows.Valor((deUsuario ? Marcas : MarcasDeTodos) + grupo, nombre));
        Assert.Equal(12, marca.Length);
        Assert.Equal(3, marca[0]);
        Assert.InRange(DateTime.FromFileTimeUtc(BitConverter.ToInt64(marca, 4)), DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow);
        AppDeInicio apagada = Assert.Single(Arranque.Listar()); // Sigue en la lista: la entrada original no se borra.
        Assert.False(apagada.Habilitada);

        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void Volver_a_encenderla_devuelve_la_marca_original_byte_a_byte()
    {
        string nombre = CrearApp("Run", deUsuario: true);
        byte[] original = [6, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8]; // Par: activada. No siempre es 02 con ceros.
        Windows.PonerValor(Marcas + "Run", nombre, original, RegistryValueKind.Binary);

        Elegir("1");
        Assert.False(Assert.Single(Arranque.Listar()).Habilitada);
        Elegir("1");

        Assert.Equal(original, Windows.Valor(Marcas + "Run", nombre));
        Assert.False(Respaldo.Existe); // No queda nada por deshacer.
    }

    [Fact]
    public void Encender_una_que_estaba_apagada_tambien_se_puede_deshacer()
    {
        string nombre = CrearApp("Run", deUsuario: true);
        Windows.PonerValor(Marcas + "Run", nombre, new byte[] { 3, 0, 0, 0, 9, 9, 9, 9, 9, 9, 9, 9 }, RegistryValueKind.Binary);
        List<string> antes = Windows.Foto();

        Elegir("1");
        Assert.Equal(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, Windows.Valor(Marcas + "Run", nombre));
        Assert.Equal(Resultado.Correcto, Revision.Ejecutar(DeMesa()));

        Reversion.Ejecutar(DeMesa());
        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void Si_se_corta_al_encender_una_no_se_ofrece_apagarla_y_se_puede_deshacer()
    {
        string nombre = CrearApp("Run", deUsuario: true);
        Windows.PonerValor(Marcas + "Run", nombre, new byte[] { 3, 0, 0, 0, 9, 9, 9, 9, 9, 9, 9, 9 }, RegistryValueKind.Binary);
        List<string> antes = Windows.Foto();
        var encender = new CambioArranque(deUsuario: true, "Run", nombre, activar: true);
        EntradaRespaldo actual = encender.Capturar();
        Respaldo.AbrirOCrear().GuardarOriginales([actual]);
        encender.Aplicar(actual); // Y aquí se cierra la ventana, sin apuntar el resultado.

        Revision.Informe informe = Revision.Comparar(Respaldo.AbrirOCrear(), DeMesa());
        Assert.Empty(informe.Perdidos);
        Assert.Contains("no consta", Assert.Single(informe.Notas));

        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void Una_por_una_solo_apaga_las_que_se_aceptan()
    {
        Windows.PonerValor(Run, "A", Programa("a.exe"), RegistryValueKind.String);
        Windows.PonerValor(Run, "B", Programa("b.exe"), RegistryValueKind.String);
        Windows.PonerValor(Run, "C", Programa("c.exe"), RegistryValueKind.String);

        Escribir("T", "N", "S", "", "S"); // A no, B sí, C Intro (que es no) y aplicar.
        Modulo7Inicio.Menu(DeMesa(), SinAntivirusRaro());

        Assert.Equal(["B"], Arranque.Listar().Where(app => !app.Habilitada).Select(app => app.Nombre));
    }

    [Fact]
    public void En_simulacion_no_cambia_ninguna()
    {
        CrearApp("Run", deUsuario: true);
        Motor.Simulacion = true;

        Elegir("1");

        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Desde_la_ventana_se_apaga_y_se_vuelve_a_encender_sin_preguntar()
    {
        string nombre = CrearApp("Run", deUsuario: true);
        List<string> antes = Windows.Foto();

        Assert.Equal(Resultado.Correcto, Modulo7Inicio.Cambiar(Assert.Single(Arranque.Listar()), [], SinAntivirusRaro(), DeMesa()));
        Assert.False(Assert.Single(Arranque.Listar()).Habilitada);
        Assert.NotNull(Windows.Valor(Marcas + "Run", nombre));

        // Encenderla otra vez devuelve la marca de antes: no queda nada que deshacer.
        Assert.Equal(Resultado.Correcto, Modulo7Inicio.Cambiar(Assert.Single(Arranque.Listar()), [], SinAntivirusRaro(), DeMesa()));
        Assert.Equal(antes, Windows.Foto());
        Assert.False(Respaldo.Existe);
    }

    [Fact]
    public void Desde_la_ventana_una_protegida_tampoco_se_apaga()
    {
        Windows.PonerValor(Run, "Defensa", $"\"{Rutas.System32}\\cmd.exe\"", RegistryValueKind.String);

        Assert.Equal(Resultado.NoSeHaHecho, Modulo7Inicio.Cambiar(Assert.Single(Arranque.Listar()), [], SinAntivirusRaro(), DeMesa()));

        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void La_seguridad_Windows_y_los_controladores_no_se_tocan()
    {
        var fabricantes = new Dictionary<string, string>
        {
            [@"C:\Escudo\motor.exe"] = "Escudo Security S.L.",
            [@"C:\Otra\panel.exe"] = "Escudo",
            [@"C:\Sonido\panel.exe"] = "Sonidos Semiconductor Corp.",
            [@"C:\Microsoft\nube.exe"] = "Microsoft Corporation",
        };
        var intocables = new AppsIntocables([@"C:\Escudo\motor.exe", Rutas.Windows + @"\defensa.exe"],
            ["@oem4.inf,%marca%;Sonidos", "Microsoft"], ruta => fabricantes.GetValueOrDefault(ruta, ""));

        Assert.Contains("seguridad", intocables.Motivo(App(@"C:\Escudo\ayudante\aviso.exe"))); // Misma carpeta.
        Assert.Contains("antivirus", intocables.Motivo(App(@"C:\Otra\panel.exe"))); // Mismo fabricante.
        Assert.Contains("controlador", intocables.Motivo(App(@"C:\Sonido\panel.exe")));
        Assert.Contains("Windows", intocables.Motivo(App(Rutas.System32 + @"\SecurityHealthSystray.exe")));
        Assert.Contains("no encuentro", intocables.Motivo(App("")));
        Assert.Contains("Tienda", intocables.Motivo(new AppDeInicio("Una", "", true)));
        Assert.Null(intocables.Motivo(App(@"C:\Microsoft\nube.exe"))); // Ser de Microsoft no basta.
        Assert.Null(intocables.Motivo(App(@"C:\Musica\musica.exe")));
        Assert.Null(intocables.Motivo(App(@"C:\Escudos\juego.exe"))); // Se parece, pero es otra carpeta.

        // Si no se sabe cuál es el antivirus, podría ser cualquiera.
        Assert.NotNull(new AppsIntocables(null, [], _ => "").Motivo(App(@"C:\Musica\musica.exe")));
        Assert.NotNull(new AppsIntocables([], [], _ => "").Motivo(App(@"C:\Musica\musica.exe")));
    }

    [Fact]
    public void Una_protegida_no_se_apaga_aunque_se_elija()
    {
        Windows.PonerValor(Run, "Defensa", $"\"{Rutas.System32}\\cmd.exe\"", RegistryValueKind.String);

        Elegir("1");
        Escribir("T", "S", "S");
        Modulo7Inicio.Menu(DeMesa(), SinAntivirusRaro());

        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Entiende_las_distintas_formas_de_escribir_la_orden()
    {
        string ruta = Path.Combine(_apps, "mis programas", "app.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(ruta, "");

        Assert.Equal(ruta, Arranque.BuscarEjecutable($"\"{ruta}\" --oculto"));
        Assert.Equal(ruta, Arranque.BuscarEjecutable($"{ruta} --oculto")); // Sin comillas y con espacios.
        Assert.Equal(ruta, Arranque.BuscarEjecutable(ruta));
        Assert.Equal(Rutas.System32 + @"\cmd.exe", Arranque.BuscarEjecutable(@"%windir%\system32\cmd.exe /c algo"), ignoreCase: true);
        Assert.Equal(Rutas.System32 + @"\rundll32.exe", Arranque.BuscarEjecutable("rundll32 algo.dll,Entrada"), ignoreCase: true);
        Assert.Equal("", Arranque.BuscarEjecutable(@"C:\no\existe.exe"));
    }

    [Fact]
    public void Del_respaldo_solo_se_aceptan_marcas_de_inicio()
    {
        Assert.Null(CambioArranque.DeRespaldo(new EntradaRespaldo { Id = @"registro:HKLM\SYSTEM\CurrentControlSet\Services\X|Start" }));
        Assert.Null(CambioArranque.DeRespaldo(new EntradaRespaldo { Id = @"registro:HKCU\Software\Microsoft\Windows\CurrentVersion\Run|App" }));
        Assert.Null(CambioArranque.DeRespaldo(new EntradaRespaldo
        {
            Id = @"registro:HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run\..\Otra|App",
        }));

        // Y dentro de ellas, solo marcas: nunca otro tipo de valor.
        var manipulada = new EntradaRespaldo
        {
            Id = @"registro:HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run|App",
            Existia = true,
            TipoValor = nameof(RegistryValueKind.String),
            Valor = "otra cosa",
        };
        CambioArranque cambio = Assert.IsType<CambioArranque>(CambioArranque.DeRespaldo(manipulada));
        Assert.Throws<InvalidDataException>(() => cambio.Restaurar(manipulada));
        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Si_la_app_se_desinstala_no_se_reclama_y_al_revertir_no_deja_rastro()
    {
        string nombre = CrearApp("Run", deUsuario: true);
        Elegir("1");
        Windows.BorrarValor(true, @"Software\Microsoft\Windows\CurrentVersion\Run", nombre);

        Assert.Empty(Revision.Comparar(Respaldo.AbrirOCrear(), DeMesa()).Perdidos);
        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));
        Assert.Null(Windows.Valor(Marcas + "Run", nombre));
    }

    [Fact]
    public void Si_se_desinstala_con_su_marca_no_queda_la_carpeta_del_Registro()
    {
        string nombre = CrearApp("Run", deUsuario: true);
        Elegir("1");
        Windows.BorrarValor(true, @"Software\Microsoft\Windows\CurrentVersion\Run", nombre);
        Windows.BorrarValor(true, @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", nombre);

        Assert.Equal(Resultado.Correcto, Reversion.Ejecutar(DeMesa()));

        Assert.DoesNotContain(Windows.Foto(), linea => linea.Contains("StartupApproved"));
    }

    [Fact]
    public void Encender_una_que_Windows_no_dejo_apagar_funciona_a_la_primera()
    {
        string nombre = CrearApp("Run", deUsuario: true);
        Windows.Protegidos.Add($"{Marcas}Run|{nombre}");
        Elegir("1");
        Windows.Protegidos.Clear();
        // Después la apaga la persona en el Administrador de tareas.
        Windows.PonerValor(Marcas + "Run", nombre, new byte[] { 3, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1 }, RegistryValueKind.Binary);

        Elegir("1");

        Assert.True(Assert.Single(Arranque.Listar()).Habilitada);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public void Al_encender_la_ultima_no_queda_ni_la_carpeta_del_Registro(int primera, int segunda)
    {
        Windows.PonerValor(Run, "App 1", Programa("1.exe"), RegistryValueKind.String);
        Windows.PonerValor(Run, "App 2", Programa("2.exe"), RegistryValueKind.String);
        List<string> antes = Windows.Foto();
        Elegir("App 1");
        Elegir("App 2");

        Elegir("App " + primera);
        Elegir("App " + segunda);

        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void Una_marca_que_no_es_de_Windows_no_se_toca()
    {
        string nombre = CrearApp("Run", deUsuario: true);
        Windows.PonerValor(Marcas + "Run", nombre, 1);
        Windows.Sucesos.Clear();

        Elegir("1");

        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Una_marca_danada_en_el_respaldo_no_impide_revertir_lo_demas()
    {
        Windows.PonerValor(Run, "App 1", Programa("1.exe"), RegistryValueKind.String);
        Windows.PonerValor(Run, "App 2", Programa("2.exe"), RegistryValueKind.String);
        Windows.PonerValor(Marcas + "Run", "App 1", new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        Elegir("App 1");
        Elegir("App 2");
        string json = File.ReadAllText(Rutas.ArchivoRespaldo);
        File.WriteAllText(Rutas.ArchivoRespaldo, json.Replace("\"020000000000000000000000\"", "\"esto no vale\""));

        Assert.Equal(Resultado.ConAvisos, Reversion.Ejecutar(DeMesa()));

        Assert.Equal(["App 2"], Arranque.Listar().Where(app => app.Habilitada).Select(app => app.Nombre));
    }

    [Fact]
    public void La_memoria_incluye_los_WebView2_que_abre_la_app()
    {
        List<GrupoApp> abiertas = Procesos.Agrupar(
        [
            Proceso(11, 1, "correo.exe", @"C:\Apps\Correo\correo.exe", 50),
            Proceso(13, 11, Procesos.WebView2, @"C:\Edge\" + Procesos.WebView2, 200),
            Proceso(21, 1, "musica.exe", @"C:\Apps\Musica\musica.exe", 70),
        ]);

        // Se abre con un ayudante que ya se ha cerrado, pero está en la misma carpeta.
        Assert.Equal(250, Procesos.DeUnaApp(@"C:\Apps\Correo\arranque.exe", abiertas).Sum(grupo => grupo.Bytes));
        Assert.Empty(Procesos.DeUnaApp(@"C:\Apps\Correo2\correo.exe", abiertas));
        Assert.Empty(Procesos.DeUnaApp(@"C:\suelto.exe", abiertas)); // En C:\ hay de todo: no vale la carpeta.
        Assert.Empty(Procesos.DeUnaApp("", abiertas));
    }

    /// <param name="cual">El número de la lista o el nombre de la app.</param>
    private void Elegir(string cual)
    {
        int posicion = Arranque.Listar().FindIndex(app => app.Nombre == cual);
        string numero = posicion < 0 ? cual : (posicion + 1).ToString();
        // El número, sí a aplicar, Intro en la pausa y 0 para volver.
        Escribir(numero, "S", "", "0");
        Modulo7Inicio.Menu(DeMesa(), SinAntivirusRaro());
        ContestarSiATodo();
    }

    private string CrearApp(string grupo, bool deUsuario)
    {
        if (grupo == "StartupFolder")
        {
            File.WriteAllText(Path.Combine(Arranque.CarpetaInicio(deUsuario), "mi app.exe"), "");
            return "mi app.exe";
        }
        string ruta = grupo == "Run32" ? Run32 : deUsuario ? Run : RunDeTodos;
        Windows.PonerValor(ruta, "Mi app", Programa("miapp.exe") + " --oculto", RegistryValueKind.String);
        return "Mi app";
    }

    private string Programa(string nombre)
    {
        string ruta = Path.Combine(_apps, nombre);
        File.WriteAllText(ruta, "");
        return $"\"{ruta}\"";
    }

    private static AppsIntocables SinAntivirusRaro() => new([@"C:\Escudo\motor.exe"], [], _ => "");

    private static AppDeInicio App(string ejecutable) => new("Una app", "tu usuario", true)
    {
        Sitio = new SitioDeInicio(true, "Run", "", "tu usuario"),
        Entrada = "Una app",
        Ejecutable = ejecutable,
    };

    private static ProcesoInfo Proceso(uint pid, uint padre, string nombre, string ruta, long bytes) =>
        new() { Pid = pid, PidPadre = padre, Nombre = nombre, Ruta = ruta, Bytes = bytes, Creacion = pid };
}
