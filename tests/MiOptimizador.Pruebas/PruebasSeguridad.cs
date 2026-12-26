using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>
/// La auditoría de seguridad sobre el Windows simulado: cada regla da el color que toca, un fallo no para lo demás, no
/// cambia nada y el informe guardado no lleva datos personales. Lo que no está en el Registro (WMI, COM, funciones
/// nativas) sale de <see cref="FuentesSeguridadSimuladas"/>: por defecto, un equipo bien protegido.
/// </summary>
public sealed partial class PruebasSeguridad : PruebaSimulada, IDisposable
{
    private const string VersionDeWindows = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private const string Uac = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string CortafuegosLocal = @"HKLM\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\";
    private const string CortafuegosDirectiva = @"HKLM\SOFTWARE\Policies\Microsoft\WindowsFirewall\";
    private const string ArranqueSeguro = @"HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot\State";
    private const string Sac = @"HKLM\SYSTEM\CurrentControlSet\Control\CI\Policy";
    private const string Smb1Servidor = @"HKLM\SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters";
    private const string EscritorioRemoto = @"HKLM\SYSTEM\CurrentControlSet\Control\Terminal Server";
    private const string PausaDeUpdate = @"HKLM\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
    private const string Run = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string MarcasRun = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private const string Lsa = @"HKLM\SYSTEM\CurrentControlSet\Control\Lsa";

    private const string TituloSmb1 = "SMBv1 (protocolo antiguo)";

    private readonly IFuentesSeguridad _fuentesDeAntes = Auditoria.Fuentes;
    private readonly FuentesSeguridadSimuladas _fuentes = new();
    private readonly string _apps;
    private readonly string _temporal;

    public PruebasSeguridad()
    {
        Auditoria.Fuentes = _fuentes;
        // Con los nombres largos, como las compara la auditoría (en GitHub la carpeta temporal es C:\Users\RUNNER~1\...).
        _apps = Path.GetFullPath(CarpetaDePrueba("Apps"));
        _temporal = Path.GetFullPath(CarpetaDePrueba("Temp"));

        // Un Windows 11 Pro normal, con el cortafuegos en marcha. La carpeta temporal de la persona es la de la prueba.
        Windows.PonerValor(VersionDeWindows, "InstallationType", "Client", RegistryValueKind.String);
        Windows.PonerValor(VersionDeWindows, "EditionID", "Professional", RegistryValueKind.String);
        Windows.PonerValor(VersionDeWindows, "CurrentBuildNumber", "26200", RegistryValueKind.String);
        Windows.PonerValor(VersionDeWindows, "DisplayVersion", "25H2", RegistryValueKind.String);
        Windows.PonerValor(VersionDeWindows, "UBR", 7462);
        Windows.PonerServicio("MpsSvc", new EstadoServicio(TipoInicio.Automatico, Retrasado: false, EnMarcha: true));
        Windows.PonerServicio("wuauserv", new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: false));
        Windows.PonerValor(@"HKCU\Environment", "TEMP", _temporal, RegistryValueKind.ExpandString);
    }

    /// <summary>La auditoría guarda sus fuentes en un sitio compartido: cada prueba deja las que había.</summary>
    void IDisposable.Dispose()
    {
        Auditoria.Fuentes = _fuentesDeAntes;
        Dispose();
    }

    // ---------- Todo junto ----------

    /// <summary>Lo que en un equipo bien protegido solo informa: no es ni bueno ni malo, depende de cada uno.</summary>
    private static readonly string[] InformativosDeUnEquipoSano =
    [
        "Acceso controlado a carpetas", "Reglas ASR", "Administradores del equipo", "Credential Guard", "Nombres en la red local",
        "Servidores DNS",
    ];

    [Fact]
    public void Un_equipo_bien_protegido_sale_todo_en_verde_y_con_100_puntos()
    {
        PonerTodoEnVerde();

        InformeSeguridad informe = Auditoria.Revisar();

        Assert.Equal(43, informe.Puntos.Count);
        Assert.Equal(InformativosDeUnEquipoSano,
            informe.Puntos.Where(punto => punto.Estado == Semaforo.Info).Select(punto => punto.Titulo));
        Assert.All(informe.Puntos.Where(punto => punto.Estado != Semaforo.Info), punto => EsDeColor("Verde", punto));
        Assert.All(informe.Puntos, punto => Assert.False(string.IsNullOrWhiteSpace(punto.Resumen)));
        Assert.Equal(100, informe.Puntuacion);
        Assert.Equal("100 de 100 (37 bien, 0 a revisar, 0 con riesgo)", informe.TextoPuntuacion());
        Assert.Equal("Windows 11 Pro 25H2 (compilación 26200.7462)", informe.Windows);
    }

    [Fact]
    public void Los_puntos_salen_agrupados_en_las_doce_areas_y_en_su_orden()
    {
        string[] areas =
        [
            "Antivirus", "Cortafuegos", "SmartScreen y Smart App Control", "Control de cuentas", "Núcleo y credenciales",
            "Arranque y disco", "Compatibilidad antitrampas", "Red", "Nombres y DNS", "Windows Update", "Programas de inicio",
            "Rastros sospechosos",
        ];
        Assert.Equal(areas, Auditoria.Areas);

        // La de los antitrampas solo sale si la persona juega.
        foreach (UsoDelEquipo uso in Enum.GetValues<UsoDelEquipo>())
        {
            IReadOnlyList<PuntoSeguridad> puntos = Auditoria.Revisar(new PerfilEquipo(TipoDeEquipo.Escritorio, uso, false)).Puntos;

            List<string> grupos = puntos
                .Where((punto, i) => i == 0 || punto.Area != puntos[i - 1].Area)
                .Select(punto => punto.Area)
                .ToList();
            Assert.Equal(areas.Where(area => uso == UsoDelEquipo.Gaming || area != "Compatibilidad antitrampas"), grupos);
            Assert.Equal(puntos.Count, puntos.Select(punto => punto.Titulo).Distinct().Count());
            Assert.Equal(uso == UsoDelEquipo.Gaming ? 44 : 43, puntos.Count);
        }
    }

    [Fact]
    public void Solo_mira_y_no_cambia_nada_aunque_encuentre_riesgos()
    {
        Windows.PonerValor(Uac, "EnableLUA", 0);
        Windows.PonerValor(CortafuegosLocal + "PublicProfile", "EnableFirewall", 0);
        Windows.PonerServicio("wuauserv", new EstadoServicio(TipoInicio.Deshabilitado, Retrasado: false, EnMarcha: false));
        _fuentes.Defender = FuentesSeguridadSimuladas.DefenderSano with { TiempoReal = false };
        string sospechoso = CrearApp("Rara", _temporal, "rara.exe");
        _fuentes.Firmas["rara.exe"] = FirmaDigital.TRUST_E_NOSIGNATURE;
        List<string> antes = Windows.Foto();

        InformeSeguridad informe = Auditoria.Revisar();
        using (Consola.Usar(new PantallaApuntada())) Auditoria.Mostrar(informe);
        Auditoria.Guardar(informe, Path.Combine(CarpetaDePrueba("Informes"), "seguridad.md"));

        string[] rojos = ["Antivirus", "Cortafuegos", "Control de cuentas", "Actualizaciones", "Programas de inicio"];
        Assert.Equal(rojos, informe.Puntos.Where(punto => punto.Estado == Semaforo.Rojo).Select(punto => punto.Titulo));
        Assert.Empty(Windows.Sucesos);
        Assert.Equal(antes, Windows.Foto());
        Assert.False(Respaldo.Existe);
        Assert.True(File.Exists(sospechoso)); // Ni siquiera toca el programa sospechoso: solo lo enseña.
    }

    [Fact]
    public void Si_falla_una_fuente_solo_ese_punto_sale_sin_datos()
    {
        PonerTodoEnVerde();
        _fuentes.Fallan.Add(nameof(IFuentesSeguridad.LeerDefender));

        InformeSeguridad informe = Auditoria.Revisar();

        PuntoSeguridad antivirus = Assert.Single(informe.Puntos, punto => punto.Estado == Semaforo.SinDatos);
        Assert.Equal("Antivirus", antivirus.Titulo);
        Assert.Equal("No se ha podido comprobar.", antivirus.Resumen);
        Assert.Equal("Error inesperado al comprobarlo (InvalidOperationException).", Assert.Single(antivirus.Detalle));
        // Los demás ajustes de Defender se siguen revisando: salen de otra pregunta y del Registro.
        Assert.Equal(InformativosDeUnEquipoSano,
            informe.Puntos.Where(punto => punto.Estado == Semaforo.Info).Select(punto => punto.Titulo));
        Assert.Equal(100, informe.Puntuacion); // Lo que no se ha podido comprobar no cuenta.
        Assert.Equal("100 de 100 (36 bien, 0 a revisar, 0 con riesgo, 1 sin poder comprobar)", informe.TextoPuntuacion());
    }

    [Fact]
    public void Aunque_fallen_todas_las_fuentes_revisa_todo_sin_lanzar_errores()
    {
        PonerTodoEnVerde();
        foreach (string metodo in typeof(IFuentesSeguridad).GetMethods().Select(miembro => miembro.Name)) _fuentes.Fallan.Add(metodo);

        InformeSeguridad informe = Auditoria.Revisar();

        Assert.Equal(43, informe.Puntos.Count);
        string[] sinDatos =
        [
            "Antivirus", "Protección en la nube", "Aplicaciones no deseadas (PUA)", "Acceso controlado a carpetas",
            "Control de cuentas", "Administradores del equipo", "Cuenta de invitado", "Credential Guard",
            "Protección DMA del kernel", "Integridad de memoria", "Arranque seguro", "Chip de seguridad (TPM)",
            "Cifrado del disco", "Disco del sistema (GPT y UEFI)", TituloSmb1, "Firma SMB", "Puertos abiertos", "Archivo hosts",
            "Servidores DNS", "Actualizaciones", "Programas de inicio", "Tareas programadas", "Suscripciones de WMI",
            "Trabajos de BITS", "Registros de eventos borrados", "Cambios en Microsoft Defender", "Cortafuegos apagado",
        ];
        Assert.Equal(sinDatos, informe.Puntos.Where(punto => punto.Estado == Semaforo.SinDatos).Select(punto => punto.Titulo));
        Assert.All(informe.Puntos.Where(punto => punto.Estado == Semaforo.SinDatos), punto => Assert.NotEmpty(punto.Detalle));
        // Lo que sale del Registro y de los servicios se sigue revisando.
        string[] verdes =
        [
            "Exclusiones del antivirus", "Cortafuegos", "SmartScreen", "Smart App Control", "Protección de administrador",
            "Inicio de sesión automático", "Protección LSA", "Controladores vulnerables", "NTLMv1 (contraseñas antiguas en red)",
            "Escritorio remoto", "Acceso remoto", "Cifrado de las conexiones (TLS)", "Programas desviados (IFEO)",
            "Servicios con la ruta sin comillas",
        ];
        Assert.Equal(verdes, informe.Puntos.Where(punto => punto.Estado == Semaforo.Verde).Select(punto => punto.Titulo));
        Assert.Equal(["Reglas ASR", "Nombres en la red local"],
            informe.Puntos.Where(punto => punto.Estado == Semaforo.Info).Select(punto => punto.Titulo));
        Assert.Empty(Windows.Sucesos);
    }

    [Theory]
    [InlineData(15, 0, 0, 0, 0, 100)]
    [InlineData(0, 1, 3, 0, 0, 13)] // 12,5 se redondea hacia arriba.
    [InlineData(2, 1, 1, 0, 0, 63)] // 62,5 → 63.
    [InlineData(1, 1, 1, 4, 2, 50)] // Lo informativo y lo que no se ha podido comprobar no cuentan.
    [InlineData(0, 0, 2, 0, 0, 0)]
    [InlineData(0, 0, 0, 3, 2, -1)] // Nada calificado: sin puntuación.
    public void La_puntuacion_cuenta_los_verdes_y_la_mitad_de_los_amarillos(
        int verdes, int amarillos, int rojos, int informativos, int sinDatos, int esperada)
    {
        var puntos = new List<PuntoSeguridad>();
        void Poner(Semaforo estado, int cuantos)
        {
            for (int i = 0; i < cuantos; i++)
                puntos.Add(new PuntoSeguridad("Antivirus", $"{estado} {i}", estado, "Resumen", [], null, null, null));
        }
        Poner(Semaforo.Verde, verdes);
        Poner(Semaforo.Amarillo, amarillos);
        Poner(Semaforo.Rojo, rojos);
        Poner(Semaforo.Info, informativos);
        Poner(Semaforo.SinDatos, sinDatos);

        var informe = new InformeSeguridad(DateTime.Now, "Windows de prueba", puntos);

        int? esperado = esperada < 0 ? null : esperada;
        Assert.Equal(esperado, informe.Puntuacion);
        Assert.Equal(verdes, informe.Verdes);
        Assert.Equal(amarillos, informe.Amarillos);
        Assert.Equal(rojos, informe.Rojos);
        Assert.Equal(sinDatos, informe.SinComprobar);
        string cuenta = $"{verdes} bien, {amarillos} a revisar, {rojos} con riesgo" +
            (sinDatos > 0 ? $", {sinDatos} sin poder comprobar" : "");
        Assert.Equal(esperado is int nota ? $"{nota} de 100 ({cuenta})" : $"sin calificar ({cuenta})", informe.TextoPuntuacion());
    }

    // ---------- Antivirus ----------

    [Theory]
    [InlineData("Apagada")]
    [InlineData("Activa")] // Aunque Seguridad de Windows aún no lo dé por apagado.
    public void Sin_proteccion_en_tiempo_real_y_sin_otro_antivirus_es_rojo(string estadoDeDefender)
    {
        _fuentes.Defender = FuentesSeguridadSimuladas.DefenderSano with { TiempoReal = false };
        _fuentes.Antivirus = [new("Microsoft Defender Antivirus", Enum.Parse<EstadoProteccion>(estadoDeDefender), true)];

        PuntoSeguridad punto = Punto("Antivirus");

        EsDeColor("Rojo", punto);
        Assert.Contains("Protección en tiempo real: apagada.", punto.Detalle);
        Assert.Equal("windowsdefender://threatsettings", punto.Enlace);
    }

    [Theory]
    [InlineData(true, "Verde")]
    [InlineData(false, "Amarillo")]
    public void Otro_antivirus_activo_protege_si_esta_al_dia(bool alDia, string color)
    {
        _fuentes.Defender = FuentesSeguridadSimuladas.DefenderSano with { ModoEjecucion = "Passive Mode", TiempoReal = false };
        _fuentes.Antivirus =
        [
            new("Microsoft Defender Antivirus", EstadoProteccion.Apagada, true),
            new("Antivirus de ejemplo", EstadoProteccion.Activa, alDia),
        ];

        PuntoSeguridad punto = Punto("Antivirus");

        EsDeColor(color, punto);
        Assert.Contains("«Antivirus de ejemplo»", punto.Resumen);
        Assert.Equal("windowsdefender://providers", punto.Enlace);
    }

    [Theory]
    [InlineData(0, "Verde")]
    [InlineData(2, "Verde")]
    [InlineData(3, "Amarillo")]
    [InlineData(7, "Amarillo")]
    [InlineData(8, "Rojo")]
    public void Las_definiciones_de_virus_viejas_avisan_y_las_muy_viejas_son_un_riesgo(int dias, string color)
    {
        _fuentes.Defender = FuentesSeguridadSimuladas.DefenderSano with { DiasDeFirmas = (uint)dias };

        EsDeColor(color, Punto("Antivirus"));
    }

    [Fact]
    public void Definiciones_de_virus_que_nunca_se_han_actualizado_o_caducadas_son_un_riesgo()
    {
        _fuentes.Defender = FuentesSeguridadSimuladas.DefenderSano with { DiasDeFirmas = null, FirmasNuncaActualizadas = true };
        EsDeColor("Rojo", Punto("Antivirus"));

        _fuentes.Defender = FuentesSeguridadSimuladas.DefenderSano with { FirmasCaducadas = true };
        EsDeColor("Rojo", Punto("Antivirus"));
    }

    [Fact]
    public void Sin_proteccion_contra_alteraciones_conviene_revisarlo()
    {
        _fuentes.Defender = FuentesSeguridadSimuladas.DefenderSano with { ProteccionContraAlteraciones = false };

        PuntoSeguridad punto = Punto("Antivirus");

        EsDeColor("Amarillo", punto);
        Assert.Contains("protección contra alteraciones", punto.Resumen);
        Assert.Equal("windowsdefender://threatsettings", punto.Enlace);
    }

    [Fact]
    public void Un_antivirus_en_pausa_conviene_revisarlo()
    {
        _fuentes.Defender = FuentesSeguridadSimuladas.DefenderSano with { ModoEjecucion = "Passive Mode" };
        _fuentes.Antivirus = [new("Antivirus de ejemplo", EstadoProteccion.Pausada, true)];

        PuntoSeguridad punto = Punto("Antivirus");

        EsDeColor("Amarillo", punto);
        Assert.Equal("«Antivirus de ejemplo» está en pausa: ahora mismo no te protege del todo.", punto.Resumen);
    }

    [Fact]
    public void Si_ningun_antivirus_esta_activo_es_rojo()
    {
        _fuentes.Defender = new DatosDefender("Not running", MotorActivo: false, AntivirusActivo: false, TiempoReal: false,
            ProteccionContraAlteraciones: null, DiasDeFirmas: null, FirmasNuncaActualizadas: false, FirmasCaducadas: null,
            SmartAppControl: null);
        _fuentes.Antivirus = [new("Microsoft Defender Antivirus", EstadoProteccion.Apagada, true)];

        PuntoSeguridad punto = Punto("Antivirus");

        EsDeColor("Rojo", punto);
        Assert.Equal("Ningún antivirus está activo.", punto.Resumen);
    }

    [Theory]
    [InlineData("sano", "Verde")]
    [InlineData("apagado", "Rojo")]
    [InlineData("sin datos", "SinDatos")]
    public void En_Windows_Server_el_antivirus_se_juzga_por_lo_que_dice_Defender(string defender, string color)
    {
        EnWindowsServer();
        _fuentes.Defender = defender switch
        {
            "sano" => FuentesSeguridadSimuladas.DefenderSano,
            "apagado" => FuentesSeguridadSimuladas.DefenderSano with { ModoEjecucion = "Not running", AntivirusActivo = false },
            _ => null,
        };

        EsDeColor(color, Punto("Antivirus"));
    }

    // ---------- Cortafuegos ----------

    [Theory]
    [InlineData("PublicProfile", 2, "Rojo")]       // La red pública siempre es grave.
    [InlineData("StandardProfile", 2, "Rojo")]     // La privada, si es la que se usa ahora.
    [InlineData("StandardProfile", 4, "Amarillo")] // La privada, si ahora no se usa.
    [InlineData("StandardProfile", -1, "Rojo")]    // Sin saber qué red se usa: la privada es la de casi todas las casas.
    [InlineData("DomainProfile", 2, "Amarillo")]
    [InlineData("DomainProfile", 1, "Rojo")]
    public void El_cortafuegos_apagado_es_un_riesgo_en_la_red_que_importa(string perfil, int enUso, string color)
    {
        Windows.PonerValor(CortafuegosLocal + perfil, "EnableFirewall", 0);
        _fuentes.PerfilesActivos = enUso < 0 ? null : enUso;

        PuntoSeguridad punto = Punto("Cortafuegos");

        EsDeColor(color, punto);
        Assert.Equal("windowsdefender://network", punto.Enlace);
    }

    [Fact]
    public void La_directiva_del_cortafuegos_manda_sobre_el_ajuste_del_equipo()
    {
        Windows.PonerValor(CortafuegosLocal + "PublicProfile", "EnableFirewall", 1);
        Windows.PonerValor(CortafuegosDirectiva + "PublicProfile", "EnableFirewall", 0);

        PuntoSeguridad punto = Punto("Cortafuegos");

        EsDeColor("Rojo", punto);
        Assert.Contains("(lo impone una directiva de tu organización)", punto.Resumen);

        Windows.PonerValor(CortafuegosLocal + "PublicProfile", "EnableFirewall", 0);
        Windows.PonerValor(CortafuegosDirectiva + "PublicProfile", "EnableFirewall", 1);

        EsDeColor("Verde", Punto("Cortafuegos"));
    }

    [Fact]
    public void Con_el_servicio_del_cortafuegos_parado_es_rojo()
    {
        Windows.PonerServicio("MpsSvc", new EstadoServicio(TipoInicio.Automatico, Retrasado: false, EnMarcha: false));

        PuntoSeguridad punto = Punto("Cortafuegos");

        EsDeColor("Rojo", punto);
        Assert.Contains("Servicio del cortafuegos de Windows: parado.", punto.Detalle);
    }

    [Fact]
    public void Otro_cortafuegos_activo_protege_pero_el_de_Windows_no_cuenta_como_otro()
    {
        Windows.PonerValor(CortafuegosLocal + "PublicProfile", "EnableFirewall", 0);
        _fuentes.Cortafuegos = [new("Firewall de Windows", EstadoProteccion.Activa, null)];

        EsDeColor("Rojo", Punto("Cortafuegos"));

        _fuentes.Cortafuegos = [new("Cortafuegos de ejemplo", EstadoProteccion.Activa, null)];

        PuntoSeguridad punto = Punto("Cortafuegos");
        EsDeColor("Verde", punto);
        Assert.Equal("Te protege el cortafuegos de «Cortafuegos de ejemplo».", punto.Resumen);
    }

    // ---------- SmartScreen y Smart App Control ----------

    [Theory]
    [InlineData(-1, null, null, "Verde")]
    [InlineData(0, null, null, "Amarillo")]
    [InlineData(1, "Block", null, "Verde")]
    [InlineData(1, null, "Off", "Verde")] // La directiva manda sobre el ajuste del equipo.
    [InlineData(-1, null, "Off", "Amarillo")]
    [InlineData(-1, null, "Warn", "Verde")]
    public void SmartScreen_apagado_conviene_revisarlo(int directiva, string? nivel, string? local, string color)
    {
        const string Directivas = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\System";
        if (directiva >= 0) Windows.PonerValor(Directivas, "EnableSmartScreen", directiva);
        if (nivel is not null) Windows.PonerValor(Directivas, "ShellSmartScreenLevel", nivel, RegistryValueKind.String);
        if (local is not null)
        {
            Windows.PonerValor(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", local,
                RegistryValueKind.String);
        }

        PuntoSeguridad punto = Punto("SmartScreen");

        EsDeColor(color, punto);
        Assert.Equal(nivel == "Block", punto.Resumen.Contains("no deja saltarse el aviso"));
        Assert.Equal("windowsdefender://appbrowser", punto.Enlace);
    }

    [Theory]
    [InlineData(1, "Verde")]
    [InlineData(2, "Info")] // En evaluación.
    [InlineData(0, "Info")] // Apagado: en muchos equipos solo vuelve reinstalando Windows, así que no se cuenta como fallo.
    [InlineData(-1, "Info")]
    public void Smart_App_Control_solo_cuenta_si_esta_encendido(int estado, string color)
    {
        if (estado >= 0) Windows.PonerValor(Sac, "VerifiedAndReputablePolicyState", estado);

        PuntoSeguridad punto = Punto("Smart App Control");

        EsDeColor(color, punto);
        Assert.Equal("windowsdefender://smartapp", punto.Enlace);
    }

    // ---------- Control de cuentas ----------

    [Theory]
    [InlineData(-1, -1, -1, false, -1, "Verde")]   // Como viene en Windows.
    [InlineData(0, -1, -1, false, -1, "Rojo")]     // UAC desactivado.
    [InlineData(1, 0, -1, false, -1, "Rojo")]      // Da permisos de administrador sin preguntar.
    [InlineData(1, 5, 0, false, -1, "Amarillo")]   // Pregunta sin oscurecer la pantalla.
    [InlineData(1, 4, 0, false, -1, "Amarillo")]
    [InlineData(1, 2, 0, false, -1, "Verde")]      // Con 2 la pantalla se oscurece siempre.
    [InlineData(-1, -1, -1, true, -1, "Amarillo")] // La cuenta Administrador que trae Windows no pide permiso...
    [InlineData(-1, -1, -1, true, 1, "Verde")]     // ...salvo que se le haya pedido.
    public void El_control_de_cuentas_desactivado_es_un_riesgo(
        int lua, int consentimiento, int escritorioSeguro, bool administradorIntegrado, int filtrar, string color)
    {
        if (lua >= 0) Windows.PonerValor(Uac, "EnableLUA", lua);
        if (consentimiento >= 0) Windows.PonerValor(Uac, "ConsentPromptBehaviorAdmin", consentimiento);
        if (escritorioSeguro >= 0) Windows.PonerValor(Uac, "PromptOnSecureDesktop", escritorioSeguro);
        if (filtrar >= 0) Windows.PonerValor(Uac, "FilterAdministratorToken", filtrar);
        _fuentes.AdministradorIntegrado = administradorIntegrado;

        PuntoSeguridad punto = Punto("Control de cuentas");

        EsDeColor(color, punto);
        Assert.Null(punto.Enlace);
    }

    [Theory]
    [InlineData(2, "Verde")]
    [InlineData(1, "Info")]
    [InlineData(-1, "Info")]
    public void La_proteccion_de_administrador_es_opcional(int modo, string color)
    {
        if (modo >= 0) Windows.PonerValor(Uac, "TypeOfAdminApprovalMode", modo);

        EsDeColor(color, Punto("Protección de administrador"));
    }

    // ---------- Arranque y disco ----------

    [Theory]
    [InlineData(2, true, -1, "Verde")]
    [InlineData(2, false, -1, "Amarillo")]
    [InlineData(2, false, 1, "Amarillo")] // Pedida, pero aún sin funcionar.
    [InlineData(-1, null, -1, "SinDatos")]
    public void Integridad_de_memoria(int vbs, bool? enMarcha, int pedida, string color)
    {
        _fuentes.Nucleo = new AislamientoDelNucleo(vbs, enMarcha);
        if (pedida >= 0)
        {
            Windows.PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity",
                "Enabled", pedida);
        }

        PuntoSeguridad punto = Punto("Integridad de memoria");

        EsDeColor(color, punto);
        Assert.Equal(pedida == 1, punto.Resumen.Contains("pedida"));
    }

    [Theory]
    [InlineData(2, 1, "Verde")]
    [InlineData(2, 0, "Amarillo")]
    [InlineData(2, -1, "SinDatos")]
    [InlineData(1, -1, "Amarillo")] // Arranque antiguo (BIOS): no puede tener arranque seguro.
    public void Arranque_seguro(int firmware, int estado, string color)
    {
        _fuentes.Firmware = firmware;
        if (estado >= 0) Windows.PonerValor(ArranqueSeguro, "UEFISecureBootEnabled", estado);

        EsDeColor(color, Punto("Arranque seguro"));
    }

    [Fact]
    public void Avisa_de_los_certificados_del_arranque_seguro_sin_quitarle_el_verde()
    {
        Windows.PonerValor(ArranqueSeguro, "UEFISecureBootEnabled", 1);
        Windows.PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot\Servicing", "UEFICA2023Status", "NotStarted",
            RegistryValueKind.String);

        PuntoSeguridad punto = Punto("Arranque seguro");

        EsDeColor("Verde", punto);
        Assert.Contains(punto.Detalle, linea => linea.Contains("todavía no ha renovado los certificados"));
    }

    [Theory]
    [InlineData("Version20", "Verde")]
    [InlineData("Version12", "Amarillo")]
    [InlineData("NoHay", "Amarillo")]
    [InlineData("NoSeSabe", "SinDatos")]
    public void Chip_de_seguridad(string chip, string color)
    {
        _fuentes.Tpm = new LecturaTpm(Enum.Parse<ChipTpm>(chip), chip == "NoSeSabe" ? NativoSeguridad.TBS_E_SERVICE_NOT_RUNNING : 0);

        PuntoSeguridad punto = Punto("Chip de seguridad (TPM)");

        EsDeColor(color, punto);
        Assert.Equal(chip == "NoSeSabe", punto.Detalle.Contains("El servicio de Windows que habla con el chip está parado o desactivado."));
    }

    [Theory]
    [InlineData("Activado", "Verde", true)]
    [InlineData("Desactivado", "Amarillo", false)]
    [InlineData("Suspendido", "Amarillo", true)]
    [InlineData("EsperandoActivacion", "Amarillo", false)]
    [InlineData("Cifrando", "Info", true)]
    [InlineData("Descifrando", "Info", false)]
    [InlineData("NoCifrable", "Info", false)]
    [InlineData("NoSeSabe", "SinDatos", false)]
    public void Con_el_disco_cifrado_recuerda_guardar_la_clave_de_recuperacion(string cifrado, string color, bool recuerdaLaClave)
    {
        _fuentes.Cifrado = Enum.Parse<CifradoBitLocker>(cifrado);

        PuntoSeguridad punto = Punto("Cifrado del disco");

        EsDeColor(color, punto);
        Assert.Equal(Rutas.DiscoWindows + @":\", _fuentes.UnidadPreguntada);
        Assert.Equal(recuerdaLaClave, punto.Consejo?.Contains("«clave de recuperación» guardada fuera de este equipo") == true);
    }

    // ---------- Red ----------

    [Fact]
    public void SMBv1_activo_es_un_riesgo()
    {
        _fuentes.Smb1["SMB1Protocol-Server"] = 1;

        PuntoSeguridad punto = Punto(TituloSmb1);

        EsDeColor("Rojo", punto);
        Assert.Contains("SMB 1.0/CIFS", punto.Consejo);

        Windows.PonerValor(Smb1Servidor, "SMB1", 0); // Instalado, pero apagado a propósito.

        EsDeColor("Verde", Punto(TituloSmb1));
    }

    [Fact]
    public void El_cliente_SMBv1_solo_cuenta_si_Windows_lo_tiene_instalado()
    {
        Windows.PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Services\mrxsmb10", "Start", 2);
        Windows.PonerValor(@"HKLM\SYSTEM\CurrentControlSet\Services\LanmanWorkstation", "DependOnService",
            new[] { "Bowser", "MRxSmb20", "MRxSmb10", "NSI" }, RegistryValueKind.MultiString);
        _fuentes.Smb1["SMB1Protocol-Client"] = 1;

        EsDeColor("Rojo", Punto(TituloSmb1));

        _fuentes.Smb1["SMB1Protocol-Client"] = 2; // Quedan restos en el Registro, pero la característica está quitada.

        EsDeColor("Verde", Punto(TituloSmb1));
    }

    [Fact]
    public void Sin_poder_preguntar_por_SMBv1_solo_vale_que_este_apagado_a_proposito()
    {
        _fuentes.SinSmb1 = true;

        EsDeColor("SinDatos", Punto(TituloSmb1));

        Windows.PonerValor(Smb1Servidor, "SMB1", 0);

        EsDeColor("Verde", Punto(TituloSmb1));
    }

    [Fact]
    public void En_Windows_antiguos_vale_la_caracteristica_de_SMBv1_entera()
    {
        _fuentes.Smb1.Clear();
        _fuentes.Smb1["SMB1Protocol"] = 1;

        EsDeColor("Rojo", Punto(TituloSmb1));
    }

    [Theory]
    [InlineData(-1, -1, -1, "Verde")]   // Como viene en Windows: apagado.
    [InlineData(0, -1, -1, "Amarillo")]
    [InlineData(0, 1, -1, "Amarillo")]
    [InlineData(0, 0, -1, "Rojo")]      // Encendido y sin pedir iniciar sesión antes (NLA).
    [InlineData(0, 0, 1, "Verde")]      // Una directiva lo prohíbe: manda sobre el ajuste.
    public void Escritorio_remoto(int denegar, int nla, int directiva, string color)
    {
        if (denegar >= 0) Windows.PonerValor(EscritorioRemoto, "fDenyTSConnections", denegar);
        if (nla >= 0) Windows.PonerValor(EscritorioRemoto + @"\WinStations\RDP-Tcp", "UserAuthentication", nla);
        if (directiva >= 0)
            Windows.PonerValor(@"HKLM\SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services", "fDenyTSConnections", directiva);

        PuntoSeguridad punto = Punto("Escritorio remoto");

        EsDeColor(color, punto);
        Assert.Equal("ms-settings:remotedesktop", punto.Enlace);
    }

    [Fact]
    public void Los_puertos_de_Windows_son_normales_y_los_de_otros_programas_se_revisan()
    {
        PuntoSeguridad soloWindows = Punto("Puertos abiertos");
        EsDeColor("Verde", soloWindows);
        Assert.Equal("Solo Windows espera conexiones desde otros equipos de la red (2 puertos).", soloWindows.Resumen);
        Assert.Contains(soloWindows.Detalle, linea => linea.StartsWith("Puerto 445, «System»: normal de Windows (compartir archivos"));

        const string Servidor = @"D:\Programas\Ejemplo\servidor.exe";
        _fuentes.Puertos.Add(new PuertoEnEscucha(true, IPAddress.Any, 8080, 5000) { Proceso = "servidor", Ruta = Servidor });
        _fuentes.Puertos.Add(new PuertoEnEscucha(true, IPAddress.IPv6Any, 8080, 5000) { Proceso = "servidor", Ruta = Servidor });
        _fuentes.Puertos.Add(new PuertoEnEscucha(true, IPAddress.Loopback, 9000, 6000) { Proceso = "local", Ruta = @"D:\Local\local.exe" });
        _fuentes.Puertos.Add(new PuertoEnEscucha(false, IPAddress.Any, 5353, 7000) { Proceso = "buscador" });

        PuntoSeguridad punto = Punto("Puertos abiertos");

        EsDeColor("Amarillo", punto);
        Assert.Equal("Un programa que no es de Windows espera conexiones desde otros equipos de la red.", punto.Resumen);
        Assert.Single(punto.Detalle, linea => linea.Contains("Puerto 8080")); // IPv4 e IPv6 del mismo programa: una línea.
        Assert.Contains($"Puerto 8080, «servidor»: no es de Windows. Comprueba que reconoces este programa ({Servidor}).", punto.Detalle);
        Assert.DoesNotContain(punto.Detalle, linea => linea.Contains("9000")); // Solo se le puede hablar desde este equipo.
        Assert.Contains(punto.Detalle, linea => linea.StartsWith("Además hay 1 puerto UDP"));
    }

    [Fact]
    public void Sin_puertos_abiertos_a_la_red_es_verde()
    {
        _fuentes.Puertos.Clear();

        PuntoSeguridad punto = Punto("Puertos abiertos");

        EsDeColor("Verde", punto);
        Assert.Equal("Ningún programa espera conexiones desde otros equipos de la red.", punto.Resumen);
    }

    // ---------- Windows Update ----------

    [Theory]
    [InlineData(10, "Verde")]
    [InlineData(45, "Verde")]
    [InlineData(46, "Amarillo")]
    [InlineData(75, "Amarillo")]
    [InlineData(76, "Rojo")]
    public void Windows_Update_avisa_cuando_la_ultima_actualizacion_es_vieja(int dias, string color)
    {
        _fuentes.Parche = new UltimoParche(DateTime.Today.AddDays(-dias), "KB5000001", "");

        PuntoSeguridad punto = Punto("Actualizaciones");

        EsDeColor(color, punto);
        Assert.Contains(punto.Detalle, linea => linea.StartsWith("Última actualización instalada: KB5000001, el "));
        Assert.Equal("ms-settings:windowsupdate", punto.Enlace);
    }

    [Fact]
    public void Windows_Update_desactivado_o_bloqueado_por_una_directiva_es_un_riesgo()
    {
        Windows.PonerServicio("wuauserv", new EstadoServicio(TipoInicio.Deshabilitado, Retrasado: false, EnMarcha: false));

        PuntoSeguridad punto = Punto("Actualizaciones");

        EsDeColor("Rojo", punto);
        Assert.Equal("El servicio de Windows Update está desactivado: el equipo no recibe los parches de seguridad.", punto.Resumen);

        Windows.PonerServicio("wuauserv", new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: false));
        Windows.PonerValor(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate", 1);

        punto = Punto("Actualizaciones");

        EsDeColor("Rojo", punto);
        Assert.Equal("Una directiva impide que Windows Update instale las actualizaciones automáticamente.", punto.Resumen);
    }

    [Fact]
    public void La_pausa_y_el_reinicio_pendiente_se_avisan_juntos()
    {
        Windows.PonerValor(PausaDeUpdate, "PauseUpdatesExpiryTime", FechaUtc(DateTime.UtcNow.AddDays(7)), RegistryValueKind.String);
        Windows.PonerValor(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired", "Prueba", 1);

        PuntoSeguridad punto = Punto("Actualizaciones");

        EsDeColor("Amarillo", punto);
        Assert.StartsWith("Las actualizaciones están en pausa hasta el ", punto.Resumen);
        Assert.Contains("Hay actualizaciones esperando a que reinicies el equipo.", punto.Detalle);
        Assert.Contains("Reanudar actualizaciones", punto.Consejo);
        Assert.Contains("Reinicia el equipo", punto.Consejo);
    }

    [Fact]
    public void Una_pausa_que_ya_ha_terminado_no_cuenta()
    {
        Windows.PonerValor(PausaDeUpdate, "PauseQualityUpdatesEndTime", FechaUtc(DateTime.UtcNow.AddDays(-3)), RegistryValueKind.String);

        EsDeColor("Verde", Punto("Actualizaciones"));
    }

    [Fact]
    public void Sin_la_fecha_de_la_ultima_actualizacion_no_se_puede_calificar()
    {
        _fuentes.Parche = new UltimoParche(null, "", "Windows no ha dado la fecha de ninguna actualización.");

        PuntoSeguridad punto = Punto("Actualizaciones");

        EsDeColor("SinDatos", punto);
        Assert.Contains("No se ha podido saber cuándo se instaló la última actualización. Windows no ha dado la fecha de " +
            "ninguna actualización.", punto.Detalle);
    }

    [Theory]
    [InlineData("9/11/2026", 2026, 9, 11)] // Mes/día/año, aunque Windows esté en español.
    [InlineData("12/01/2025", 2025, 12, 1)]
    [InlineData("23-10-2013", 2013, 10, 23)]
    [InlineData("20240115", 2024, 1, 15)]
    public void Lee_las_fechas_de_las_actualizaciones_en_todos_sus_formatos(string texto, int anio, int mes, int dia)
    {
        Assert.Equal(new DateTime(anio, mes, dia), FuentesDeWindows.FechaDeParche(texto));
    }

    [Fact]
    public void Lee_tambien_las_fechas_en_hexadecimal_y_no_se_inventa_las_que_no_entiende()
    {
        long hora = new DateTime(2025, 3, 15, 12, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
        Assert.Equal(DateTime.FromFileTimeUtc(hora).ToLocalTime().Date,
            FuentesDeWindows.FechaDeParche(hora.ToString("x16", CultureInfo.InvariantCulture)));

        Assert.Null(FuentesDeWindows.FechaDeParche(null));
        Assert.Null(FuentesDeWindows.FechaDeParche("   "));
        Assert.Null(FuentesDeWindows.FechaDeParche("no es una fecha"));
    }

    // ---------- Programas de inicio ----------

    [Theory]
    [InlineData(true, 0, "Amarillo")]                             // En una carpeta temporal, aunque esté firmado.
    [InlineData(true, FirmaDigital.TRUST_E_NOSIGNATURE, "Rojo")]   // En una carpeta temporal y sin firma.
    [InlineData(false, FirmaDigital.TRUST_E_NOSIGNATURE, "Amarillo")]
    [InlineData(false, FirmaDigital.TRUST_E_BAD_DIGEST, "Rojo")]   // Modificado después de firmarlo.
    [InlineData(false, 0, "Verde")]
    [InlineData(false, 5, "SinDatos")]                            // No se ha podido comprobar la firma.
    public void Los_programas_de_inicio_se_juzgan_por_su_carpeta_y_su_firma(bool enTemporal, int firma, string color)
    {
        string programa = CrearApp("Ayudante", enTemporal ? _temporal : _apps, "ayudante.exe");
        _fuentes.Firmas["ayudante.exe"] = firma;

        PuntoSeguridad punto = Punto("Programas de inicio");

        EsDeColor(color, punto);
        string linea = Assert.Single(punto.Detalle, texto => texto.Contains("«Ayudante» (solo tu cuenta)"));
        Assert.EndsWith($"({programa}).", linea);
        Assert.Equal(enTemporal, linea.Contains("está en una carpeta temporal"));
        Assert.Equal(programa, Assert.Single(_fuentes.FirmasComprobadas));
        Assert.Equal("ms-settings:startupapps", punto.Enlace);
    }

    [Fact]
    public void Las_carpetas_temporales_de_Windows_tambien_cuentan()
    {
        CrearApp("Ayudante", _apps, "ayudante.exe");
        _fuentes.Firmas["ayudante.exe"] = FirmaDigital.TRUST_E_NOSIGNATURE;
        _fuentes.EnTemporalDelSistema = ruta => ruta.StartsWith(_apps + @"\", StringComparison.OrdinalIgnoreCase);

        EsDeColor("Rojo", Punto("Programas de inicio"));
    }

    [Fact]
    public void Un_programa_de_inicio_que_ya_no_existe_conviene_revisarlo()
    {
        Windows.PonerValor(Run, "Borrado", $"\"{Path.Combine(_temporal, "borrado.exe")}\" /oculto", RegistryValueKind.String);

        PuntoSeguridad punto = Punto("Programas de inicio");

        EsDeColor("Amarillo", punto);
        Assert.Contains("REVISAR: «Borrado» (solo tu cuenta): el programa al que apunta ya no existe (estaba en una carpeta " +
            "temporal). Si no sabes qué era, puedes desactivarlo.", punto.Detalle);
        Assert.Empty(_fuentes.FirmasComprobadas);
    }

    [Fact]
    public void Los_programas_de_inicio_desactivados_no_se_revisan()
    {
        CrearApp("Apagado", _temporal, "apagado.exe");
        _fuentes.Firmas["apagado.exe"] = FirmaDigital.TRUST_E_NOSIGNATURE;
        Windows.PonerValor(MarcasRun, "Apagado", new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);

        PuntoSeguridad punto = Punto("Programas de inicio");

        EsDeColor("Verde", punto);
        Assert.Contains("1 programa desactivado no se revisa: no se abre al encender.", punto.Detalle);
        Assert.Empty(_fuentes.FirmasComprobadas);
    }

    [Fact]
    public void Si_se_abre_con_una_herramienta_de_Windows_se_revisa_lo_que_abre()
    {
        string biblioteca = Path.Combine(_temporal, "extension.dll");
        File.WriteAllText(biblioteca, "biblioteca de prueba");
        _fuentes.Firmas["extension.dll"] = FirmaDigital.TRUST_E_NOSIGNATURE;
        Windows.PonerValor(Run, "Extension", $"{Path.Combine(Rutas.System32, "rundll32.exe")} \"{biblioteca}\",Iniciar",
            RegistryValueKind.String);

        PuntoSeguridad punto = Punto("Programas de inicio");

        EsDeColor("Rojo", punto);
        Assert.Contains(punto.Detalle, linea => linea.StartsWith("RIESGO: «Extension» (solo tu cuenta)") && linea.EndsWith($"({biblioteca})."));
        Assert.Equal(biblioteca, Assert.Single(_fuentes.FirmasComprobadas)); // La firma de rundll32 no dice nada: es de Windows.
    }

    [Fact]
    public void Si_no_se_sabe_que_abre_una_herramienta_de_Windows_conviene_revisarlo()
    {
        Windows.PonerValor(Run, "Orden", $"{Path.Combine(Rutas.System32, "cmd.exe")} /c echo hola", RegistryValueKind.String);

        PuntoSeguridad punto = Punto("Programas de inicio");

        EsDeColor("Amarillo", punto);
        Assert.Contains(punto.Detalle, linea => linea.Contains("usa «cmd.exe», una herramienta de Windows"));
        Assert.Empty(_fuentes.FirmasComprobadas);
    }

    [Fact]
    public void Tambien_revisa_la_carpeta_Inicio()
    {
        File.WriteAllText(Path.Combine(CarpetaDePrueba("Inicio"), "nota.exe"), "programa de prueba");
        _fuentes.Firmas["nota.exe"] = FirmaDigital.TRUST_E_NOSIGNATURE;

        PuntoSeguridad punto = Punto("Programas de inicio");

        EsDeColor("Amarillo", punto);
        Assert.Contains(punto.Detalle, linea => linea.StartsWith("REVISAR: «nota» (carpeta Inicio, solo tu cuenta): no tiene firma digital"));
    }

    [Theory]
    [InlineData(0, "Verde")]
    [InlineData(FirmaDigital.TRUST_E_NOSIGNATURE, "Amarillo")]
    [InlineData(FirmaDigital.CERT_E_EXPIRED, "Amarillo")]
    [InlineData(FirmaDigital.ARCHIVO_NO_ENCONTRADO, "Amarillo")]
    [InlineData(FirmaDigital.TRUST_E_BAD_DIGEST, "Rojo")]
    [InlineData(FirmaDigital.TRUST_E_EXPLICIT_DISTRUST, "Rojo")]
    [InlineData(FirmaDigital.CERT_E_UNTRUSTEDROOT, "Rojo")]
    [InlineData(5, "SinDatos")] // Otro error, por ejemplo «acceso denegado».
    public void Cada_respuesta_de_la_firma_digital_tiene_su_color(int codigo, string color)
    {
        Assert.Equal(Enum.Parse<Semaforo>(color), FirmaDigital.Calificar(codigo));
        Assert.False(string.IsNullOrWhiteSpace(FirmaDigital.Explicar(codigo)));
    }

    [Fact]
    public void Las_carpetas_temporales_de_Windows_y_de_cualquier_cuenta_se_reconocen()
    {
        var fuentes = new FuentesDeWindows();

        Assert.True(fuentes.EstaEnCarpetaTemporalDelSistema(Path.Combine(Rutas.Windows, "Temp", "programa.exe")));
        Assert.True(fuentes.EstaEnCarpetaTemporalDelSistema(Path.Combine(Rutas.Windows, "SystemTemp", "programa.exe")));
        Assert.True(fuentes.EstaEnCarpetaTemporalDelSistema(@"C:\Users\Otra\AppData\Local\Temp\programa.exe"));
        Assert.False(fuentes.EstaEnCarpetaTemporalDelSistema(Path.Combine(Rutas.System32, "svchost.exe")));
        Assert.False(fuentes.EstaEnCarpetaTemporalDelSistema(@"D:\Programas\Ejemplo\programa.exe"));
    }

    // ---------- Windows Server y Windows Home ----------

    [Fact]
    public void En_Windows_Server_lo_que_no_existe_solo_informa_y_no_lleva_a_ninguna_pagina()
    {
        EnWindowsServer();
        _fuentes.Tpm = new LecturaTpm(ChipTpm.NoHay, NativoSeguridad.TBS_E_TPM_NOT_FOUND);

        InformeSeguridad informe = Auditoria.Revisar();

        Assert.Equal("Windows Server (compilación 26200.7462)", informe.Windows);
        foreach (string titulo in new[] { "Smart App Control", "Protección de administrador" })
        {
            PuntoSeguridad punto = Assert.Single(informe.Puntos, candidato => candidato.Titulo == titulo);
            EsDeColor("Info", punto);
            Assert.Null(punto.Enlace);
            Assert.Null(punto.TextoEnlace);
        }
        EsDeColor("Info", Assert.Single(informe.Puntos, candidato => candidato.Titulo == "Chip de seguridad (TPM)"));
    }

    [Fact]
    public void En_Windows_Home_el_Escritorio_remoto_solo_informa()
    {
        Windows.PonerValor(VersionDeWindows, "EditionID", "Core", RegistryValueKind.String);
        Windows.PonerValor(EscritorioRemoto, "fDenyTSConnections", 0);

        InformeSeguridad informe = Auditoria.Revisar();

        Assert.Equal("Windows 11 Home 25H2 (compilación 26200.7462)", informe.Windows);
        PuntoSeguridad punto = Assert.Single(informe.Puntos, candidato => candidato.Titulo == "Escritorio remoto");
        EsDeColor("Info", punto);
        Assert.Null(punto.Enlace);
    }

    // ---------- Pantalla e informe ----------

    [Fact]
    public void En_pantalla_cada_punto_dice_su_estado_su_consejo_y_donde_se_mira()
    {
        Windows.PonerValor(Uac, "EnableLUA", 0);
        var pantalla = new PantallaApuntada();

        using (Consola.Usar(pantalla)) Auditoria.Mostrar(Auditoria.Revisar());

        Assert.Equal("Titulo|AUDITORÍA DE SEGURIDAD (solo lectura)", pantalla.Llamadas[0]);
        Assert.Equal("Campo|Windows|Windows 11 Pro 25H2 (compilación 26200.7462)|", pantalla.Llamadas[1]);
        Assert.Equal("Campo|Perfil|Escritorio · Uso diario · Sin carpetas compartidas ni NAS (propuesto: se cambia en la " +
            "página «Seguridad» de la ventana)|", pantalla.Llamadas[2]);
        Assert.StartsWith("Campo|Puntuación|", pantalla.Llamadas[3]);
        Assert.Equal(Auditoria.Areas.Where(area => area != "Compatibilidad antitrampas").Select(area => "Seccion|" + area.ToUpperInvariant()),
            pantalla.Llamadas.Where(llamada => llamada.StartsWith("Seccion|", StringComparison.Ordinal)));
        Assert.Contains("Campo|Control de cuentas|[RIESGO] El Control de cuentas (UAC) está desactivado: cualquier programa " +
            "puede cambiar Windows sin pedir permiso.|Red", pantalla.Llamadas);
        Assert.Contains(pantalla.Llamadas, llamada => llamada.StartsWith("Parrafo|6|Consejo: Vuelve a activarlo y reinicia el equipo."));
        Assert.Contains("Parrafo|6|Dónde se mira: Seguridad de Windows > Firewall y protección de red (windowsdefender://network)",
            pantalla.Llamadas);
        Assert.Empty(Windows.Sucesos); // Enseña los enlaces, pero no abre nada.
    }

    [Fact]
    public void El_informe_guardado_no_lleva_la_carpeta_personal_ni_el_nombre_del_equipo_ni_el_de_la_cuenta()
    {
        string perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string programa = Path.Combine(perfil, @"AppData\Local\Temp\rara.exe");
        var informe = new InformeSeguridad(new DateTime(2026, 12, 23, 10, 30, 0), "Windows 11 Pro 25H2 (compilación 26200.7462)",
        [
            new PuntoSeguridad("Programas de inicio", "Programas de inicio", Semaforo.Rojo,
                "Un programa de inicio tiene señales de peligro.",
                [
                    $"RIESGO: «Rara» (solo tu cuenta): está en una carpeta temporal y no tiene firma digital ({programa}).",
                    $"Visto en el equipo {Environment.MachineName} con la cuenta {Environment.UserName}.",
                    @"De otra cuenta: C:\Users\OtraPersona\AppData\Roaming\otra.exe",
                    @"De todas las cuentas: C:\Users\Public\Documents\nota.exe",
                ],
                "Esto solo informa: no se ha cambiado nada.", "ms-settings:startupapps", "Configuración > Aplicaciones > Inicio"),
        ]);

        string texto = informe.ComoTexto();
        string markdown = informe.ComoMarkdown();

        foreach (string exportado in new[] { texto, markdown })
        {
            Assert.DoesNotContain(perfil, exportado, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(@"%USERPROFILE%\AppData\Local\Temp\rara.exe", exportado);
            Assert.DoesNotContain("OtraPersona", exportado);
            Assert.Contains(@"C:\Users\Public\Documents\nota.exe", exportado);
            NoApareceComoPalabra(Environment.MachineName, exportado, RegexOptions.IgnoreCase);
            NoApareceComoPalabra(Environment.UserName, exportado, RegexOptions.None);
        }
        Assert.Contains(@"De otra cuenta: C:\Users\[OTRA CUENTA]\AppData\Roaming\otra.exe", texto);
        Assert.Contains(@"De otra cuenta: C:\Users\\\[OTRA CUENTA\]\AppData\Roaming\otra.exe", markdown);
        Assert.StartsWith("AUDITORÍA DE SEGURIDAD (solo lectura: no cambia nada)", texto);
        Assert.Contains("[RIESGO] Programas de inicio: Un programa de inicio tiene señales de peligro.", texto);
        Assert.Contains("   Dónde se mira: Configuración > Aplicaciones > Inicio (ms-settings:startupapps)", texto);
        Assert.StartsWith("# Auditoría de seguridad", markdown);
        Assert.Contains("### Programas de inicio: RIESGO", markdown);
        Assert.Contains(@"**Dónde se mira:** Configuración \> Aplicaciones \> Inicio (`ms-settings:startupapps`)", markdown);
    }

    [Fact]
    public void El_Markdown_escapa_lo_que_cambiaria_el_formato()
    {
        var informe = new InformeSeguridad(DateTime.Now, "Windows de prueba",
        [
            new PuntoSeguridad("Red", "Puertos abiertos", Semaforo.Amarillo, "Un programa_raro *escucha* en <todas> las redes.",
                [@"Ruta: D:\Programas\Ejemplo\servidor.exe [puerto 8080] | ~ `x`"], null, null, null),
        ]);

        string markdown = informe.ComoMarkdown();

        Assert.Contains(@"Un programa\_raro \*escucha\* en \<todas\> las redes.", markdown);
        Assert.Contains(@"- Ruta: D:\Programas\Ejemplo\servidor.exe \[puerto 8080\] \| \~ \`x\`", markdown);
    }

    [Fact]
    public void Guarda_en_Markdown_o_en_texto_segun_la_extension()
    {
        InformeSeguridad informe = Auditoria.Revisar();
        string carpeta = CarpetaDePrueba("Informes");

        string markdown = Auditoria.Guardar(informe, Path.Combine(carpeta, "seguridad.md"));
        string texto = Auditoria.Guardar(informe, Path.Combine(carpeta, "seguridad.informe"));

        Assert.Equal(Path.Combine(carpeta, "seguridad.md"), markdown);
        Assert.Equal(Path.Combine(carpeta, "seguridad.txt"), texto);
        Assert.Equal(informe.ComoMarkdown(), File.ReadAllText(markdown));
        Assert.Equal(informe.ComoTexto(), File.ReadAllText(texto));
        Assert.Equal("23", Convert.ToHexString(File.ReadAllBytes(markdown), 0, 1)); // Empieza por «#», sin la marca UTF-8...
        Assert.Equal("EFBBBF", Convert.ToHexString(File.ReadAllBytes(texto), 0, 3)); // ...y el .txt con ella, para el Bloc de notas.
        Assert.Empty(Windows.Sucesos);
    }

    // ---------- Ayudantes ----------

    /// <summary>Revisa todo y devuelve ese punto.</summary>
    private static PuntoSeguridad Punto(string titulo) => Assert.Single(Auditoria.Revisar().Puntos, punto => punto.Titulo == titulo);

    private static void EsDeColor(string esperado, PuntoSeguridad punto) =>
        Assert.True(Enum.Parse<Semaforo>(esperado) == punto.Estado,
            $"«{punto.Titulo}» debería salir en {esperado} y sale en {punto.Estado}: {punto.Resumen}");

    /// <summary>
    /// Lo que falta para que todo salga en verde: arranque seguro, Smart App Control, protección de administrador,
    /// protección LSA (pedida y en marcha) y el servicio BITS en marcha (si no, sus trabajos no se miran).
    /// </summary>
    private void PonerTodoEnVerde()
    {
        Windows.PonerValor(ArranqueSeguro, "UEFISecureBootEnabled", 1);
        Windows.PonerValor(Sac, "VerifiedAndReputablePolicyState", 1);
        Windows.PonerValor(Uac, "TypeOfAdminApprovalMode", 2);
        Windows.PonerValor(Lsa, "RunAsPPL", 2);
        _fuentes.Eventos.Add(("System", FuentesSeguridadSimuladas.Evento(12, "Microsoft-Windows-Wininit", DateTime.Now.AddMinutes(-5))));
        Windows.PonerServicio("BITS", new EstadoServicio(TipoInicio.Manual, Retrasado: false, EnMarcha: true));
    }

    private void EnWindowsServer() => Windows.PonerValor(VersionDeWindows, "InstallationType", "Server", RegistryValueKind.String);

    /// <summary>Crea un programa de prueba y lo apunta para que se abra al encender, solo en esta cuenta.</summary>
    /// <returns>La ruta del programa.</returns>
    private string CrearApp(string nombre, string carpeta, string archivo)
    {
        string ruta = Path.Combine(carpeta, archivo);
        File.WriteAllText(ruta, "programa de prueba");
        Windows.PonerValor(Run, nombre, $"\"{ruta}\" --al-encender", RegistryValueKind.String);
        return ruta;
    }

    /// <summary>Como la guarda la página de Windows Update: en hora UTC, «2027-01-01T01:56:52Z».</summary>
    private static string FechaUtc(DateTime fecha) => fecha.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Que no aparezca como palabra suelta. Los nombres de menos de 3 letras no se quitan: podrían ser parte de otras palabras.</summary>
    private static void NoApareceComoPalabra(string nombre, string texto, RegexOptions opciones)
    {
        if (nombre.Length < 3) return;
        Assert.DoesNotMatch(new Regex(@"(?<![\p{L}\p{N}_\-])" + Regex.Escape(nombre) + @"(?![\p{L}\p{N}_\-])", opciones), texto);
    }

    /// <summary>Apunta lo que se enseña, con su tipo y su color, para comparar sin depender del ancho de la consola.</summary>
    private sealed class PantallaApuntada : IPantalla
    {
        public List<string> Llamadas { get; } = [];

        public void Titulo(string texto) => Llamadas.Add("Titulo|" + texto);

        public void Seccion(string texto) => Llamadas.Add("Seccion|" + texto);

        public void Linea(string texto, ConsoleColor? color) => Llamadas.Add("Linea|" + texto);

        public void Parrafo(string texto, int sangria, ConsoleColor? color) => Llamadas.Add($"Parrafo|{sangria}|{texto}");

        public void Escribir(string texto, ConsoleColor? color) => Llamadas.Add("Escribir|" + texto);

        public void Campo(string nombre, string valor, ConsoleColor? color) => Llamadas.Add($"Campo|{nombre}|{valor}|{color}");

        public void Opcion(string tecla, string texto) => Llamadas.Add($"Opcion|{tecla}|{texto}");

        public void Bien(string texto) => Llamadas.Add("Bien|" + texto);

        public void Aviso(string texto) => Llamadas.Add("Aviso|" + texto);

        public void Error(string texto) => Llamadas.Add("Error|" + texto);

        public string? LeerOpcion(string mensaje) => null;

        public bool Confirmar(string pregunta, bool sinNadie) => false;

        public void Pausa()
        {
        }
    }
}

/// <summary>
/// Lo que la auditoría pregunta a Windows fuera del Registro, simulado. Por defecto, un equipo bien protegido: cada prueba
/// cambia solo lo que mira.
/// </summary>
internal sealed partial class FuentesSeguridadSimuladas : IFuentesSeguridad
{
    public const string Firmante = "Editor de prueba";

    /// <summary>Microsoft Defender activo, en tiempo real, al día y con la protección contra alteraciones.</summary>
    public static DatosDefender DefenderSano { get; } = new(
        ModoEjecucion: "Normal", MotorActivo: true, AntivirusActivo: true, TiempoReal: true, ProteccionContraAlteraciones: true,
        DiasDeFirmas: 0, FirmasNuncaActualizadas: false, FirmasCaducadas: false, SmartAppControl: "Off");

    /// <summary>Los métodos que fallan al llamarlos, por su nombre (por ejemplo «LeerDefender»).</summary>
    public HashSet<string> Fallan { get; } = new(StringComparer.Ordinal);

    /// <summary>null: Windows no ha dado los datos de Defender.</summary>
    public DatosDefender? Defender { get; set; } = DefenderSano;

    /// <summary>Lo que sabe Seguridad de Windows; null si no responde (Windows Server).</summary>
    public List<ProteccionInstalada>? Antivirus { get; set; } = [new("Microsoft Defender Antivirus", EstadoProteccion.Activa, true)];

    public List<ProteccionInstalada>? Cortafuegos { get; set; } = [];

    public int? PerfilesActivos { get; set; } = 2;

    public AislamientoDelNucleo Nucleo { get; set; } = new(2, true);

    public int Firmware { get; set; } = NativoSeguridad.FirmwareTypeUefi;

    public LecturaTpm Tpm { get; set; } = new(ChipTpm.Version20, NativoSeguridad.TBS_SUCCESS);

    public CifradoBitLocker Cifrado { get; set; } = CifradoBitLocker.Activado;

    /// <summary>El disco por el que ha preguntado la auditoría.</summary>
    public string? UnidadPreguntada { get; private set; }

    /// <summary>Las características de SMBv1: 2 = desactivada.</summary>
    public Dictionary<string, uint> Smb1 { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SMB1Protocol"] = 2,
        ["SMB1Protocol-Client"] = 2,
        ["SMB1Protocol-Server"] = 2,
        ["SMB1Protocol-Deprecation"] = 2,
    };

    /// <summary>true: no se ha podido preguntar a Windows por SMBv1.</summary>
    public bool SinSmb1 { get; set; }

    /// <summary>Los dos puertos que abre cualquier Windows: el 135 (RPC) y el 445 (compartir archivos).</summary>
    public List<PuertoEnEscucha> Puertos { get; } =
    [
        new(true, IPAddress.Any, 135, 1000) { Proceso = "svchost", Ruta = Path.Combine(Rutas.System32, "svchost.exe") },
        new(true, IPAddress.Any, 445, 4) { Proceso = "System" },
    ];

    public UltimoParche Parche { get; set; } = new(DateTime.Today.AddDays(-10), "KB5000001", "");

    /// <summary>La respuesta de la firma de cada archivo, por su nombre. Los que no están tienen una firma válida.</summary>
    public Dictionary<string, int> Firmas { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Los archivos cuya firma se ha comprobado, en orden.</summary>
    public List<string> FirmasComprobadas { get; } = [];

    public bool AdministradorIntegrado { get; set; }

    /// <summary>Qué rutas están en una carpeta temporal de Windows. Por defecto, ninguna.</summary>
    public Func<string, bool> EnTemporalDelSistema { get; set; } = _ => false;

    public LecturaDefender LeerDefender()
    {
        Fallar(nameof(LeerDefender));
        return Defender is null
            ? new LecturaDefender(null, "Windows no ha dado los datos de Microsoft Defender.")
            : new LecturaDefender(Defender, "");
    }

    public IReadOnlyList<ProteccionInstalada>? LeerProtecciones(TipoProteccion tipo)
    {
        Fallar(nameof(LeerProtecciones));
        return tipo == TipoProteccion.Antivirus ? Antivirus : Cortafuegos;
    }

    public int? LeerPerfilesDeRedActivos()
    {
        Fallar(nameof(LeerPerfilesDeRedActivos));
        return PerfilesActivos;
    }

    public AislamientoDelNucleo LeerAislamientoDelNucleo()
    {
        Fallar(nameof(LeerAislamientoDelNucleo));
        return Nucleo;
    }

    public int LeerTipoDeFirmware()
    {
        Fallar(nameof(LeerTipoDeFirmware));
        return Firmware;
    }

    public LecturaTpm LeerTpm()
    {
        Fallar(nameof(LeerTpm));
        return Tpm;
    }

    public CifradoBitLocker LeerCifrado(string unidad)
    {
        Fallar(nameof(LeerCifrado));
        UnidadPreguntada = unidad;
        return Cifrado;
    }

    public IReadOnlyDictionary<string, uint>? LeerCaracteristicasSmb1()
    {
        Fallar(nameof(LeerCaracteristicasSmb1));
        return SinSmb1 ? null : Smb1;
    }

    public IReadOnlyList<PuertoEnEscucha> LeerPuertos()
    {
        Fallar(nameof(LeerPuertos));
        return Puertos;
    }

    public UltimoParche LeerUltimoParche()
    {
        Fallar(nameof(LeerUltimoParche));
        return Parche;
    }

    public FirmaDeArchivo ComprobarFirma(string ruta)
    {
        Fallar(nameof(ComprobarFirma));
        FirmasComprobadas.Add(ruta);
        int codigo = Firmas.GetValueOrDefault(Path.GetFileName(ruta));
        return new FirmaDeArchivo(codigo, codigo == 0 ? Firmante : "");
    }

    public bool EsAdministradorIntegrado()
    {
        Fallar(nameof(EsAdministradorIntegrado));
        return AdministradorIntegrado;
    }

    public bool EstaEnCarpetaTemporalDelSistema(string rutaCompleta)
    {
        Fallar(nameof(EstaEnCarpetaTemporalDelSistema));
        return EnTemporalDelSistema(rutaCompleta);
    }

    public string RutaLarga(string ruta)
    {
        Fallar(nameof(RutaLarga));
        return ruta;
    }

    private void Fallar(string metodo)
    {
        if (Fallan.Contains(metodo)) throw new InvalidOperationException("Fallo simulado en " + metodo);
    }
}
