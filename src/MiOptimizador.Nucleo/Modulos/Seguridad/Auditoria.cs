using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Auditoría de seguridad: mira cómo está protegido el equipo y lo explica con palabras sencillas. Solo lee: no escribe
/// en el Registro, no toca servicios, no abre páginas y no usa Internet. Las reglas de cada punto están en
/// Auditoria.Proteccion.cs, Auditoria.Dispositivo.cs, Auditoria.Red.cs y Auditoria.Inicio.cs.
/// </summary>
internal static partial class Auditoria
{
    private const string AreaAntivirus = "Antivirus";
    private const string AreaCortafuegos = "Cortafuegos";
    private const string AreaAplicaciones = "SmartScreen y Smart App Control";
    private const string AreaCuentas = "Control de cuentas";
    private const string AreaArranque = "Arranque y disco";
    private const string AreaRed = "Red";
    private const string AreaActualizaciones = "Windows Update";
    private const string AreaInicio = "Programas de inicio";

    /// <summary>Los grupos de puntos, en el orden en que se enseñan.</summary>
    public static IReadOnlyList<string> Areas { get; } =
        [AreaAntivirus, AreaCortafuegos, AreaAplicaciones, AreaCuentas, AreaArranque, AreaRed, AreaActualizaciones, AreaInicio];

    /// <summary>De dónde salen los datos que no están en el Registro. Las pruebas automáticas ponen unas simuladas.</summary>
    public static IFuentesSeguridad Fuentes { get; set; } = new FuentesDeWindows();

    /// <summary>
    /// Revisa todo y devuelve el informe. Nunca lanza: si un punto falla, ese sale «sin datos» y los demás siguen. No
    /// cambia nada. Tarda unos segundos (WMI): en la ventana, llamarlo con Task.Run.
    /// </summary>
    public static InformeSeguridad Revisar()
    {
        DateTime fecha = DateTime.Now;
        DatosWindows windows = LeerWindows();
        var contexto = new Contexto(Fuentes, windows.EsServidor, windows.EsHome);
        List<PuntoSeguridad> puntos =
        [
            Comprobar(AreaAntivirus, "Antivirus", EnlaceAntivirus, TextoAntivirus, () => Antivirus(contexto)),
            Comprobar(AreaCortafuegos, "Cortafuegos", EnlaceRed, TextoRed, () => Cortafuegos(contexto)),
            Comprobar(AreaAplicaciones, "SmartScreen", EnlaceAplicaciones, TextoAplicaciones, SmartScreen),
            Comprobar(AreaAplicaciones, "Smart App Control", EnlaceSac, TextoSac, () => SmartAppControl(contexto)),
            Comprobar(AreaCuentas, "Control de cuentas", null, null, () => ControlDeCuentas(contexto)),
            Comprobar(AreaCuentas, "Protección de administrador", EnlaceCuentas, TextoCuentas,
                () => ProteccionDeAdministrador(contexto)),
            Comprobar(AreaArranque, "Integridad de memoria", EnlaceNucleo, TextoNucleo, () => IntegridadDeMemoria(contexto)),
            Comprobar(AreaArranque, "Arranque seguro", EnlaceDispositivo, TextoDispositivo, () => ArranqueSeguro(contexto)),
            Comprobar(AreaArranque, "Chip de seguridad (TPM)", EnlaceTpm, TextoTpm, () => ChipDeSeguridad(contexto)),
            Comprobar(AreaArranque, "Cifrado del disco", EnlaceCifrado, TextoCifrado, () => CifradoDelDisco(contexto)),
            Comprobar(AreaRed, "SMBv1 (protocolo antiguo)", null, null, () => Smb1(contexto)),
            Comprobar(AreaRed, "Escritorio remoto", EnlaceEscritorioRemoto, TextoEscritorioRemoto, () => EscritorioRemoto(contexto)),
            Comprobar(AreaRed, "Puertos abiertos", EnlaceRed, TextoRed, () => PuertosAbiertos(contexto)),
            Comprobar(AreaActualizaciones, "Actualizaciones", EnlaceUpdate, TextoUpdate, () => Actualizaciones(contexto)),
            Comprobar(AreaInicio, "Programas de inicio", EnlaceInicio, TextoInicio, () => ProgramasDeInicio(contexto)),
        ];
        var informe = new InformeSeguridad(fecha, windows.Texto, puntos);
        Bitacora.Escribir($"Auditoría de seguridad: {informe.Verdes} bien, {informe.Amarillos} a revisar, " +
            $"{informe.Rojos} con riesgo, {informe.SinComprobar} sin poder comprobar.");
        return informe;
    }

    /// <summary>Guarda el informe sin datos personales: en Markdown si el archivo acaba en .md; si no, en texto (.txt).</summary>
    /// <returns>La ruta donde se ha guardado.</returns>
    public static string Guardar(InformeSeguridad informe, string archivo)
    {
        bool markdown = Path.GetExtension(archivo).Equals(".md", StringComparison.OrdinalIgnoreCase);
        string ruta = markdown ? archivo : Path.ChangeExtension(archivo, ".txt");
        // El .txt lleva la marca UTF-8 para que el Bloc de notas enseñe bien los acentos; al Markdown le sobra.
        File.WriteAllText(ruta, markdown ? informe.ComoMarkdown() : informe.ComoTexto(),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: !markdown));
        Bitacora.Escribir("Informe de seguridad guardado en " + ruta);
        return ruta;
    }

    /// <summary>Enseña el informe en la pantalla actual (consola o ventana), con un color para cada estado.</summary>
    public static void Mostrar(InformeSeguridad informe)
    {
        Consola.Titulo("AUDITORÍA DE SEGURIDAD (solo lectura)");
        Consola.Campo("Windows", informe.Windows);
        Consola.Campo("Puntuación", informe.TextoPuntuacion(), informe.Puntuacion switch
        {
            null => ConsoleColor.DarkGray,
            >= 80 => ConsoleColor.Green,
            >= 50 => ConsoleColor.Yellow,
            _ => ConsoleColor.Red,
        });
        Consola.Parrafo("La puntuación cuenta lo que está bien y la mitad de lo que conviene revisar. Lo informativo y lo " +
            "que no se ha podido comprobar no cuenta.", 2, ConsoleColor.DarkGray);
        string? area = null;
        foreach (PuntoSeguridad punto in informe.Puntos)
        {
            if (punto.Area != area)
            {
                area = punto.Area;
                Consola.Seccion(area.ToUpperInvariant());
            }
            Consola.Campo(punto.Titulo, $"[{InformeSeguridad.Etiqueta(punto.Estado)}] {punto.Resumen}", Color(punto.Estado));
            foreach (string linea in punto.Detalle) Consola.Parrafo("· " + linea, 6);
            if (punto.Consejo is string consejo) Consola.Parrafo("Consejo: " + consejo, 6, ConsoleColor.Gray);
            if (punto.Enlace is string enlace)
                Consola.Parrafo($"Dónde se mira: {punto.TextoEnlace ?? enlace} ({enlace})", 6, ConsoleColor.DarkGray);
        }
        Consola.Linea();
        Consola.Parrafo("Esta auditoría solo mira: no ha cambiado nada en tu equipo. Para guardarla en un archivo, usa la " +
            "página «Seguridad» de la ventana (MiOptimizadorWin11.exe).", 2, ConsoleColor.DarkGray);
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
    }

    /// <summary>Lo que comparten los puntos. Defender se lee una sola vez, aunque lo usen dos puntos.</summary>
    private sealed class Contexto
    {
        private readonly Lazy<LecturaDefender> _defender;

        public Contexto(IFuentesSeguridad fuentes, bool esServidor, bool esHome)
        {
            Fuentes = fuentes;
            EsServidor = esServidor;
            EsHome = esHome;
            _defender = new Lazy<LecturaDefender>(fuentes.LeerDefender);
        }

        public IFuentesSeguridad Fuentes { get; }

        public bool EsServidor { get; }

        public bool EsHome { get; }

        /// <summary>Si al leerlo hubo un error, se repite en cada punto que lo use (y cada uno lo aísla).</summary>
        public LecturaDefender Defender => _defender.Value;
    }

    /// <summary>Hace un punto aislado de los demás: si algo falla, sale «sin datos» con el motivo.</summary>
    private static PuntoSeguridad Comprobar(string area, string titulo, string? enlace, string? textoEnlace,
        Func<Veredicto> revisar)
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
        return veredicto.SinEnlace
            ? new PuntoSeguridad(area, titulo, veredicto.Estado, veredicto.Resumen, veredicto.Detalle, veredicto.Consejo, null, null)
            : new PuntoSeguridad(area, titulo, veredicto.Estado, veredicto.Resumen, veredicto.Detalle, veredicto.Consejo,
                veredicto.Enlace ?? enlace, veredicto.TextoEnlace ?? textoEnlace);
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

    // ---------- Lecturas del Registro y de los servicios (a través de Plataforma, para poder simularlas) ----------
    // Si Windows no deja leer algo, el error sube y ese punto sale «sin datos»: mejor eso que dar por buena una suposición.

    private static object? Valor(bool deUsuario, string ruta, string nombre) =>
        Plataforma.Registro.Leer(deUsuario, ruta, nombre)?.Dato;

    /// <returns>El número, o null si no existe o no es un DWORD (entonces Windows tampoco lo tiene en cuenta).</returns>
    private static int? Dword(string ruta, string nombre) => Valor(false, ruta, nombre) is int numero ? numero : null;

    private static string? Texto(string ruta, string nombre) => Valor(false, ruta, nombre) as string;

    private static bool ExisteClave(string ruta) => Plataforma.Registro.ExisteClave(false, ruta);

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

    private sealed record DatosWindows(string Texto, bool EsServidor, bool EsHome);

    /// <summary>Del Registro, como Equipo.Analizar, pero sin PowerShell y a través de Plataforma.</summary>
    private static DatosWindows LeerWindows()
    {
        const string Version = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        const string SinVersion = "Windows (no se ha podido leer la versión)";
        try
        {
            bool servidor = (Texto(Version, "InstallationType") ?? "").StartsWith("Server", StringComparison.OrdinalIgnoreCase);
            string edicion = NombreEdicion(Texto(Version, "EditionID") ?? "");
            _ = int.TryParse(Texto(Version, "CurrentBuildNumber"), NumberStyles.Integer, CultureInfo.InvariantCulture,
                out int compilacion);
            int revision = Dword(Version, "UBR") ?? 0;
            string version = Texto(Version, "DisplayVersion") ?? "";
            bool esHome = edicion.StartsWith("Home", StringComparison.Ordinal);
            if (compilacion == 0) return new DatosWindows(SinVersion, servidor, esHome);
            string numero = $"(compilación {compilacion}.{revision})";
            if (servidor) return new DatosWindows($"Windows Server {numero}", true, false);
            string[] partes = [compilacion >= 22000 ? "Windows 11" : "Windows anterior al 11", edicion, version, numero];
            return new DatosWindows(string.Join(' ', partes.Where(parte => parte.Length > 0)), false, esHome);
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
