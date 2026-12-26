using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Auditoría de seguridad: mira cómo está protegido el equipo y lo explica con palabras sencillas. Solo lee: no escribe
/// en el Registro, no toca servicios, tareas, el cortafuegos ni Defender, no abre páginas y no usa Internet. Las reglas
/// de cada punto están en los demás archivos Auditoria.*.cs. Las tres preguntas del perfil (<see cref="PerfilEquipo"/>)
/// solo cambian cuánto pesa cada aviso y qué se mira primero.
/// </summary>
internal static partial class Auditoria
{
    private const string AreaAntivirus = "Antivirus";
    private const string AreaCortafuegos = "Cortafuegos";
    private const string AreaAplicaciones = "SmartScreen y Smart App Control";
    private const string AreaCuentas = "Control de cuentas";
    private const string AreaNucleoYCredenciales = "Núcleo y credenciales";
    private const string AreaArranque = "Arranque y disco";
    private const string AreaAntitrampas = "Compatibilidad antitrampas";
    private const string AreaRed = "Red";
    private const string AreaNombres = "Nombres y DNS";
    private const string AreaActualizaciones = "Windows Update";
    private const string AreaInicio = "Programas de inicio";
    private const string AreaRastros = "Rastros sospechosos";

    /// <summary>
    /// Los grupos de puntos, en el orden en que se enseñan. «Compatibilidad antitrampas» solo sale con el uso «Gaming».
    /// </summary>
    public static IReadOnlyList<string> Areas { get; } =
    [
        AreaAntivirus, AreaCortafuegos, AreaAplicaciones, AreaCuentas, AreaNucleoYCredenciales, AreaArranque, AreaAntitrampas,
        AreaRed, AreaNombres, AreaActualizaciones, AreaInicio, AreaRastros,
    ];

    /// <summary>De dónde salen los datos que no están en el Registro. Las pruebas automáticas ponen unas simuladas.</summary>
    public static IFuentesSeguridad Fuentes { get; set; } = new FuentesDeWindows();

    /// <summary>
    /// Revisa con el perfil que contestó la persona o, si no lo ha contestado, con el que propone el programa. Nunca lanza:
    /// si un punto falla, ese sale «sin datos» y los demás siguen. No cambia nada. Tarda unos segundos (WMI, eventos):
    /// en la ventana, llamarlo con Task.Run.
    /// </summary>
    public static InformeSeguridad Revisar() => Revisar(PerfilGuardado() ?? PerfilPropuesto());

    /// <summary>Como <see cref="Revisar()"/>, con un perfil concreto (el que acaba de elegir la persona, por ejemplo).</summary>
    public static InformeSeguridad Revisar(PerfilEquipo perfil)
    {
        DateTime fecha = DateTime.Now;
        DatosWindows windows = LeerWindows();
        var contexto = new Contexto(Fuentes, windows, perfil);
        var puntos = new List<PuntoSeguridad>();
        void Punto(string area, string titulo, string? enlace, string? textoEnlace, Func<Veredicto> revisar) =>
            puntos.Add(Comprobar(area, titulo, enlace, textoEnlace, revisar));

        Punto(AreaAntivirus, "Antivirus", EnlaceAntivirus, TextoAntivirus, () => Antivirus(contexto));
        Punto(AreaAntivirus, TituloExclusiones, EnlaceAjustesAntivirus, TextoExclusiones, () => ExclusionesDelAntivirus(contexto));
        Punto(AreaAntivirus, "Protección en la nube", EnlaceAjustesAntivirus, TextoAjustesAntivirus,
            () => ProteccionEnLaNube(contexto));
        Punto(AreaAntivirus, "Aplicaciones no deseadas (PUA)", EnlaceAplicaciones, TextoReputacion,
            () => AplicacionesNoDeseadas(contexto));
        Punto(AreaAntivirus, "Acceso controlado a carpetas", EnlaceAntivirus, TextoRansomware, () => AccesoControlado(contexto));
        Punto(AreaAntivirus, "Reglas ASR", null, null, () => ReglasAsr(contexto));

        Punto(AreaCortafuegos, "Cortafuegos", EnlaceRed, TextoRed, () => Cortafuegos(contexto));

        Punto(AreaAplicaciones, "SmartScreen", EnlaceAplicaciones, TextoAplicaciones, SmartScreen);
        Punto(AreaAplicaciones, "Smart App Control", EnlaceSac, TextoSac, () => SmartAppControl(contexto));

        Punto(AreaCuentas, "Control de cuentas", null, null, () => ControlDeCuentas(contexto));
        Punto(AreaCuentas, "Protección de administrador", EnlaceCuentas, TextoCuentas, () => ProteccionDeAdministrador(contexto));
        Punto(AreaCuentas, "Administradores del equipo", EnlaceOtrosUsuarios, TextoOtrosUsuarios,
            () => AdministradoresDelEquipo(contexto));
        Punto(AreaCuentas, "Cuenta de invitado", null, null, () => CuentaDeInvitado(contexto));
        Punto(AreaCuentas, "Inicio de sesión automático", EnlaceInicioDeSesion, TextoInicioDeSesion,
            () => InicioDeSesionAutomatico(contexto));

        Punto(AreaNucleoYCredenciales, "Protección LSA", EnlaceNucleo, TextoNucleo, () => ProteccionLsa(contexto));
        Punto(AreaNucleoYCredenciales, "Credential Guard", null, null, () => CredentialGuard(contexto));
        Punto(AreaNucleoYCredenciales, "Controladores vulnerables", EnlaceNucleo, TextoNucleo,
            () => ControladoresVulnerables(contexto));
        Punto(AreaNucleoYCredenciales, TituloDma, null, null, () => ProteccionDma(contexto));
        Punto(AreaNucleoYCredenciales, "NTLMv1 (contraseñas antiguas en red)", null, null, Ntlm);

        Punto(AreaArranque, "Integridad de memoria", EnlaceNucleo, TextoNucleo, () => IntegridadDeMemoria(contexto));
        Punto(AreaArranque, "Arranque seguro", EnlaceDispositivo, TextoDispositivo, () => ArranqueSeguro(contexto));
        Punto(AreaArranque, "Chip de seguridad (TPM)", EnlaceTpm, TextoTpm, () => ChipDeSeguridad(contexto));
        Punto(AreaArranque, "Cifrado del disco", EnlaceCifrado, TextoCifrado, () => CifradoDelDisco(contexto));
        Punto(AreaArranque, "Disco del sistema (GPT y UEFI)", null, null, () => DiscoDelSistema(contexto));

        if (perfil.EsGaming)
        {
            Punto(AreaAntitrampas, TituloAntitrampas, EnlaceDispositivo, TextoDispositivo,
                () => RequisitosDeLosAntitrampas(contexto));
        }

        Punto(AreaRed, "SMBv1 (protocolo antiguo)", null, null, () => Smb1(contexto));
        Punto(AreaRed, "Firma SMB", null, null, () => FirmaSmb(contexto));
        Punto(AreaRed, "Escritorio remoto", EnlaceEscritorioRemoto, TextoEscritorioRemoto, () => EscritorioRemoto(contexto));
        Punto(AreaRed, "Acceso remoto", null, null, AccesoRemoto);
        puntos.Add(Comprobar(AreaRed, "Puertos abiertos", EnlaceRed, TextoRed, () => PuertosAbiertos(contexto), lista: true));
        Punto(AreaRed, "Cifrado de las conexiones (TLS)", null, null, CifradoTls);

        Punto(AreaNombres, TituloNombresEnLaRed, null, null, () => NombresEnLaRedLocal(contexto));
        Punto(AreaNombres, "Archivo hosts", null, null, () => ArchivoHosts(contexto));
        Punto(AreaNombres, "Servidores DNS", EnlaceRedEInternet, TextoRedEInternet, () => ServidoresDns(contexto));

        Punto(AreaActualizaciones, "Actualizaciones", EnlaceUpdate, TextoUpdate, () => Actualizaciones(contexto));

        puntos.Add(Comprobar(AreaInicio, "Programas de inicio", EnlaceInicio, TextoInicio, () => ProgramasDeInicio(contexto),
            lista: true));
        Punto(AreaInicio, "Tareas programadas", null, null, () => TareasProgramadas(contexto));

        Punto(AreaRastros, "Suscripciones de WMI", null, null, () => SuscripcionesWmi(contexto));
        Punto(AreaRastros, "Programas desviados (IFEO)", null, null, ProgramasDesviados);
        Punto(AreaRastros, "Servicios con la ruta sin comillas", null, null, ServiciosSinComillas);
        Punto(AreaRastros, "Trabajos de BITS", null, null, () => TrabajosBits(contexto));
        Punto(AreaRastros, "Registros de eventos borrados", null, null, () => RegistrosBorrados(contexto));
        Punto(AreaRastros, "Cambios en Microsoft Defender", EnlaceAntivirus, TextoAntivirus, () => CambiosEnDefender(contexto));
        Punto(AreaRastros, "Cortafuegos apagado", EnlaceRed, TextoRed, () => CortafuegosApagado(contexto));

        var informe = new InformeSeguridad(fecha, windows.Texto, puntos)
        {
            Perfil = perfil,
            Prioridades = Prioridades(perfil),
            Privados = new Dictionary<string, string>(contexto.Privados, StringComparer.OrdinalIgnoreCase),
        };
        Bitacora.Escribir($"Auditoría de seguridad ({perfil.Describir()}): {informe.Verdes} bien, {informe.Amarillos} a revisar, " +
            $"{informe.Rojos} con riesgo, {informe.SinComprobar} sin poder comprobar.");
        return informe;
    }

    // ---------- El perfil (las tres preguntas) ----------

    /// <summary>El perfil que contestó la persona (preferencias.json), o null si no lo ha contestado o lo guardado no vale.</summary>
    public static PerfilEquipo? PerfilGuardado()
    {
        DatosPreferencias datos = Preferencias.Leer();
        if (!Enum.TryParse(datos.TipoDeEquipo, ignoreCase: true, out TipoDeEquipo tipo) || !Enum.IsDefined(tipo)) return null;
        if (!Enum.TryParse(datos.Uso, ignoreCase: true, out UsoDelEquipo uso) || !Enum.IsDefined(uso)) return null;
        if (datos.RedLocal is not bool redLocal) return null;
        return new PerfilEquipo(tipo, uso, redLocal) { Elegido = true };
    }

    /// <summary>Lo que se propone sin preguntar: portátil si hay batería, uso diario y sin red local.</summary>
    public static PerfilEquipo PerfilPropuesto()
    {
        bool bateria;
        try
        {
            bateria = Fuentes.TieneBateria();
        }
        catch (Exception e)
        {
            Bitacora.Escribir($"Auditoría de seguridad: no se ha podido saber si hay batería: {e.GetType().Name}: {e.Message}");
            bateria = false;
        }
        return PerfilEquipo.Propuesto(bateria);
    }

    /// <summary>Guarda las tres respuestas en preferencias.json. No cambia nada de Windows ni toca el respaldo.</summary>
    /// <returns>null si se ha guardado; si no, el motivo.</returns>
    public static string? GuardarPerfil(PerfilEquipo perfil) => Preferencias.Cambiar(datos =>
    {
        datos.TipoDeEquipo = perfil.Tipo.ToString();
        datos.Uso = perfil.Uso.ToString();
        datos.RedLocal = perfil.RedLocal;
    });

    /// <summary>Lo primero que conviene mirar con este perfil: títulos de puntos, de más a menos importante.</summary>
    private static List<string> Prioridades(PerfilEquipo perfil)
    {
        var titulos = new List<string>();
        if (perfil.EsPortatil) titulos.AddRange(["Cifrado del disco", TituloDma, "Cortafuegos", TituloNombresEnLaRed]);
        if (perfil.EsGaming) titulos.AddRange([TituloAntitrampas, "Arranque seguro", "Chip de seguridad (TPM)"]);
        if (perfil.RedLocal) titulos.AddRange(["Firma SMB", "SMBv1 (protocolo antiguo)"]);
        titulos.AddRange(["Antivirus", "Actualizaciones"]);
        return titulos.Distinct().ToList();
    }

    // ---------- Guardar y enseñar ----------

    /// <summary>Guarda el informe: en Markdown si el archivo acaba en .md; si no, en texto (.txt).</summary>
    /// <param name="anonimo">
    /// true (lo normal): sin el nombre del equipo ni el de las cuentas, para poder compartirlo. false: con ellos.
    /// </param>
    /// <returns>La ruta donde se ha guardado.</returns>
    public static string Guardar(InformeSeguridad informe, string archivo, bool anonimo = true)
    {
        bool markdown = Path.GetExtension(archivo).Equals(".md", StringComparison.OrdinalIgnoreCase);
        string ruta = markdown ? archivo : Path.ChangeExtension(archivo, ".txt");
        // El .txt lleva la marca UTF-8 para que el Bloc de notas enseñe bien los acentos; al Markdown le sobra.
        File.WriteAllText(ruta, markdown ? informe.ComoMarkdown(anonimo) : informe.ComoTexto(anonimo),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: !markdown));
        Bitacora.Escribir("Informe de seguridad guardado en " + ruta + (anonimo ? " (sin nombres)." : " (con nombres)."));
        return ruta;
    }

    /// <summary>Enseña el informe en la pantalla actual (consola o ventana), con un color para cada estado.</summary>
    /// <param name="anonimo">true: sin el nombre del equipo ni el de las cuentas, como en el informe para compartir.</param>
    public static void Mostrar(InformeSeguridad informe, bool anonimo = false)
    {
        string Limpio(string texto) => anonimo ? informe.QuitarNombres(texto) : texto;
        Consola.Titulo("AUDITORÍA DE SEGURIDAD (solo lectura)");
        Consola.Campo("Windows", Limpio(informe.Windows));
        if (informe.Perfil is PerfilEquipo perfil)
        {
            Consola.Campo("Perfil", perfil.Describir() + (perfil.Elegido
                ? ""
                : " (propuesto: se cambia en la página «Seguridad» de la ventana)"));
        }
        Consola.Campo("Puntuación", informe.TextoPuntuacion(), informe.Puntuacion switch
        {
            null => ConsoleColor.DarkGray,
            >= 80 => ConsoleColor.Green,
            >= 50 => ConsoleColor.Yellow,
            _ => ConsoleColor.Red,
        });
        Consola.Parrafo("La puntuación cuenta lo que está bien y la mitad de lo que conviene revisar. Lo informativo y lo " +
            "que no se ha podido comprobar no cuenta.", 2, ConsoleColor.DarkGray);
        if (informe.TextoPrioridades() is string prioridades) Consola.Parrafo(prioridades, 2, ConsoleColor.Gray);
        string? area = null;
        foreach (PuntoSeguridad punto in informe.Puntos)
        {
            if (punto.Area != area)
            {
                area = punto.Area;
                Consola.Seccion(area.ToUpperInvariant());
            }
            Consola.Campo(punto.Titulo, $"[{InformeSeguridad.Etiqueta(punto.Estado)}] {Limpio(punto.Resumen)}", Color(punto.Estado));
            foreach (string linea in punto.Detalle) Consola.Parrafo("· " + Limpio(linea), 6);
            if (punto.Consejo is string consejo) Consola.Parrafo("Consejo: " + Limpio(consejo), 6, ConsoleColor.Gray);
            if (punto.Enlace is string enlace)
                Consola.Parrafo($"Dónde se mira: {punto.TextoEnlace ?? enlace} ({enlace})", 6, ConsoleColor.DarkGray);
        }
        Consola.Linea();
        Consola.Parrafo("Esta auditoría solo mira: no ha cambiado nada en tu equipo. Para guardarla en un archivo, usa la " +
            "página «Seguridad» de la ventana (MiOptimizadorWin11.exe) o «MiOptimizadorWin11-CLI.exe --auditar --guardar " +
            "informe.md» (con --anonimo, sin el nombre del equipo ni el de tu cuenta).", 2, ConsoleColor.DarkGray);
    }

    private static ConsoleColor Color(Semaforo estado) => estado switch
    {
        Semaforo.Verde => ConsoleColor.Green,
        Semaforo.Amarillo => ConsoleColor.Yellow,
        Semaforo.Rojo => ConsoleColor.Red,
        Semaforo.Info => ConsoleColor.Cyan,
        _ => ConsoleColor.DarkGray,
    };

    // ---------- Cómo se hace cada punto ----------

    /// <summary>Lo que se averigua de un punto antes de ponerle título y área.</summary>
    /// <param name="Consejo">Qué hacer, o null si no hace falta nada.</param>
    private sealed record Veredicto(Semaforo Estado, string Resumen, IReadOnlyList<string> Detalle, string? Consejo = null)
    {
        /// <summary>Otra página de Windows, más concreta que la del punto.</summary>
        public string? Enlace { get; init; }

        public string? TextoEnlace { get; init; }

        /// <summary>true si en este equipo no hay ninguna página que abrir (por ejemplo, en Windows Server).</summary>
        public bool SinEnlace { get; init; }

        /// <summary>true si el detalle es una lista de cosas encontradas, cada una con su color delante («RIESGO: …»).</summary>
        public bool EsLista { get; init; }
    }

    /// <summary>
    /// Lo que comparten los puntos. Lo que usan varios (Defender, Device Guard, el TPM…) se lee una sola vez; si al leerlo
    /// hubo un error, se repite en cada punto que lo use (y cada uno lo aísla).
    /// </summary>
    private sealed class Contexto
    {
        private readonly Lazy<LecturaDefender> _defender;
        private readonly Lazy<LecturaPreferenciasDefender> _preferenciasDefender;
        private readonly Lazy<DatosDeviceGuard?> _deviceGuard;
        private readonly Lazy<AislamientoDelNucleo> _aislamiento;
        private readonly Lazy<int> _firmware;
        private readonly Lazy<LecturaTpm> _tpm;
        private readonly Lazy<EstiloDeParticion> _estilo;
        private readonly Lazy<bool?> _dma;
        private readonly Lazy<IReadOnlyList<CuentaLocal>?> _cuentas;

        public Contexto(IFuentesSeguridad fuentes, DatosWindows windows, PerfilEquipo perfil)
        {
            Fuentes = fuentes;
            Windows = windows;
            Perfil = perfil;
            _defender = new Lazy<LecturaDefender>(fuentes.LeerDefender);
            _preferenciasDefender = new Lazy<LecturaPreferenciasDefender>(fuentes.LeerPreferenciasDefender);
            _deviceGuard = new Lazy<DatosDeviceGuard?>(fuentes.LeerDeviceGuard);
            _aislamiento = new Lazy<AislamientoDelNucleo>(fuentes.LeerAislamientoDelNucleo);
            _firmware = new Lazy<int>(fuentes.LeerTipoDeFirmware);
            _tpm = new Lazy<LecturaTpm>(fuentes.LeerTpm);
            _estilo = new Lazy<EstiloDeParticion>(() => fuentes.LeerEstiloDeParticion(Rutas.DiscoWindows + ":"));
            _dma = new Lazy<bool?>(fuentes.LeerProteccionDma);
            _cuentas = new Lazy<IReadOnlyList<CuentaLocal>?>(fuentes.LeerCuentasLocales);
        }

        public IFuentesSeguridad Fuentes { get; }

        public DatosWindows Windows { get; }

        public PerfilEquipo Perfil { get; }

        public bool EsServidor => Windows.EsServidor;

        public bool EsHome => Windows.EsHome;

        public LecturaDefender Defender => _defender.Value;

        public LecturaPreferenciasDefender PreferenciasDefender => _preferenciasDefender.Value;

        public DatosDeviceGuard? DeviceGuard => _deviceGuard.Value;

        public AislamientoDelNucleo Aislamiento => _aislamiento.Value;

        public int Firmware => _firmware.Value;

        public LecturaTpm Tpm => _tpm.Value;

        public EstiloDeParticion EstiloDelDisco => _estilo.Value;

        public bool? Dma => _dma.Value;

        public IReadOnlyList<CuentaLocal>? Cuentas => _cuentas.Value;

        /// <summary>
        /// Nombres vistos al revisar que no deben salir en un informe para compartir (otras cuentas, dominios), con la
        /// marca que los sustituye.
        /// </summary>
        public Dictionary<string, string> Privados { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Hace un punto aislado de los demás: si algo falla, sale «sin datos» con el motivo.</summary>
    /// <param name="lista">true si el detalle es una lista con un color en cada línea.</param>
    private static PuntoSeguridad Comprobar(string area, string titulo, string? enlace, string? textoEnlace,
        Func<Veredicto> revisar, bool lista = false)
    {
        Veredicto veredicto;
        try
        {
            veredicto = revisar();
        }
        catch (Exception e)
        {
            Bitacora.Escribir($"Auditoría de seguridad, «{titulo}»: {e.GetType().Name}: {e.Message}");
            veredicto = new Veredicto(Semaforo.SinDatos, "No se ha podido comprobar.", [Motivo(e)]);
        }
        PuntoSeguridad punto = veredicto.SinEnlace
            ? new PuntoSeguridad(area, titulo, veredicto.Estado, veredicto.Resumen, veredicto.Detalle, veredicto.Consejo, null, null)
            : new PuntoSeguridad(area, titulo, veredicto.Estado, veredicto.Resumen, veredicto.Detalle, veredicto.Consejo,
                veredicto.Enlace ?? enlace, veredicto.TextoEnlace ?? textoEnlace);
        return punto with { EsLista = lista || veredicto.EsLista };
    }

    /// <summary>El motivo de un error, en una frase corta y sin tecnicismos.</summary>
    private static string Motivo(Exception e) => e switch
    {
        UnauthorizedAccessException or System.Security.SecurityException => "Windows no deja leer este dato.",
        TimeoutException => "Windows ha tardado demasiado en responder.",
        DllNotFoundException or EntryPointNotFoundException => "Este Windows no tiene la función que hace falta para leerlo.",
        COMException com => $"Windows ha respondido con el error 0x{com.HResult:X8}.",
        Win32Exception win32 => $"Windows ha respondido con el error {win32.NativeErrorCode}.",
        IOException => "No se ha podido leer un dato de Windows.",
        _ => $"Error inesperado al comprobarlo ({e.GetType().Name}).",
    };

    /// <summary>Una línea de una lista, con su color delante: «RIESGO: …», «REVISAR: …», «BIEN: …».</summary>
    private static string Linea(Semaforo estado, string texto) => InformeSeguridad.Etiqueta(estado) + ": " + texto;

    /// <summary>
    /// El color de un punto hecho de varias partes: el peor. Lo informativo gana a lo que está bien (no todo está bien,
    /// pero no es un problema) y lo que no se ha podido leer solo gana a lo que está bien.
    /// </summary>
    private static Semaforo Peor(IEnumerable<Semaforo> estados) =>
        estados.DefaultIfEmpty(Semaforo.Verde).MaxBy(estado => estado switch
        {
            Semaforo.Rojo => 4,
            Semaforo.Amarillo => 3,
            Semaforo.Info => 2,
            Semaforo.SinDatos => 1,
            _ => 0,
        });

    /// <summary>«1 cuenta», «3 cuentas».</summary>
    private static string Cuantos(int numero, string uno, string varios) => numero == 1 ? $"1 {uno}" : $"{numero} {varios}";

    // ---------- Lecturas del Registro y de los servicios (a través de Plataforma, para poder simularlas) ----------
    // Si Windows no deja leer algo, el error sube y ese punto sale «sin datos»: mejor eso que dar por buena una suposición.

    private static object? Valor(bool deUsuario, string ruta, string nombre) =>
        Plataforma.Registro.Leer(deUsuario, ruta, nombre)?.Dato;

    /// <returns>El número, o null si no existe o no es un DWORD (entonces Windows tampoco lo tiene en cuenta).</returns>
    private static int? Dword(string ruta, string nombre) => Valor(false, ruta, nombre) is int numero ? numero : null;

    private static string? Texto(string ruta, string nombre) => Valor(false, ruta, nombre) as string;

    private static bool ExisteClave(string ruta) => Plataforma.Registro.ExisteClave(false, ruta);

    /// <returns>Los nombres de los valores de una clave de HKLM ([] si no existe), o null si Windows no deja leerla.</returns>
    private static IReadOnlyList<string>? NombresDeValores(string ruta, List<string> problemas)
    {
        try
        {
            if (!Plataforma.Registro.ExisteClave(false, ruta)) return [];
            return Plataforma.Registro.Nombres(false, ruta).Where(nombre => nombre.Length > 0).ToList();
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            problemas.Add($"No se ha podido leer HKLM\\{ruta}: {Motivo(e)}");
            return null;
        }
    }

    /// <returns>Leido = false si Windows no ha dejado preguntar; Estado = null si el servicio no existe.</returns>
    private static (bool Leido, EstadoServicio? Estado) Servicio(string nombre)
    {
        try
        {
            return (true, Plataforma.Servicios.Leer(nombre));
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or UnauthorizedAccessException
                                      or System.Security.SecurityException or IOException)
        {
            return (false, null);
        }
    }

    // ---------- Qué Windows es ----------

    private sealed record DatosWindows(string Texto, bool EsServidor, bool EsHome)
    {
        /// <summary>El número de compilación (26100 es la 24H2); 0 si no se ha podido leer.</summary>
        public int Compilacion { get; init; }

        /// <summary>EditionID tal cual: «Core», «Professional», «Enterprise», «Education»…</summary>
        public string EdicionId { get; init; } = "";
    }

    /// <summary>Del Registro, como Equipo.Analizar, pero sin PowerShell y a través de Plataforma.</summary>
    private static DatosWindows LeerWindows()
    {
        const string Version = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        const string SinVersion = "Windows (no se ha podido leer la versión)";
        try
        {
            bool servidor = (Texto(Version, "InstallationType") ?? "").StartsWith("Server", StringComparison.OrdinalIgnoreCase);
            string idEdicion = Texto(Version, "EditionID") ?? "";
            string edicion = NombreEdicion(idEdicion);
            _ = int.TryParse(Texto(Version, "CurrentBuildNumber"), NumberStyles.Integer, CultureInfo.InvariantCulture,
                out int compilacion);
            int revision = Dword(Version, "UBR") ?? 0;
            string version = Texto(Version, "DisplayVersion") ?? "";
            bool esHome = edicion.StartsWith("Home", StringComparison.Ordinal);
            if (compilacion == 0) return new DatosWindows(SinVersion, servidor, esHome) { EdicionId = idEdicion };
            string numero = $"(compilación {compilacion}.{revision})";
            if (servidor)
                return new DatosWindows($"Windows Server {numero}", true, false) { Compilacion = compilacion, EdicionId = idEdicion };
            string[] partes = [compilacion >= 22000 ? "Windows 11" : "Windows anterior al 11", edicion, version, numero];
            return new DatosWindows(string.Join(' ', partes.Where(parte => parte.Length > 0)), false, esHome)
            {
                Compilacion = compilacion,
                EdicionId = idEdicion,
            };
        }
        catch (Exception e)
        {
            // Revisar no lanza nunca: sin la versión, los puntos se revisan igual.
            Bitacora.Escribir($"Auditoría de seguridad: no se ha podido leer la versión de Windows: {e.GetType().Name}: {e.Message}");
            return new DatosWindows(SinVersion, false, false);
        }
    }

    /// <summary>Los mismos nombres que enseña el resto del programa.</summary>
    private static string NombreEdicion(string edicion) => edicion switch
    {
        "Core" or "CoreN" => "Home",
        "CoreSingleLanguage" => "Home Single Language",
        "CoreCountrySpecific" => "Home China",
        "Professional" or "ProfessionalN" => "Pro",
        "ProfessionalWorkstation" => "Pro for Workstations",
        _ => edicion,
    };
}
