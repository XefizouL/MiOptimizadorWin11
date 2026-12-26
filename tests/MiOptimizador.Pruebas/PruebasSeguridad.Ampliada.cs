using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>
/// Lo que añade la versión 2.1 a la auditoría: las tres preguntas del perfil, las comprobaciones nuevas (Defender por
/// dentro, núcleo, cuentas, red local, rastros y eventos) y el informe para compartir sin nombres. Todo sobre el Windows
/// simulado: nada de esto toca el equipo donde se pasan las pruebas.
/// </summary>
public sealed partial class PruebasSeguridad
{
    private const string Exclusiones = @"HKLM\SOFTWARE\Microsoft\Windows Defender\Exclusions";
    private const string ExclusionesDeDirectiva = @"HKLM\SOFTWARE\Policies\Microsoft\Windows Defender\Exclusions";
    private const string AsrDeDirectiva =
        @"HKLM\SOFTWARE\Policies\Microsoft\Windows Defender\Windows Defender Exploit Guard\ASR\Rules";
    private const string Winlogon = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
    private const string Schannel = @"HKLM\SYSTEM\CurrentControlSet\Control\SecurityProviders\SCHANNEL\Protocols";
    private const string Ifeo = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";
    private const string Servicios = @"HKLM\SYSTEM\CurrentControlSet\Services";
    private const string TituloNombres = "Nombres en la red local";
    private const string Wininit = "Microsoft-Windows-Wininit";
    private const string RegistroDefender = "Microsoft-Windows-Windows Defender/Operational";
    private const string ProveedorDefender = "Microsoft-Windows-Windows Defender";
    private const string RegistroCortafuegos = "Microsoft-Windows-Windows Firewall With Advanced Security/Firewall";
    private const string ProveedorCortafuegos = "Microsoft-Windows-Windows Firewall With Advanced Security";

    // ---------- Las tres preguntas del perfil ----------

    [Theory]
    [InlineData(false, "Escritorio")]
    [InlineData(true, "Portátil")]
    public void Sin_contestar_las_preguntas_propone_el_tipo_de_equipo_segun_la_bateria(bool bateria, string tipo)
    {
        _fuentes.Bateria = bateria;

        InformeSeguridad informe = Auditoria.Revisar();

        Assert.NotNull(informe.Perfil);
        Assert.False(informe.Perfil.Elegido);
        Assert.Equal(tipo + " · Uso diario · Sin carpetas compartidas ni NAS", informe.Perfil.Describir());
        Assert.False(File.Exists(Rutas.ArchivoPreferencias)); // Proponer no guarda nada.
    }

    [Fact]
    public void Las_respuestas_se_guardan_aparte_del_respaldo_y_no_cambian_Windows()
    {
        Assert.Null(CarpetaDatos.Problema);
        List<string> antes = Windows.Foto();
        var perfil = new PerfilEquipo(TipoDeEquipo.Portatil, UsoDelEquipo.Gaming, RedLocal: true);

        Assert.Null(Auditoria.GuardarPerfil(perfil));

        PerfilEquipo? guardado = Auditoria.PerfilGuardado();
        Assert.Equal(perfil with { Elegido = true }, guardado);
        Assert.Equal(guardado, Auditoria.Revisar().Perfil);
        Assert.True(File.Exists(Rutas.ArchivoPreferencias));
        Assert.False(Respaldo.Existe);
        Assert.Empty(Windows.Sucesos);
        Assert.Equal(antes, Windows.Foto());
    }

    [Fact]
    public void El_tema_y_las_respuestas_se_guardan_sin_borrarse_el_uno_al_otro()
    {
        Assert.Null(Preferencias.Cambiar(datos => datos.Tema = "Oscuro"));
        Assert.Null(Auditoria.GuardarPerfil(new PerfilEquipo(TipoDeEquipo.Escritorio, UsoDelEquipo.TrabajoOEstudio, false)));
        Assert.Null(Preferencias.Cambiar(datos => datos.Tema = "Claro"));

        DatosPreferencias datos = Preferencias.Leer();

        Assert.Equal("Claro", datos.Tema);
        Assert.Equal("Escritorio", datos.TipoDeEquipo);
        Assert.Equal("TrabajoOEstudio", datos.Uso);
        Assert.False(datos.RedLocal);
    }

    [Theory]
    [InlineData("esto no es JSON")]
    [InlineData("""{"TipoDeEquipo":"Tableta","Uso":"Diario","RedLocal":false}""")]
    [InlineData("""{"TipoDeEquipo":"7","Uso":"Diario","RedLocal":false}""")]
    [InlineData("""{"TipoDeEquipo":"Portatil","Uso":"Diario"}""")]
    [InlineData("""{"TipoDeEquipo":"Portatil","Uso":"Diario","RedLocal":"no"}""")]
    public void Unas_preferencias_rotas_o_raras_se_ignoran_sin_fallar(string contenido)
    {
        File.WriteAllText(Rutas.ArchivoPreferencias, contenido);

        Assert.Null(Auditoria.PerfilGuardado());
        Assert.False(Auditoria.Revisar().Perfil!.Elegido); // Se usa el propuesto.
    }

    [Fact]
    public void Con_cada_perfil_se_mira_primero_lo_que_mas_le_importa()
    {
        InformeSeguridad informe = Auditoria.Revisar(Perfil(portatil: true, gaming: true, redLocal: true));
        string texto = informe.ComoTexto();

        Assert.Equal(
        [
            "Cifrado del disco", "Protección DMA del kernel", "Cortafuegos", TituloNombres, "Requisitos de los antitrampas",
            "Arranque seguro", "Chip de seguridad (TPM)", "Firma SMB", "SMBv1 (protocolo antiguo)", "Antivirus", "Actualizaciones",
        ], informe.Prioridades);
        Assert.StartsWith("Con tu perfil, mira primero: «Cifrado del disco» (BIEN), «Protección DMA del kernel» (BIEN), ",
            informe.TextoPrioridades());
        Assert.Contains(informe.TextoPrioridades()!, texto);
        Assert.Contains("Perfil: Portátil · Gaming con antitrampas · Con carpetas compartidas, NAS o impresoras en red" +
            Environment.NewLine, texto);
        Assert.Contains("- **Perfil:** Portátil · Gaming con antitrampas", informe.ComoMarkdown());

        Assert.Equal(["Antivirus", "Actualizaciones"], Auditoria.Revisar(Perfil()).Prioridades);
    }

    [Theory]
    [InlineData(false, "Amarillo")]
    [InlineData(true, "Rojo")]
    public void Un_disco_sin_cifrar_es_un_riesgo_en_un_portatil(bool portatil, string color)
    {
        _fuentes.Cifrado = CifradoBitLocker.Desactivado;

        EsDeColor(color, Punto("Cifrado del disco", Perfil(portatil: portatil)));
    }

    // ---------- Defender por dentro ----------

    [Fact]
    public void Una_exclusion_concreta_conviene_revisarla_y_una_muy_amplia_es_un_riesgo()
    {
        Windows.PonerValor(Exclusiones + @"\Paths", @"D:\Juegos\MiJuego", 0);

        PuntoSeguridad concreta = Punto("Exclusiones del antivirus");
        EsDeColor("Amarillo", concreta);
        Assert.True(concreta.EsLista);
        Assert.Contains(@"REVISAR: Carpeta o archivo: D:\Juegos\MiJuego", concreta.Detalle);

        Windows.PonerValor(Exclusiones + @"\Paths", @"C:\", 0);

        PuntoSeguridad amplia = Punto("Exclusiones del antivirus");
        EsDeColor("Rojo", amplia);
        Assert.Equal(@"RIESGO: Carpeta o archivo: C:\", amplia.Detalle[1]); // Lo peor, primero.
        Assert.Empty(Windows.Sucesos); // Solo las enseña: no quita ninguna.
    }

    [Fact]
    public void Tambien_mira_las_exclusiones_puestas_por_una_directiva()
    {
        Windows.PonerValor(ExclusionesDeDirectiva + @"\Paths", @"%TEMP%\Herramientas", 0);
        Windows.PonerValor(ExclusionesDeDirectiva + @"\Extensions", ".ps1", 0);

        PuntoSeguridad punto = Punto("Exclusiones del antivirus");

        EsDeColor("Rojo", punto);
        Assert.StartsWith("Hay 2 exclusiones muy amplias", punto.Resumen);
        Assert.Contains(@"RIESGO: Carpeta o archivo: %TEMP%\Herramientas (puesta por una directiva)", punto.Detalle);
        Assert.Contains("RIESGO: Tipo de archivo: .ps1 (puesta por una directiva)", punto.Detalle);
    }

    [Fact]
    public void Las_exclusiones_que_da_Defender_tambien_cuentan_y_no_se_repiten()
    {
        _fuentes.PreferenciasDeDefender = FuentesSeguridadSimuladas.PreferenciasSanas with
        {
            ProcesosExcluidos = ["powershell.exe"],
            ExtensionesExcluidas = ["log"],
        };
        Windows.PonerValor(Exclusiones + @"\Extensions", "LOG", 0); // La misma, escrita de otra manera.

        PuntoSeguridad punto = Punto("Exclusiones del antivirus");

        EsDeColor("Rojo", punto);
        Assert.Contains("RIESGO: Lo que abre el programa: powershell.exe", punto.Detalle);
        Assert.Single(punto.Detalle, linea => linea.Contains("Tipo de archivo", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(@"C:\", true)]
    [InlineData("D:", true)]
    [InlineData(@"C:\*", true)]
    [InlineData("*", true)]
    [InlineData(@"\\NAS\Compartida", true)]
    [InlineData(@"\\NAS\Compartida\Fotos", false)]
    [InlineData(@"C:\Users", true)]
    [InlineData(@"C:\Users\Ana", true)]
    [InlineData(@"C:\Users\Ana\AppData\Roaming", true)]
    [InlineData(@"C:\Users\Ana\AppData\Roaming\Programa", false)]
    [InlineData(@"C:\Users\Ana\Downloads", true)]
    [InlineData(@"%USERPROFILE%\Documents", true)]
    [InlineData(@"%USERPROFILE%\Documents\Partidas", false)]
    [InlineData(@"%TEMP%\Cosas", true)]
    [InlineData(@"D:\Temp\Cosas", true)]
    [InlineData(@"E:\Juegos\Steam", false)]
    [InlineData(@"""D:\Juegos\Mi Juego\""", false)]
    public void Reconoce_las_carpetas_que_abarcan_demasiado(string carpeta, bool amplia)
    {
        Assert.Equal(amplia, Auditoria.EsCarpetaAmplia(carpeta, @"C:\Users\Ana", @"C:\Users\Ana\AppData\Local\Tmp2"));
    }

    [Theory]
    [InlineData(0, "Amarillo")]
    [InlineData(1, "Verde")]
    [InlineData(2, "Verde")]
    [InlineData(-1, "SinDatos")]
    public void La_proteccion_en_la_nube_apagada_conviene_revisarla(int nube, string color)
    {
        _fuentes.PreferenciasDeDefender = FuentesSeguridadSimuladas.PreferenciasSanas with { Nube = Numero(nube) };
        EsDeColor(color, Punto("Protección en la nube"));
    }

    [Theory]
    [InlineData(0, "Amarillo")]
    [InlineData(1, "Verde")]
    [InlineData(2, "Amarillo")]
    [InlineData(-1, "SinDatos")]
    public void Las_aplicaciones_no_deseadas_se_tienen_que_bloquear(int pua, string color)
    {
        _fuentes.PreferenciasDeDefender = FuentesSeguridadSimuladas.PreferenciasSanas with { Pua = Numero(pua) };
        EsDeColor(color, Punto("Aplicaciones no deseadas (PUA)"));
    }

    [Theory]
    [InlineData(0, "Info")]
    [InlineData(1, "Verde")]
    [InlineData(2, "Info")]
    [InlineData(3, "Info")]
    [InlineData(-1, "SinDatos")]
    public void El_acceso_controlado_a_carpetas_es_opcional(int carpetas, string color)
    {
        _fuentes.PreferenciasDeDefender = FuentesSeguridadSimuladas.PreferenciasSanas with { Carpetas = Numero(carpetas) };
        EsDeColor(color, Punto("Acceso controlado a carpetas"));
    }

    [Fact]
    public void A_quien_juega_le_recuerda_probar_antes_en_modo_auditoria()
    {
        foreach (string titulo in new[] { "Acceso controlado a carpetas", "Reglas ASR" })
        {
            Assert.Contains("modo «Auditoría» unos días", Punto(titulo, Perfil(gaming: true)).Consejo);
            Assert.DoesNotContain("launchers", Punto(titulo, Perfil()).Consejo ?? "");
        }
    }

    [Fact]
    public void Las_reglas_ASR_solo_informan_y_manda_la_directiva()
    {
        const string Lsass = "9e6c4e1f-7d60-472f-ba1a-a39ef669e4b2";
        _fuentes.PreferenciasDeDefender = FuentesSeguridadSimuladas.PreferenciasSanas with
        {
            ReglasAsr = [Lsass.ToUpperInvariant()],
            AccionesAsr = [2],
        };
        Windows.PonerValor(AsrDeDirectiva, "{" + Lsass + "}", "1", RegistryValueKind.String);

        PuntoSeguridad punto = Punto("Reglas ASR");

        EsDeColor("Info", punto);
        Assert.Equal("1 en bloqueo, 0 en advertencia y 0 en auditoría, de 19 reglas.", punto.Resumen);
        Assert.Contains("BIEN: Robo de credenciales de LSASS: bloqueo (por una directiva).", punto.Detalle);
        Assert.Contains("INFORMACIÓN: Controladores firmados vulnerables: sin configurar.", punto.Detalle);
        Assert.Empty(Windows.Sucesos); // Solo las enseña: no activa ninguna.
    }

    [Fact]
    public void Con_otro_antivirus_los_ajustes_de_Defender_solo_informan()
    {
        _fuentes.Defender = FuentesSeguridadSimuladas.DefenderSano with { ModoEjecucion = "Passive Mode" };
        _fuentes.Antivirus =
        [
            new("Antivirus de ejemplo", EstadoProteccion.Activa, true),
            new("Microsoft Defender Antivirus", EstadoProteccion.Apagada, true),
        ];
        Windows.PonerValor(Exclusiones + @"\Paths", @"C:\", 0); // Defender no la usa mientras tanto.

        InformeSeguridad informe = Auditoria.Revisar();

        string[] deDefender =
        [
            "Exclusiones del antivirus", "Protección en la nube", "Aplicaciones no deseadas (PUA)", "Acceso controlado a carpetas",
            "Reglas ASR",
        ];
        foreach (string titulo in deDefender)
        {
            PuntoSeguridad punto = Assert.Single(informe.Puntos, candidato => candidato.Titulo == titulo);
            EsDeColor("Info", punto);
            Assert.Contains("«Antivirus de ejemplo»", punto.Resumen);
        }
    }

    // ---------- Núcleo y credenciales ----------

    [Theory]
    [InlineData("RunAsPPL", 1, true, "Verde")]
    [InlineData("RunAsPPL", 2, true, "Verde")]
    [InlineData("RunAsPPLBoot", 2, true, "Verde")]
    [InlineData("RunAsPPL", 2, false, "Amarillo")] // Pedida, pero todavía no se ha reiniciado.
    [InlineData("RunAsPPL", 0, false, "Amarillo")]
    [InlineData("", 0, false, "Amarillo")]
    [InlineData("", 0, true, "Verde")] // La ha puesto Windows por su cuenta.
    public void La_proteccion_LSA_vale_con_1_o_con_2_y_la_confirma_el_evento_de_arranque(string nombre, int valor,
        bool confirmada, string color)
    {
        if (nombre.Length > 0) Windows.PonerValor(Lsa, nombre, valor);
        if (confirmada) _fuentes.Eventos.Add(("System", FuentesSeguridadSimuladas.Evento(12, Wininit, DateTime.Now.AddMinutes(-1))));

        EsDeColor(color, Punto("Protección LSA"));
    }

    [Fact]
    public void Si_no_se_puede_mirar_el_evento_la_proteccion_LSA_pedida_vale()
    {
        Windows.PonerValor(Lsa, "RunAsPPL", 2);
        _fuentes.RegistrosIlegibles.Add("System");

        PuntoSeguridad punto = Punto("Protección LSA");

        EsDeColor("Verde", punto);
        Assert.Contains(punto.Detalle, linea => linea.StartsWith("No se ha podido mirar si arrancó protegido", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Professional", new uint[] { 2 }, new uint[] { 2 }, "Info")] // En Pro no existe.
    [InlineData("Enterprise", new uint[] { 1, 2 }, new uint[] { 2 }, "Amarillo")]
    [InlineData("Enterprise", new uint[] { 2 }, new uint[] { 2 }, "Amarillo")]
    [InlineData("Education", new uint[] { 1 }, new uint[] { 1 }, "Verde")]
    [InlineData("Professional", new uint[] { 1 }, new uint[] { 1 }, "Verde")]
    public void Credential_Guard_solo_se_pide_donde_existe(string edicion, uint[] configurados, uint[] enMarcha, string color)
    {
        Windows.PonerValor(VersionDeWindows, "EditionID", edicion, RegistryValueKind.String);
        _fuentes.DeviceGuard = new DatosDeviceGuard([1, 2, 3], configurados, enMarcha);

        EsDeColor(color, Punto("Credential Guard"));
    }

    [Theory]
    [InlineData(26200, -1, false, false, "Verde")] // Desde la 22H2 viene encendida.
    [InlineData(22000, -1, false, false, "Amarillo")]
    [InlineData(26200, 0, false, false, "Amarillo")]
    [InlineData(26200, 0, true, false, "Verde")] // Con la integridad de memoria se aplica siempre...
    [InlineData(22000, 0, false, true, "Verde")] // ...y con Smart App Control, también.
    [InlineData(22000, 1, false, false, "Verde")]
    public void La_lista_de_controladores_vulnerables(int compilacion, int valor, bool integridad, bool sac, string color)
    {
        Windows.PonerValor(VersionDeWindows, "CurrentBuildNumber", compilacion.ToString(CultureInfo.InvariantCulture),
            RegistryValueKind.String);
        if (valor >= 0) Windows.PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Control\CI\Config", "VulnerableDriverBlocklistEnable", valor);
        _fuentes.Nucleo = new AislamientoDelNucleo(integridad ? 2 : 0, integridad);
        if (sac) Windows.PonerValor(Sac, "VerifiedAndReputablePolicyState", 1);

        EsDeColor(color, Punto("Controladores vulnerables"));
    }

    [Theory]
    [InlineData(false, 1, "Verde")]
    [InlineData(true, 1, "Verde")]
    [InlineData(false, 0, "Info")]
    [InlineData(true, 0, "Amarillo")]
    [InlineData(true, -1, "SinDatos")]
    public void La_proteccion_DMA_apagada_importa_mas_en_un_portatil(bool portatil, int dma, string color)
    {
        _fuentes.Dma = dma < 0 ? null : dma == 1;

        PuntoSeguridad punto = Punto("Protección DMA del kernel", Perfil(portatil: portatil));

        EsDeColor(color, punto);
        if (dma == 0) Assert.Contains("clave de recuperación de BitLocker", punto.Consejo); // Antes de tocar la «BIOS».
    }

    [Theory]
    [InlineData(-1, -1, "Verde")]
    [InlineData(0, -1, "Rojo")]
    [InlineData(2, -1, "Rojo")]
    [InlineData(3, -1, "Verde")]
    [InlineData(5, 0, "Amarillo")]
    [InlineData(5, 1, "Verde")]
    public void NTLMv1_y_LM_son_un_riesgo(int nivel, int bloqueo, string color)
    {
        if (nivel >= 0) Windows.PonerValor(Lsa, "LmCompatibilityLevel", nivel);
        if (bloqueo >= 0) Windows.PonerValor(Lsa + @"\MSV1_0", "BlockNtlmv1SSO", bloqueo);

        EsDeColor(color, Punto("NTLMv1 (contraseñas antiguas en red)"));
    }

    [Theory]
    [InlineData(2, 2, "Verde")] // UEFI y GPT.
    [InlineData(1, 1, "Amarillo")] // BIOS y MBR: sin arranque seguro.
    [InlineData(0, 0, "SinDatos")]
    [InlineData(0, 2, "Verde")]
    [InlineData(2, 1, "Info")]
    [InlineData(1, 2, "Info")]
    public void El_disco_del_sistema_y_el_modo_de_arranque(int firmware, int estilo, string color)
    {
        _fuentes.Firmware = firmware;
        _fuentes.Estilo = (EstiloDeParticion)estilo;

        EsDeColor(color, Punto("Disco del sistema (GPT y UEFI)"));
        Assert.Equal(Rutas.DiscoWindows + ":", _fuentes.DiscoPreguntado);
    }

    [Fact]
    public void Para_jugar_ensena_lo_que_piden_los_antitrampas_sin_cambiar_nada()
    {
        Windows.PonerValor(ArranqueSeguro, "UEFISecureBootEnabled", 0);

        PuntoSeguridad punto = Punto("Requisitos de los antitrampas", Perfil(gaming: true));

        EsDeColor("Info", punto);
        Assert.Equal("A tu equipo le falta el arranque seguro: algunos juegos competitivos no arrancarán.", punto.Resumen);
        Assert.Contains("BIEN: chip TPM 2.0 — lo tiene.", punto.Detalle);
        Assert.Contains("REVISAR: arranque seguro — desactivado.", punto.Detalle);
        Assert.Contains("clave de recuperación de BitLocker", punto.Consejo);
        Assert.DoesNotContain(Auditoria.Revisar(Perfil()).Puntos, candidato => candidato.Titulo == "Requisitos de los antitrampas");
        Assert.Empty(Windows.Sucesos);
    }

    // ---------- Cuentas ----------

    [Fact]
    public void Ser_administrador_es_normal_pero_ciertos_grupos_y_cuentas_no_deberian_serlo()
    {
        PuntoSeguridad normal = Punto("Administradores del equipo");
        EsDeColor("Info", normal);
        Assert.Equal("1 cuenta es administradora de este equipo.", normal.Resumen);

        _fuentes.Administradores!.Add(new MiembroDeGrupo($@"{Environment.MachineName}\Invitado", "S-1-5-21-1-2-3-501", 1));
        EsDeColor("Rojo", Punto("Administradores del equipo"));

        _fuentes.Administradores.RemoveAt(_fuentes.Administradores.Count - 1);
        _fuentes.Administradores.Add(new MiembroDeGrupo("Todos", "S-1-1-0", 5));
        PuntoSeguridad todos = Punto("Administradores del equipo");
        EsDeColor("Rojo", todos);
        Assert.Contains(todos.Detalle, linea => linea.StartsWith("RIESGO: El grupo «Todos»", StringComparison.Ordinal));
    }

    [Fact]
    public void La_cuenta_Administrador_de_Windows_activada_conviene_revisarla()
    {
        _fuentes.Cuentas = [new("Administrator", 500, Desactivada: false), new("Guest", 501, Desactivada: true)];

        PuntoSeguridad punto = Punto("Administradores del equipo");

        EsDeColor("Amarillo", punto);
        Assert.Contains("net user \"Administrator\" /active:no", punto.Consejo);
    }

    [Theory]
    [InlineData("Guest", 501u, false, "Rojo")]
    [InlineData("Invitado", 501u, true, "Verde")]
    [InlineData("Invitado", 1003u, false, "Verde")] // Una cuenta normal que se llama así no es la de invitado.
    public void La_cuenta_de_invitado_se_reconoce_por_su_numero_en_cualquier_idioma(string nombre, uint rid, bool desactivada,
        string color)
    {
        _fuentes.Cuentas = [new("Administrador", 500, Desactivada: true), new(nombre, rid, desactivada)];

        EsDeColor(color, Punto("Cuenta de invitado"));
    }

    [Theory]
    [InlineData("", false, false, "Verde")]
    [InlineData("0", true, false, "Info")] // Quedó una contraseña de antes.
    [InlineData("1", true, false, "Rojo")]
    [InlineData("1", false, false, "Amarillo")]
    [InlineData("1", false, true, "Rojo")]
    public void El_inicio_de_sesion_automatico_y_la_contrasena_guardada(string automatico, bool contrasena, bool portatil,
        string color)
    {
        const string Secreta = "NoDebeSalirNunca123";
        if (automatico.Length > 0) Windows.PonerValor(Winlogon, "AutoAdminLogon", automatico, RegistryValueKind.String);
        if (contrasena) Windows.PonerValor(Winlogon, "DefaultPassword", Secreta, RegistryValueKind.String);

        InformeSeguridad informe = Auditoria.Revisar(Perfil(portatil: portatil));

        EsDeColor(color, Assert.Single(informe.Puntos, punto => punto.Titulo == "Inicio de sesión automático"));
        Assert.DoesNotContain(Secreta, informe.ComoTexto(anonimo: false)); // De la contraseña solo se mira si existe.
    }

    // ---------- Red ----------

    [Theory]
    [InlineData(1, 1, "Professional", false, "Verde")]
    [InlineData(0, 1, "Professional", false, "Amarillo")]
    [InlineData(0, 0, "Professional", true, "Info")] // Con un NAS o impresoras antiguas, depende de ellos.
    [InlineData(-1, -1, "Core", false, "Amarillo")] // Windows 11 Home no la exige de serie...
    [InlineData(-1, -1, "Professional", false, "Verde")] // ...y Pro sí, desde la 24H2.
    public void La_firma_SMB(int cliente, int servidor, string edicion, bool redLocal, string color)
    {
        static bool? SiNo(int valor) => valor < 0 ? null : valor == 1;
        Windows.PonerValor(VersionDeWindows, "EditionID", edicion, RegistryValueKind.String);
        _fuentes.Smb = new ConfiguracionSmb(SiNo(cliente), SiNo(servidor), cliente < 0 ? "Windows no deja leer ese dato." : "");

        EsDeColor(color, Punto("Firma SMB", Perfil(redLocal: redLocal)));
    }

    [Fact]
    public void Si_WMI_no_dice_nada_de_la_firma_SMB_se_mira_el_Registro()
    {
        Windows.PonerValor(VersionDeWindows, "EditionID", "Core", RegistryValueKind.String);
        _fuentes.Smb = new ConfiguracionSmb(null, null, "Este Windows no tiene ese dato.");
        Windows.PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Services\LanmanWorkstation\Parameters", "RequireSecuritySignature", 1);
        Windows.PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "RequireSecuritySignature", 1);

        EsDeColor("Verde", Punto("Firma SMB"));
    }

    [Fact]
    public void Los_servicios_de_acceso_remoto_en_marcha_conviene_revisarlos()
    {
        EsDeColor("Verde", Punto("Acceso remoto"));

        Windows.PonerServicio("sshd", new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: false));
        PuntoSeguridad instalado = Punto("Acceso remoto");
        EsDeColor("Verde", instalado);
        Assert.Contains("INFORMACIÓN: Servidor OpenSSH: instalado, pero parado (solo arranca si algo lo pide).", instalado.Detalle);

        Windows.PonerServicio("WinRM", new EstadoServicio(TipoInicio.Automatico, Retrasado: true, EnMarcha: true));
        PuntoSeguridad enMarcha = Punto("Acceso remoto");
        EsDeColor("Amarillo", enMarcha);
        Assert.Contains("REVISAR: WinRM (PowerShell remoto): en marcha; deja manejar este equipo por la red con PowerShell.",
            enMarcha.Detalle);
        Assert.True(Windows.Servicio("WinRM").EnMarcha); // No lo para: solo avisa.
        Assert.Empty(Windows.Sucesos);
    }

    [Fact]
    public void Los_protocolos_de_cifrado_cambiados_a_mano_conviene_revisarlos()
    {
        EsDeColor("Verde", Punto("Cifrado de las conexiones (TLS)"));

        Windows.PonerValor(Schannel + @"\TLS 1.0\Server", "Enabled", 1);
        Windows.PonerValor(Schannel + @"\TLS 1.2\Client", "Enabled", 0);

        PuntoSeguridad punto = Punto("Cifrado de las conexiones (TLS)");
        EsDeColor("Amarillo", punto);
        Assert.Contains("REVISAR: TLS 1.2 está desactivado a mano (al conectarse a otros): algunas conexiones pueden fallar.",
            punto.Detalle);
        Assert.Contains("REVISAR: TLS 1.0 está activado a mano (en lo que sirve este equipo).", punto.Detalle);

        Windows.PonerValor(Schannel + @"\TLS 1.0\Server", "DisabledByDefault", 1); // Solo si un programa lo pide.
        Windows.PonerValor(Schannel + @"\TLS 1.2\Client", "Enabled", 1);
        EsDeColor("Verde", Punto("Cifrado de las conexiones (TLS)"));
    }

    [Fact]
    public void LLMNR_NetBIOS_y_WPAD_encendidos_conviene_apagarlos_en_un_portatil()
    {
        EsDeColor("Info", Punto(TituloNombres, Perfil()));
        PuntoSeguridad portatil = Punto(TituloNombres, Perfil(portatil: true));
        EsDeColor("Amarillo", portatil);
        Assert.Contains("REVISAR: NetBIOS sobre TCP/IP: encendido; el sistema antiguo de nombres de las redes de Windows " +
            "(en «Ethernet»).", portatil.Detalle);

        ApagarNombresAntiguos();

        PuntoSeguridad apagados = Punto(TituloNombres, Perfil(portatil: true));
        EsDeColor("Verde", apagados);
        Assert.Contains("BIEN: LLMNR: apagado.", apagados.Detalle);
        Assert.Contains("BIEN: WPAD (buscar un proxy solo): apagado.", apagados.Detalle);
    }

    [Fact]
    public void Con_carpetas_compartidas_o_un_NAS_NetBIOS_y_la_firma_SMB_solo_informan()
    {
        ApagarNombresAntiguos();
        Windows.PonerValor(NetbiosDeLaRed, "NetbiosOptions", 0); // NetBIOS como viene: lo que diga el router.
        _fuentes.Smb = new ConfiguracionSmb(false, false, "");

        EsDeColor("Amarillo", Punto(TituloNombres, Perfil(portatil: true)));
        EsDeColor("Amarillo", Punto("Firma SMB", Perfil(portatil: true)));

        PuntoSeguridad nombres = Punto(TituloNombres, Perfil(portatil: true, redLocal: true));
        PuntoSeguridad firma = Punto("Firma SMB", Perfil(portatil: true, redLocal: true));
        EsDeColor("Info", nombres);
        EsDeColor("Info", firma);
        Assert.Contains("Depende de tus dispositivos", nombres.Resumen);
        Assert.Contains("Depende de tus dispositivos", firma.Resumen);
    }

    [Fact]
    public void El_archivo_hosts_que_trae_Windows_no_cambia_nada()
    {
        EsDeColor("Verde", Punto("Archivo hosts"));
        Assert.Equal(Path.Combine(Rutas.System32, @"drivers\etc\hosts"), _fuentes.ArchivoLeido);
    }

    [Theory]
    [InlineData("127.0.0.1 localhost", "Verde")]
    [InlineData("::1 localhost", "Verde")]
    [InlineData("  # 203.0.113.7 www.mibanco.com", "Verde")]
    [InlineData("203.0.113.7", "Verde")]
    [InlineData("0.0.0.0 anuncios.ejemplo.com", "Info")]
    [InlineData("192.168.1.20 nas mi-impresora.local", "Info")]
    [InlineData("0.0.0.0 download.windowsupdate.com", "Amarillo")]
    [InlineData("127.0.0.1\twdcp.microsoft.com # Defender", "Amarillo")]
    [InlineData("203.0.113.7 www.mibanco.com", "Amarillo")]
    public void Las_entradas_del_archivo_hosts(string linea, string color)
    {
        _fuentes.Hosts = [.. FuentesSeguridadSimuladas.HostsDeWindows, linea];

        EsDeColor(color, Punto("Archivo hosts"));
    }

    [Fact]
    public void Una_lista_larga_de_bloqueos_en_hosts_se_resume()
    {
        _fuentes.Hosts = [.. Enumerable.Range(1, 60).Select(numero => $"0.0.0.0 anuncio{numero}.ejemplo.com")];

        PuntoSeguridad punto = Punto("Archivo hosts");

        EsDeColor("Info", punto);
        Assert.Contains("INFORMACIÓN: Bloquea 60 nombres (seguramente una lista para quitar publicidad).", punto.Detalle);
    }

    [Fact]
    public void Sin_archivo_hosts_o_en_otra_carpeta()
    {
        _fuentes.Hosts = null;
        EsDeColor("Info", Punto("Archivo hosts"));

        _fuentes.HostsIlegible = true;
        EsDeColor("SinDatos", Punto("Archivo hosts"));

        _fuentes.HostsIlegible = false;
        _fuentes.Hosts = [.. FuentesSeguridadSimuladas.HostsDeWindows];
        Windows.PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", "DataBasePath", @"D:\Otra\etc",
            RegistryValueKind.ExpandString);
        EsDeColor("Amarillo", Punto("Archivo hosts"));
        Assert.Equal(@"D:\Otra\etc\hosts", _fuentes.ArchivoLeido);
    }

    [Theory]
    [InlineData("192.168.1.1", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("169.254.10.10", true)]
    [InlineData("100.64.0.1", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd12:3456::1", true)]
    [InlineData("::ffff:192.168.0.10", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2001:4860:4860::8888", false)]
    public void Reconoce_las_direcciones_de_la_red_local(string direccion, bool local)
    {
        Assert.Equal(local, Auditoria.EsDireccionLocal(IPAddress.Parse(direccion)));
    }

    [Fact]
    public void Los_servidores_DNS_se_ensenan_con_quien_los_da()
    {
        _fuentes.Adaptadores.Clear();
        _fuentes.Adaptadores.Add(new AdaptadorDeRed(FuentesSeguridadSimuladas.IdDeLaRed, "Wi-Fi",
            ["192.168.1.1", "1.1.1.1", "198.51.100.53"]));

        PuntoSeguridad punto = Punto("Servidores DNS");

        EsDeColor("Info", punto);
        Assert.Contains("INFORMACIÓN: «Wi-Fi»: 192.168.1.1 (de tu red: normalmente el router), 1.1.1.1 (Cloudflare), " +
            "198.51.100.53 (otro servidor de Internet).", punto.Detalle);
        Assert.NotNull(punto.Consejo);
    }

    // ---------- Rastros sospechosos ----------

    [Fact]
    public void Una_suscripcion_de_WMI_que_ejecuta_algo_es_un_riesgo_y_la_de_Windows_no_cuenta()
    {
        EsDeColor("Verde", Punto("Suscripciones de WMI"));

        _fuentes.ConsumidoresWmi.Add(new ConsumidorWmi("CommandLineEventConsumer", "Actualizador", "powershell.exe -w hidden -c iex"));
        EsDeColor("Amarillo", Punto("Suscripciones de WMI")); // Sin enlazar a ningún suceso, no se lanza.

        _fuentes.FiltrosWmi.Add(new FiltroWmi("Al encender", "SELECT * FROM __InstanceModificationEvent WITHIN 60"));
        _fuentes.EnlacesWmi.Add(new EnlaceWmi(@"\\EQUIPO\ROOT\subscription:__EventFilter.Name=""Al encender""",
            @"\\EQUIPO\ROOT\subscription:CommandLineEventConsumer.Name=""Actualizador"""));

        PuntoSeguridad punto = Punto("Suscripciones de WMI");
        EsDeColor("Rojo", punto);
        Assert.Contains("RIESGO: «Actualizador» ejecuta un programa: powershell.exe -w hidden -c iex (se lanza con «Al encender»).",
            punto.Detalle);
        Assert.DoesNotContain(punto.Detalle, linea => linea.Contains("SCM Event Log", StringComparison.Ordinal));
    }

    [Fact]
    public void Las_suscripciones_de_WMI_que_no_ejecutan_nada_solo_informan()
    {
        _fuentes.FiltrosWmi.Add(new FiltroWmi("Diagnostico", "SELECT * FROM __InstanceCreationEvent WITHIN 10"));
        EsDeColor("Info", Punto("Suscripciones de WMI"));

        _fuentes.ConsumidoresWmi.Add(new ConsumidorWmi("ActiveScriptEventConsumer", "Script", "(un script guardado dentro de WMI)"));
        EsDeColor("Rojo", Punto("Suscripciones de WMI"));

        _fuentes.SinWmi = true;
        EsDeColor("SinDatos", Punto("Suscripciones de WMI"));
    }

    [Theory]
    [InlineData(@"\\EQUIPO\ROOT\subscription:__EventFilter.Name=""Algo""", "Algo")]
    [InlineData(@"CommandLineEventConsumer.Name=""C:\\Ruta\\x""", @"C:\Ruta\x")]
    [InlineData("__EventFilter", "__EventFilter")]
    public void Saca_el_nombre_de_una_referencia_de_WMI(string referencia, string nombre)
    {
        Assert.Equal(nombre, Auditoria.NombreEnReferencia(referencia));
    }

    [Fact]
    public void Un_programa_de_la_pantalla_de_bloqueo_desviado_es_una_puerta_trasera()
    {
        EsDeColor("Verde", Punto("Programas desviados (IFEO)"));

        Windows.PonerValor(Ifeo + @"\taskmgr.exe", "Debugger", @"""D:\Herramientas\procexp64.exe""", RegistryValueKind.String);
        EsDeColor("Amarillo", Punto("Programas desviados (IFEO)"));

        string ifeo32 = Ifeo.Replace(@"HKLM\SOFTWARE\", @"HKLM\SOFTWARE\WOW6432Node\", StringComparison.Ordinal);
        Windows.PonerValor(ifeo32 + @"\sethc.exe", "Debugger", @"C:\Windows\System32\cmd.exe", RegistryValueKind.String);
        PuntoSeguridad punto = Punto("Programas desviados (IFEO)");
        EsDeColor("Rojo", punto);
        Assert.Contains(@"RIESGO: Al abrir «sethc.exe» se abre en su lugar: C:\Windows\System32\cmd.exe (se puede abrir desde " +
            "la pantalla de bloqueo, sin contraseña).", punto.Detalle);
        Assert.Empty(Windows.Sucesos); // No lo quita: solo avisa.
    }

    [Fact]
    public void Avisa_si_un_programa_lanza_otro_al_cerrarse()
    {
        Windows.PonerValor(Ifeo + @"\notepad.exe", "GlobalFlag", 0x200);
        Windows.PonerValor(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SilentProcessExit\notepad.exe", "MonitorProcess",
            @"C:\Users\Public\x.exe", RegistryValueKind.String);

        PuntoSeguridad punto = Punto("Programas desviados (IFEO)");

        EsDeColor("Amarillo", punto);
        Assert.Contains(@"REVISAR: Cuando se cierra «notepad.exe», Windows lanza: C:\Users\Public\x.exe.", punto.Detalle);
    }

    [Theory]
    [InlineData(@"C:\Program Files\Mi App\servicio.exe -k algo", @"C:\Program Files\Mi App\servicio.exe")]
    [InlineData(@"\??\D:\Mis Programas\servicio.exe", @"D:\Mis Programas\servicio.exe")]
    [InlineData(@"""C:\Program Files\Mi App\servicio.exe"" -k algo", null)]
    [InlineData(@"C:\Programas\servicio.exe", null)]
    [InlineData(@"%SystemRoot%\System32\svchost.exe -k netsvcs -p", null)]
    [InlineData(@"Mis Programas\servicio.exe", null)]
    [InlineData(@"C:\Program Files\Mi App\controlador.sys", null)]
    public void Reconoce_las_rutas_de_servicio_sin_comillas_que_Windows_podria_confundir(string imagen, string? programa)
    {
        Assert.Equal(programa, Auditoria.RutaSinComillas(imagen));
        Assert.Null(Auditoria.RutaSinComillas(Path.Combine(Rutas.Windows, "Mi Carpeta", "servicio.exe"))); // Dentro de Windows, no.
    }

    [Fact]
    public void Los_servicios_con_espacios_en_la_ruta_y_sin_comillas_conviene_revisarlos()
    {
        Windows.PonerValor(Servicios + @"\Bueno", "Type", 0x10);
        Windows.PonerValor(Servicios + @"\Bueno", "ImagePath", @"""C:\Program Files\Bueno\b.exe""", RegistryValueKind.ExpandString);
        Windows.PonerValor(Servicios + @"\Controlador", "Type", 1);
        Windows.PonerValor(Servicios + @"\Controlador", "ImagePath", @"C:\Program Files\Driver Raro\d.exe", RegistryValueKind.ExpandString);
        EsDeColor("Verde", Punto("Servicios con la ruta sin comillas"));

        Windows.PonerValor(Servicios + @"\MiServicio", "Type", 0x10);
        Windows.PonerValor(Servicios + @"\MiServicio", "ImagePath", @"C:\Program Files\Mi App\servicio.exe", RegistryValueKind.ExpandString);

        PuntoSeguridad punto = Punto("Servicios con la ruta sin comillas");
        EsDeColor("Amarillo", punto);
        Assert.Contains(@"REVISAR: MiServicio: C:\Program Files\Mi App\servicio.exe", punto.Detalle);
    }

    [Fact]
    public void Las_tareas_programadas_con_senales_de_malware_se_avisan()
    {
        Assert.Equal("La única tarea programada activa no da señales de peligro.", Punto("Tareas programadas").Resumen);
        string sinFirma = Path.Combine(_temporal, "tarea.exe");
        File.WriteAllText(sinFirma, "programa de prueba");
        _fuentes.Firmas["tarea.exe"] = FirmaDigital.TRUST_E_NOSIGNATURE;
        _fuentes.Tareas.Add(new TareaProgramada(@"\Apagada", false, [new AccionDeTarea("mshta.exe", "https://ejemplo.com/x.hta")]));
        EsDeColor("Verde", Punto("Tareas programadas")); // Las tareas desactivadas no se lanzan.

        _fuentes.Tareas.Add(new TareaProgramada(@"\Codificada", true, [new AccionDeTarea("powershell.exe", "-NoP -W Hidden -enc SQBFAFgA")]));
        _fuentes.Tareas.Add(new TareaProgramada(@"\Temporal", true, [new AccionDeTarea(sinFirma, "")]));
        _fuentes.Tareas.Add(new TareaProgramada(@"\Roaming", true, [new AccionDeTarea(@"%APPDATA%\Actualizador\actualizar.exe", "/s")]));

        PuntoSeguridad punto = Punto("Tareas programadas");

        EsDeColor("Rojo", punto);
        Assert.Contains(@"RIESGO: «\Codificada»: PowerShell con una orden escondida (-EncodedCommand).", punto.Detalle);
        Assert.Contains($@"RIESGO: «\Temporal»: abre un programa de una carpeta temporal y sin firma válida ({sinFirma}).", punto.Detalle);
        Assert.Contains(punto.Detalle, linea => linea.StartsWith(@"REVISAR: «\Roaming»: abre un programa sin firma válida de AppData\Roaming",
            StringComparison.Ordinal));
        Assert.DoesNotContain(punto.Detalle, linea => linea.Contains("Apagada", StringComparison.Ordinal));
        Assert.True(File.Exists(sinFirma)); // No toca nada de lo que encuentra.
    }

    [Theory]
    [InlineData("mshta.exe", "vbscript:Execute(\"x\")", "Rojo")]
    [InlineData("mshta.exe", @"C:\Programas\ayuda.hta", "Verde")]
    [InlineData("rundll32.exe", @"%TEMP%\x.dll,Inicio", "Rojo")]
    [InlineData("rundll32.exe", @"D:\Otros\x.dll,Inicio", "Amarillo")]
    [InlineData("rundll32.exe", @"C:\Windows\System32\shell32.dll,Control_RunDLL", "Verde")]
    [InlineData("pwsh.exe", "-NoLogo -File C:\\Scripts\\copia.ps1", "Verde")]
    public void Las_herramientas_de_Windows_en_tareas_se_juzgan_por_lo_que_abren(string programa, string argumentos, string color)
    {
        _fuentes.Tareas.Add(new TareaProgramada(@"\Prueba", true, [new AccionDeTarea(programa, argumentos)]));

        EsDeColor(color, Punto("Tareas programadas"));
    }

    [Theory]
    [InlineData("-enc SQBFAFgA", true)]
    [InlineData("-EncodedCommand SQBFAFgA", true)]
    [InlineData("-e SQBFAFgA", true)]
    [InlineData("/ec SQBFAFgA", true)]
    [InlineData("-NoProfile -en SQBFAFgA", true)]
    [InlineData(@"-ExecutionPolicy Bypass -File C:\x.ps1", false)]
    [InlineData("-ep bypass -Command Get-Date", false)]
    [InlineData("-Command Write-Output enc", false)]
    [InlineData("", false)]
    public void Reconoce_las_ordenes_escondidas_de_PowerShell(string argumentos, bool codificada)
    {
        Assert.Equal(codificada, Auditoria.TieneOrdenCodificada(argumentos));
    }

    [Fact]
    public void Con_BITS_parado_no_le_pregunta_para_no_arrancarlo()
    {
        PuntoSeguridad punto = Punto("Trabajos de BITS");

        EsDeColor("Info", punto);
        Assert.Equal(0, _fuentes.PreguntasABits);
    }

    [Fact]
    public void Un_trabajo_de_BITS_que_ejecuta_algo_al_terminar_conviene_revisarlo()
    {
        Windows.PonerServicio("BITS", new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: true));
        EsDeColor("Verde", Punto("Trabajos de BITS"));

        _fuentes.TrabajosBits.Add(new TrabajoBits("Descarga normal", "Transferring", @"NT AUTHORITY\SYSTEM", "",
            ["https://ejemplo.com/a.cab"]));
        EsDeColor("Info", Punto("Trabajos de BITS"));

        _fuentes.TrabajosBits.Add(new TrabajoBits("Aviso", "Suspended", @"OTROPC\Alguien", @"C:\Programas\avisar.exe", []));
        EsDeColor("Amarillo", Punto("Trabajos de BITS"));

        _fuentes.TrabajosBits.Add(new TrabajoBits("Raro", "Suspended", @"OTROPC\Alguien", @"cmd.exe /c start %TEMP%\x.exe", []));
        EsDeColor("Rojo", Punto("Trabajos de BITS"));
        Assert.Equal(4, _fuentes.PreguntasABits);
        Assert.True(Windows.Servicio("BITS").EnMarcha);
    }

    [Fact]
    public void Lee_los_trabajos_de_BITS_que_contesta_PowerShell()
    {
        const string Varios = """
            [{"Nombre":"Uno","Estado":"Transferring","Dueno":"NT AUTHORITY\\SYSTEM","Orden":" ","Archivos":["https://a/1","https://a/2"]},
             {"Nombre":"Dos","Estado":3,"Dueno":null,"Orden":"C:\\x.exe /y","Archivos":"https://b/1"}]
            """;

        List<TrabajoBits> trabajos = FuentesDeWindows.TrabajosDesdeJson("WARNING: algo antes" + Environment.NewLine + Varios);

        Assert.Equal(2, trabajos.Count);
        Assert.Equal(("Uno", "Transferring", @"NT AUTHORITY\SYSTEM", ""),
            (trabajos[0].Nombre, trabajos[0].Estado, trabajos[0].Dueno, trabajos[0].Orden));
        Assert.Equal(["https://a/1", "https://a/2"], trabajos[0].Archivos);
        Assert.Equal(("Dos", "3", "", @"C:\x.exe /y"), (trabajos[1].Nombre, trabajos[1].Estado, trabajos[1].Dueno, trabajos[1].Orden));
        Assert.Equal(["https://b/1"], trabajos[1].Archivos);
        Assert.Single(FuentesDeWindows.TrabajosDesdeJson("""{"Nombre":"Solo","Estado":"Error","Dueno":"x","Orden":"","Archivos":[]}"""));
        Assert.Empty(FuentesDeWindows.TrabajosDesdeJson(""));
        Assert.Empty(FuentesDeWindows.TrabajosDesdeJson("[]"));
        Assert.ThrowsAny<JsonException>(() => FuentesDeWindows.TrabajosDesdeJson("[{ esto no es JSON"));
    }

    // ---------- Eventos de los últimos 30 días ----------

    [Fact]
    public void Avisa_si_se_han_borrado_registros_de_eventos()
    {
        EsDeColor("Verde", Punto("Registros de eventos borrados"));
        DateTime ayer = DateTime.Now.AddDays(-1);
        _fuentes.Eventos.Add(("Security", FuentesSeguridadSimuladas.Evento(1102, "Microsoft-Windows-Eventlog", DateTime.Now.AddDays(-3))));
        _fuentes.Eventos.Add(("System", FuentesSeguridadSimuladas.Evento(104, "Microsoft-Windows-Eventlog", ayer, ("Channel", "Application"))));
        _fuentes.Eventos.Add(("System", FuentesSeguridadSimuladas.Evento(104, "Microsoft-Windows-Eventlog", DateTime.Now.AddDays(-45))));

        PuntoSeguridad punto = Punto("Registros de eventos borrados");

        EsDeColor("Amarillo", punto);
        Assert.Equal("Se han borrado registros de eventos 2 veces en los últimos 30 días.", punto.Resumen); // El de hace 45, no.
        Assert.Contains($"REVISAR: {ayer.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}: se borró el registro «Application».",
            punto.Detalle);
    }

    [Fact]
    public void Avisa_si_se_ha_apagado_Defender_o_le_han_cambiado_las_exclusiones()
    {
        DateTime antes = DateTime.Now.AddDays(-2);
        _fuentes.Eventos.Add((RegistroDefender, FuentesSeguridadSimuladas.Evento(5007, ProveedorDefender, antes, ("Old Value", ""),
            ("New Value", @"HKLM\SOFTWARE\Microsoft\Windows Defender\Real-Time Protection\DisableScriptScanning = 0x0"))));
        PuntoSeguridad normal = Punto("Cambios en Microsoft Defender");
        EsDeColor("Verde", normal);
        Assert.Contains("INFORMACIÓN: Además, 1 cambio normal de configuración (Defender los hace solo al actualizarse).", normal.Detalle);

        _fuentes.Eventos.Add((RegistroDefender, FuentesSeguridadSimuladas.Evento(5007, ProveedorDefender, antes, ("Old Value", ""),
            ("New Value", @"HKLM\SOFTWARE\Microsoft\Windows Defender\Exclusions\Paths\C:\Malo = 0x0"))));
        _fuentes.Eventos.Add((RegistroDefender, FuentesSeguridadSimuladas.Evento(5001, ProveedorDefender, antes)));
        _fuentes.Eventos.Add((RegistroDefender, FuentesSeguridadSimuladas.Evento(5013, ProveedorDefender, antes,
            ("Value", @"HKLM\SOFTWARE\Microsoft\Windows Defender\Real-Time Protection\DisableRealtimeMonitoring = 0x1"))));

        PuntoSeguridad punto = Punto("Cambios en Microsoft Defender");

        EsDeColor("Amarillo", punto);
        Assert.StartsWith("Microsoft Defender ha tenido 3 cambios importantes", punto.Resumen);
        Assert.Contains(punto.Detalle, linea => linea.EndsWith(@"se añadió una exclusión (Paths\C:\Malo = 0x0).", StringComparison.Ordinal));
        Assert.Contains(punto.Detalle, linea => linea.EndsWith("se apagó la protección en tiempo real.", StringComparison.Ordinal));
        Assert.Contains(punto.Detalle, linea => linea.Contains("la protección contra alteraciones impidió un cambio", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("1", "00000000", true)]
    [InlineData("1", "0x0", true)]
    [InlineData("0x1", "0", true)]
    [InlineData("1", "01000000", false)] // Lo encendieron.
    [InlineData("2", "00000000", false)] // Otro ajuste del perfil.
    [InlineData("1", "", false)]
    [InlineData("", "00000000", false)]
    public void Solo_cuenta_como_cortafuegos_apagado_el_ajuste_de_activarlo_puesto_en_no(string tipo, string valor, bool apagado)
    {
        var evento = FuentesSeguridadSimuladas.Evento(2003, ProveedorCortafuegos, DateTime.Now, ("SettingType", tipo),
            ("SettingValue", valor));

        Assert.Equal(apagado, Auditoria.EsCortafuegosApagado(evento));
    }

    [Fact]
    public void Avisa_si_alguien_ha_apagado_el_cortafuegos_en_los_ultimos_30_dias()
    {
        _fuentes.Eventos.Add((RegistroCortafuegos, FuentesSeguridadSimuladas.Evento(2003, ProveedorCortafuegos, DateTime.Now.AddDays(-3),
            ("Profiles", "4"), ("SettingType", "1"), ("SettingValue", "01000000"))));
        EsDeColor("Verde", Punto("Cortafuegos apagado")); // Encenderlo no cuenta.

        _fuentes.Eventos.Add((RegistroCortafuegos, FuentesSeguridadSimuladas.Evento(2003, ProveedorCortafuegos, DateTime.Now.AddDays(-2),
            ("Profiles", "4"), ("SettingType", "1"), ("SettingValue", "00000000"),
            ("ModifyingApplication", @"C:\Windows\System32\netsh.exe"))));

        PuntoSeguridad punto = Punto("Cortafuegos apagado");
        EsDeColor("Amarillo", punto);
        Assert.Equal("El cortafuegos se ha apagado 1 vez en los últimos 30 días.", punto.Resumen);
        Assert.Contains(punto.Detalle, linea => linea.Contains(@"(lo hizo C:\Windows\System32\netsh.exe)", StringComparison.Ordinal));
    }

    [Fact]
    public void Sin_poder_leer_los_eventos_esos_puntos_salen_sin_datos()
    {
        foreach (string registro in new[] { "Security", "System", RegistroDefender, RegistroCortafuegos }) _fuentes.RegistrosIlegibles.Add(registro);

        InformeSeguridad informe = Auditoria.Revisar();

        foreach (string titulo in new[] { "Registros de eventos borrados", "Cambios en Microsoft Defender", "Cortafuegos apagado" })
            EsDeColor("SinDatos", Assert.Single(informe.Puntos, punto => punto.Titulo == titulo));
    }

    [Fact]
    public void Lee_los_eventos_que_contesta_wevtutil_en_XML()
    {
        const string Xml = """
            <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='Microsoft-Windows-Windows Firewall With Advanced Security' Guid='{d1bc9aff-2abf-4d71-9146-ecb2a986eb85}'/><EventID>2003</EventID><TimeCreated SystemTime='2026-12-20T10:15:30.1234567Z'/></System><EventData><Data Name='Profiles'>4</Data><Data Name='SettingType'>1</Data><Data Name='SettingValue'>00000000</Data></EventData></Event>
            <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='Microsoft-Windows-Eventlog'/><EventID Qualifiers='0'>104</EventID><TimeCreated SystemTime='2026-12-21T08:00:00Z'/></System><UserData><LogFileCleared xmlns='http://manifests.microsoft.com/win/2004/08/windows/eventlog'><SubjectUserName>alguien</SubjectUserName><Channel>Application</Channel></LogFileCleared></UserData></Event>
            """;

        List<EventoLeido> eventos = FuentesDeWindows.LeerXmlDeEventos(Xml);

        Assert.Equal(2, eventos.Count);
        Assert.Equal(2003, eventos[0].Id);
        Assert.Equal(ProveedorCortafuegos, eventos[0].Proveedor);
        Assert.Equal(new DateTime(2026, 12, 20, 10, 15, 30, DateTimeKind.Utc).AddTicks(1_234_567), eventos[0].Fecha!.Value.ToUniversalTime());
        Assert.True(Auditoria.EsCortafuegosApagado(eventos[0]));
        Assert.Equal(104, eventos[1].Id);
        Assert.Equal("Application", eventos[1].Datos["Channel"]);
        Assert.Empty(FuentesDeWindows.LeerXmlDeEventos(""));
    }

    [Fact]
    public void Lee_las_tareas_programadas_de_su_XML_sin_seguir_nada_de_fuera()
    {
        const string Xml = """
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Settings><Enabled>false</Enabled></Settings>
              <Actions Context="Author">
                <Exec><Command>"%LOCALAPPDATA%\Programa\actualizar.exe"</Command><Arguments>/silencio</Arguments></Exec>
                <ComHandler><ClassId>{00000000-0000-0000-0000-000000000000}</ClassId></ComHandler>
                <Exec><Command>C:\Windows\System32\cmd.exe</Command></Exec>
              </Actions>
            </Task>
            """;
        static Stream EnUtf16(string texto) => new MemoryStream([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(texto)]);

        TareaProgramada? tarea = FuentesDeWindows.LeerXmlDeTarea(@"\Carpeta\Tarea", EnUtf16(Xml));

        Assert.NotNull(tarea);
        Assert.Equal(@"\Carpeta\Tarea", tarea.Ruta);
        Assert.False(tarea.Habilitada);
        Assert.Equal(
        [
            new AccionDeTarea(@"""%LOCALAPPDATA%\Programa\actualizar.exe""", "/silencio"),
            new AccionDeTarea(@"C:\Windows\System32\cmd.exe", ""),
        ], tarea.Acciones);
        Assert.True(FuentesDeWindows.LeerXmlDeTarea(@"\Otra", EnUtf16("<Task><Actions/></Task>"))!.Habilitada);
        Assert.Null(FuentesDeWindows.LeerXmlDeTarea(@"\Rota", EnUtf16("<Task><Actions>")));
        Assert.Null(FuentesDeWindows.LeerXmlDeTarea(@"\NoEsTarea", EnUtf16("<Otra/>")));
        Assert.Null(FuentesDeWindows.LeerXmlDeTarea(@"\ConDtd", EnUtf16("""<!DOCTYPE Task [<!ENTITY x "y">]><Task>&x;</Task>""")));
    }

    // ---------- El informe para compartir ----------

    [Fact]
    public void Al_compartir_el_informe_se_quitan_el_equipo_las_cuentas_los_dominios_y_los_correos()
    {
        _fuentes.Administradores!.Add(new MiembroDeGrupo(@"CONTOSO\Jefatura", "S-1-5-21-9-9-9-1105", 1));
        _fuentes.Administradores.Add(new MiembroDeGrupo(@"MicrosoftAccount\marisol@ejemplo.com", "S-1-5-21-8-8-8-1001", 1));

        InformeSeguridad informe = Auditoria.Revisar();
        string conNombres = informe.ComoTexto(anonimo: false);
        string sinNombres = informe.ComoTexto();

        Assert.Contains(@"CONTOSO\Jefatura", conNombres);
        Assert.Contains("marisol@ejemplo.com", conNombres);
        Assert.Contains("no lo publiques", conNombres);
        Assert.Contains(@"[DOMINIO]\[OTRA CUENTA]", sinNombres);
        Assert.Contains(@"MicrosoftAccount\[CORREO]", sinNombres);
        Assert.Contains(@"[EQUIPO]\[OTRA CUENTA]", sinNombres); // La cuenta «Marisol» de este equipo.
        Assert.Contains("no lleva el nombre del equipo ni el de las cuentas", sinNombres);
        foreach (string nombre in new[] { "Jefatura", "CONTOSO", "marisol@ejemplo.com", "Marisol" })
            NoApareceComoPalabra(nombre, sinNombres, RegexOptions.IgnoreCase);
        NoApareceComoPalabra(Environment.MachineName, sinNombres, RegexOptions.IgnoreCase);
        NoApareceComoPalabra(Environment.UserName, sinNombres, RegexOptions.None);
        Assert.DoesNotContain("Jefatura", informe.ComoMarkdown());
        Assert.DoesNotContain("Marisol", informe.ComoMarkdown());
    }

    [Fact]
    public void Se_puede_guardar_con_nombres_solo_si_se_pide()
    {
        _fuentes.Administradores!.Add(new MiembroDeGrupo(@"CONTOSO\Jefatura", "S-1-5-21-9-9-9-1105", 1));
        InformeSeguridad informe = Auditoria.Revisar();
        string carpeta = CarpetaDePrueba("Informes");

        string paraCompartir = File.ReadAllText(Auditoria.Guardar(informe, Path.Combine(carpeta, "compartir.md")));
        string paraMi = File.ReadAllText(Auditoria.Guardar(informe, Path.Combine(carpeta, "para-mi.txt"), anonimo: false));

        Assert.DoesNotContain("Jefatura", paraCompartir);
        Assert.Contains(@"CONTOSO\Jefatura", paraMi);
        Assert.Empty(Windows.Sucesos);
    }

    [Theory]
    [InlineData("Escribe a ana.lopez@ejemplo.es si falla.", "Escribe a [CORREO] si falla.")]
    [InlineData("Cuenta S-1-5-21-111-222-333-1001 en el grupo.", "Cuenta [SID] en el grupo.")]
    [InlineData(@"Visto en C:\Users\Paco\Desktop\x.exe", @"Visto en C:\Users\[OTRA CUENTA]\Desktop\x.exe")]
    [InlineData(@"Visto en C:\Users\Public\x.exe", @"Visto en C:\Users\Public\x.exe")]
    [InlineData("Los administradores son S-1-5-32-544.", "Los administradores son S-1-5-32-544.")] // De Windows: no es de nadie.
    public void Quita_correos_SID_y_carpetas_de_otras_cuentas(string texto, string esperado)
    {
        Assert.Equal(esperado, InformeSeguridad.QuitarDatosPersonales(texto));
    }

    [Fact]
    public void Los_nombres_apuntados_al_revisar_se_cambian_por_su_marca_y_solo_como_palabras_enteras()
    {
        var privados = new Dictionary<string, string> { ["Lola"] = "[OTRA CUENTA]", ["OFICINA"] = "[DOMINIO]" };

        string limpio = InformeSeguridad.QuitarDatosPersonales(@"OFICINA\Lola y Lolailo", privados);

        Assert.Equal(@"[DOMINIO]\[OTRA CUENTA] y Lolailo", limpio);
    }

    [Fact]
    public void Las_cuentas_de_una_o_dos_letras_se_tapan_detras_del_equipo_sin_mirar_mayusculas()
    {
        static string Limpiar(string texto) => InformeSeguridad.QuitarDatosPersonales(texto, null, "TALLER-07", ["Jo"]);

        Assert.Equal(@"[EQUIPO]\[USUARIO] y Jo", Limpiar(@"TALLER-07\Jo y Jo"));
        Assert.Equal(@"[EQUIPO]\[USUARIO]", Limpiar(@"taller-07\JO"));
        Assert.Equal(@"[EQUIPO]\Jorge", Limpiar(@"TALLER-07\Jorge")); // Otra cuenta que empieza igual: no es la suya.
        Assert.Equal("Jo ha entrado: es la cuenta de siempre", Limpiar("Jo ha entrado: es la cuenta de siempre"));
    }

    [Fact]
    public void Si_el_equipo_tambien_es_corto_se_tapan_los_dos_pero_no_dentro_de_una_ruta()
    {
        static string Limpiar(string texto) => InformeSeguridad.QuitarDatosPersonales(texto, null, "PC", ["VM"]);

        Assert.Equal(@"[EQUIPO]\[USUARIO] y [EQUIPO]\[USUARIO]", Limpiar(@"PC\VM y pc\vm"));
        Assert.Equal(@"[EQUIPO]\Administrador", Limpiar(@"PC\Administrador"));
        // Sueltas son palabras del texto, y en una ruta lo que va delante de la barra es una carpeta.
        Assert.Equal("La VM de PC", Limpiar("La VM de PC"));
        Assert.Equal(@"D:\Juegos\PC\VM\partida.sav", Limpiar(@"D:\Juegos\PC\VM\partida.sav"));
    }

    [Fact]
    public void Las_cuentas_cortas_apuntadas_al_revisar_se_tapan_detras_de_su_dominio()
    {
        var cortos = new Dictionary<string, string> { ["AD"] = Auditoria.MarcaDominio, ["Al"] = InformeSeguridad.MarcaOtraCuenta };
        var largo = new Dictionary<string, string> { ["CONTOSO"] = Auditoria.MarcaDominio, ["Al"] = InformeSeguridad.MarcaOtraCuenta };

        Assert.Equal(@"[DOMINIO]\[OTRA CUENTA] y Al",
            InformeSeguridad.QuitarDatosPersonales(@"AD\Al y Al", cortos, "TALLER-07", []));
        Assert.Equal(@"[DOMINIO]\[OTRA CUENTA]", InformeSeguridad.QuitarDatosPersonales(@"ad\AL", cortos, "TALLER-07", []));
        Assert.Equal(@"[DOMINIO]\[OTRA CUENTA]", InformeSeguridad.QuitarDatosPersonales(@"contoso\al", largo, "TALLER-07", []));
    }

    // ---------- Ayudantes ----------

    private static string NetbiosDeLaRed =>
        $@"HKLM\SYSTEM\CurrentControlSet\Services\NetBT\Parameters\Interfaces\Tcpip_{FuentesSeguridadSimuladas.IdDeLaRed}";

    /// <summary>LLMNR, NetBIOS y WPAD apagados, como en un equipo endurecido.</summary>
    private void ApagarNombresAntiguos()
    {
        Windows.PonerValor(@"HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast", 0);
        Windows.PonerValor(NetbiosDeLaRed, "NetbiosOptions", 2);
        Windows.PonerValor(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings\WinHttp", "DisableWpad", 1);
    }

    /// <summary>Unas respuestas a las tres preguntas, como si las hubiera contestado la persona.</summary>
    private static PerfilEquipo Perfil(bool portatil = false, bool gaming = false, bool redLocal = false) =>
        new(portatil ? TipoDeEquipo.Portatil : TipoDeEquipo.Escritorio, gaming ? UsoDelEquipo.Gaming : UsoDelEquipo.Diario, redLocal)
        {
            Elegido = true,
        };

    /// <summary>Revisa todo con ese perfil y devuelve ese punto.</summary>
    private static PuntoSeguridad Punto(string titulo, PerfilEquipo perfil) =>
        Assert.Single(Auditoria.Revisar(perfil).Puntos, punto => punto.Titulo == titulo);

    /// <summary>-1 es «Windows no lo dice».</summary>
    private static uint? Numero(int valor) => valor < 0 ? null : (uint)valor;
}

/// <summary>Lo que añade la versión 2.1 a las fuentes simuladas, también con un equipo bien protegido por defecto.</summary>
internal sealed partial class FuentesSeguridadSimuladas
{
    /// <summary>El identificador de la conexión de red simulada (el de su clave de NetBT).</summary>
    public const string IdDeLaRed = "{6B1F3C2A-0D4E-4F5A-9B8C-7D6E5F4A3B2C}";

    /// <summary>Defender sin exclusiones, con la nube avanzada, bloqueando PUA y sin reglas ASR (lo normal en casa).</summary>
    public static PreferenciasDefender PreferenciasSanas { get; } = new()
    {
        CarpetasExcluidas = [],
        ExtensionesExcluidas = [],
        ProcesosExcluidos = [],
        Nube = 2,
        Muestras = 1,
        Pua = 1,
        Carpetas = 0,
        ReglasAsr = [],
        AccionesAsr = [],
    };

    /// <summary>El archivo hosts que trae Windows: solo comentarios.</summary>
    public static IReadOnlyList<string> HostsDeWindows { get; } =
    [
        "# Copyright (c) 1993-2009 Microsoft Corp.",
        "#",
        "# This is a sample HOSTS file used by Microsoft TCP/IP for Windows.",
        "#",
        "#      102.54.94.97     rhino.acme.com          # source server",
        "#       38.25.63.10     x.acme.com              # x client host",
        "",
        "# localhost name resolution is handled within DNS itself.",
        "#\t127.0.0.1       localhost",
        "#\t::1             localhost",
    ];

    public bool Bateria { get; set; }

    /// <summary>null: Defender no ha dado sus ajustes.</summary>
    public PreferenciasDefender? PreferenciasDeDefender { get; set; } = PreferenciasSanas;

    /// <summary>Hipervisor, arranque seguro, DMA y modo usuario; la integridad de memoria pedida y en marcha.</summary>
    public DatosDeviceGuard? DeviceGuard { get; set; } = new([1, 2, 3, 5], [2], [2]);

    public bool? Dma { get; set; } = true;

    public EstiloDeParticion Estilo { get; set; } = EstiloDeParticion.Gpt;

    /// <summary>El disco por el que se ha preguntado el estilo de partición.</summary>
    public string? DiscoPreguntado { get; private set; }

    public ConfiguracionSmb Smb { get; set; } = new(true, true, "");

    public List<AdaptadorDeRed> Adaptadores { get; } = [new(IdDeLaRed, "Ethernet", ["192.168.1.1"])];

    /// <summary>
    /// La cuenta Administrador de Windows (desactivada, como viene) y la de una persona de este equipo, «Marisol»: un
    /// nombre inventado que no es una palabra de los textos, para ver que el informe para compartir lo quita.
    /// </summary>
    public List<MiembroDeGrupo>? Administradores { get; set; } =
    [
        new($@"{Environment.MachineName}\Administrador", "S-1-5-21-1111111111-2222222222-3333333333-500", 1),
        new($@"{Environment.MachineName}\Marisol", "S-1-5-21-1111111111-2222222222-3333333333-1001", 1),
    ];

    public List<CuentaLocal>? Cuentas { get; set; } =
    [
        new("Administrador", 500, Desactivada: true),
        new("Invitado", 501, Desactivada: true),
        new("Marisol", 1001, Desactivada: false),
    ];

    /// <summary>La suscripción que trae Windows: «SCM Event Log Filter» → «SCM Event Log Consumer».</summary>
    public List<FiltroWmi> FiltrosWmi { get; } = [new("SCM Event Log Filter", "select * from MSFT_SCMEventLogEvent")];

    public List<ConsumidorWmi> ConsumidoresWmi { get; } = [new("NTEventLogEventConsumer", "SCM Event Log Consumer", null)];

    public List<EnlaceWmi> EnlacesWmi { get; } =
        [new(@"__EventFilter.Name=""SCM Event Log Filter""", @"NTEventLogEventConsumer.Name=""SCM Event Log Consumer""")];

    /// <summary>true: WMI no deja leer las suscripciones.</summary>
    public bool SinWmi { get; set; }

    /// <summary>Una tarea normal de Windows: desfragmentar.</summary>
    public List<TareaProgramada> Tareas { get; } =
        [new(@"\Microsoft\Windows\Defrag\ScheduledDefrag", true, [new(@"%windir%\system32\defrag.exe", "-c -h -o -$")])];

    public List<TrabajoBits> TrabajosBits { get; } = [];

    /// <summary>Cuántas veces se ha preguntado a BITS por sus trabajos.</summary>
    public int PreguntasABits { get; private set; }

    /// <summary>Los eventos de cada registro (System, Security…).</summary>
    public List<(string Registro, EventoLeido Evento)> Eventos { get; } = [];

    /// <summary>Registros de eventos que Windows no deja leer.</summary>
    public HashSet<string> RegistrosIlegibles { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Las líneas del archivo hosts; null si no existe.</summary>
    public List<string>? Hosts { get; set; } = [.. HostsDeWindows];

    public bool HostsIlegible { get; set; }

    /// <summary>El último archivo de texto que ha pedido la auditoría.</summary>
    public string? ArchivoLeido { get; private set; }

    /// <summary>Un evento como los que da wevtutil, con sus datos por nombre.</summary>
    public static EventoLeido Evento(int id, string proveedor, DateTime? fecha, params (string Nombre, string Valor)[] datos) =>
        new(id, fecha, proveedor, datos.ToDictionary(dato => dato.Nombre, dato => dato.Valor, StringComparer.OrdinalIgnoreCase));

    public bool TieneBateria()
    {
        Fallar(nameof(TieneBateria));
        return Bateria;
    }

    public LecturaPreferenciasDefender LeerPreferenciasDefender()
    {
        Fallar(nameof(LeerPreferenciasDefender));
        return PreferenciasDeDefender is null
            ? new LecturaPreferenciasDefender(null, "Microsoft Defender no ha dado sus ajustes.")
            : new LecturaPreferenciasDefender(PreferenciasDeDefender, "");
    }

    public DatosDeviceGuard? LeerDeviceGuard()
    {
        Fallar(nameof(LeerDeviceGuard));
        return DeviceGuard;
    }

    public bool? LeerProteccionDma()
    {
        Fallar(nameof(LeerProteccionDma));
        return Dma;
    }

    public EstiloDeParticion LeerEstiloDeParticion(string unidad)
    {
        Fallar(nameof(LeerEstiloDeParticion));
        DiscoPreguntado = unidad;
        return Estilo;
    }

    public ConfiguracionSmb LeerConfiguracionSmb()
    {
        Fallar(nameof(LeerConfiguracionSmb));
        return Smb;
    }

    public IReadOnlyList<AdaptadorDeRed> LeerAdaptadores()
    {
        Fallar(nameof(LeerAdaptadores));
        return Adaptadores;
    }

    public IReadOnlyList<MiembroDeGrupo>? LeerAdministradores()
    {
        Fallar(nameof(LeerAdministradores));
        return Administradores;
    }

    public IReadOnlyList<CuentaLocal>? LeerCuentasLocales()
    {
        Fallar(nameof(LeerCuentasLocales));
        return Cuentas;
    }

    public LecturaWmiPermanente LeerSuscripcionesWmi()
    {
        Fallar(nameof(LeerSuscripcionesWmi));
        return SinWmi
            ? new LecturaWmiPermanente(null, null, null, "Windows no deja leer ese dato.")
            : new LecturaWmiPermanente(FiltrosWmi, ConsumidoresWmi, EnlacesWmi, "");
    }

    public LecturaTareas LeerTareas()
    {
        Fallar(nameof(LeerTareas));
        return new LecturaTareas(Tareas, 0, "");
    }

    public LecturaBits LeerTrabajosBits()
    {
        Fallar(nameof(LeerTrabajosBits));
        PreguntasABits++;
        return new LecturaBits(TrabajosBits, "");
    }

    public LecturaEventos LeerEventos(string registro, IReadOnlyList<int> ids, TimeSpan antiguedad, string? proveedor)
    {
        Fallar(nameof(LeerEventos));
        if (RegistrosIlegibles.Contains(registro)) return new LecturaEventos(null, "Windows no deja leer ese registro de eventos.");
        DateTime desde = DateTime.Now - antiguedad;
        List<EventoLeido> eventos = Eventos
            .Where(par => par.Registro.Equals(registro, StringComparison.OrdinalIgnoreCase))
            .Select(par => par.Evento)
            .Where(evento => ids.Contains(evento.Id)
                             && (proveedor is null || evento.Proveedor.Equals(proveedor, StringComparison.OrdinalIgnoreCase))
                             && (evento.Fecha is not DateTime fecha || fecha >= desde))
            .OrderByDescending(evento => evento.Fecha)
            .ToList();
        return new LecturaEventos(eventos, "");
    }

    public LecturaArchivo LeerLineas(string ruta)
    {
        Fallar(nameof(LeerLineas));
        ArchivoLeido = ruta;
        if (HostsIlegible) return new LecturaArchivo(null, Existe: true, "Windows no deja leer el archivo.");
        return Hosts is null ? new LecturaArchivo(null, Existe: false, "") : new LecturaArchivo(Hosts, Existe: true, "");
    }
}
