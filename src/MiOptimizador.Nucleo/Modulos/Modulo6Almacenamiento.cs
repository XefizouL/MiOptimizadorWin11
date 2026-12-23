using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Módulo 6: disco y limpieza segura.</summary>
internal static class Modulo6Almacenamiento
{
    private const string Sensor = @"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy";

    /// <summary>
    /// Los dos ajustes se deshacen juntos: si solo se quitaran los límites, el Sensor seguiría encendido y vaciaría la
    /// papelera y OneDrive.
    /// </summary>
    private const string SensorCompleto = "Sensor de almacenamiento, encendido solo para los temporales";

    private const string LimiteDeOneDrive = "ConfigStorageSenseCloudContentDehydrationThreshold";

    /// <summary>
    /// El límite de OneDrive es de todo el equipo y el Sensor es de cada cuenta: si otra lo encendió con este programa, al
    /// quitar el límite su Sensor empezaría a vaciar OneDrive.
    /// </summary>
    public static bool LoNecesitaOtraCuenta(EntradaRespaldo entrada, Respaldo respaldo) =>
        entrada.Id.EndsWith("|" + LimiteDeOneDrive, StringComparison.OrdinalIgnoreCase)
        && respaldo.Entradas.Any(otra => otra.Id.EndsWith(Sensor + "|01", StringComparison.OrdinalIgnoreCase)
            && otra.Aplicado != false
            && otra.UsuarioSid != Sesion.Actual.Sid
            && Sesion.Existe(otra.UsuarioSid));

    public static List<Ajuste> Ajustes() =>
    [
        new Ajuste
        {
            Modulo = 6,
            Titulo = "No anotar cuándo se abrió cada archivo",
            Explicacion = "Ahorra escrituras en el disco. Algún programa antiguo de copias de seguridad podría usar ese dato.",
            Ganas = "Ahorra escrituras en el disco.",
            Pierdes = "Algún programa antiguo de copias de seguridad podría usar ese dato.",
            Fuente = "Página de Microsoft «fsutil behavior» (opción disablelastaccess).",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Cambios = [new CambioUltimoAcceso()],
        },
        new Ajuste
        {
            Modulo = 6,
            Titulo = "Que el Sensor de almacenamiento solo toque los temporales",
            Grupo = SensorCompleto,
            Explicacion = "De fábrica, el Sensor también vacía la papelera y deja solo en Internet los archivos de OneDrive que no abras en 30 días. Con esto no toca ni la papelera, ni Descargas, ni OneDrive.",
            Ganas = "El Sensor no toca ni la papelera, ni Descargas, ni OneDrive.",
            Pierdes = "Nada: la papelera solo se vacía cuando tú lo decidas.",
            Fuente = "Directiva «Configure Storage Sense Cloud Content dehydration threshold» (Policy CSP - Storage) y los " +
                "interruptores del Sensor de almacenamiento en Configuración.",
            Perfiles = Perfil.Ambos,
            Bloqueo = _ => ElSensorYaEstaEncendido()
                ? "el Sensor ya está encendido, así que se respeta lo que tenga puesto"
                : null,
            Cambios =
            [
                Hacer.EnUsuario(Sensor, "08", 0), // papelera
                Hacer.EnUsuario(Sensor, "32", 0), // Descargas
                Hacer.EnEquipo(@"SOFTWARE\Policies\Microsoft\Windows\StorageSense",
                    LimiteDeOneDrive, 0), // OneDrive: nunca
            ],
        },
        new Ajuste
        {
            Modulo = 6,
            Titulo = "Encender el Sensor de almacenamiento para los temporales",
            Grupo = SensorCompleto,
            Explicacion = "Windows borrará los archivos temporales una vez al mes.",
            Ganas = "Windows borrará los archivos temporales una vez al mes.",
            Pierdes = "Los temporales se borran sin preguntarte. En Windows Home, el Sensor podría dejar solo en Internet los " +
                "archivos de OneDrive que no abras en 30 días (no los borra, pero sin conexión no se abrirían).",
            Fuente = "Página de ayuda de Microsoft «Manage drive space with Storage Sense».",
            Perfiles = Perfil.Ambos,
            Pregunta = equipo => equipo.EsHome && !ElSensorYaEstaEncendido()
                ? "Tienes Windows Home, y ahí Microsoft no garantiza que el Sensor respete OneDrive: podría dejar solo en " +
                    "Internet los archivos que no abras en 30 días (no los borra, pero sin conexión no se abrirían). Si usas " +
                    "OneDrive, revísalo después en Configuración > Sistema > Almacenamiento > Sensor de almacenamiento."
                : null,
            Cambios =
            [
                Hacer.EnUsuario(Sensor, "01", 1),
                Hacer.EnUsuario(Sensor, "04", 1),
                Hacer.EnUsuario(Sensor, "2048", 30),
            ],
        },
        new Ajuste
        {
            Modulo = 6,
            Titulo = "Menús más rápidos",
            Explicacion = "Los submenús se abren casi al instante.",
            Ganas = "Los submenús se abren casi al instante.",
            Pierdes = "Si mueves el ratón deprisa por un menú, puede abrirse algún submenú sin querer.",
            Fuente = "Valor «MenuShowDelay» de la documentación antigua de Microsoft. Windows trae 400 milisegundos.",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Cambios = [Hacer.TextoEnUsuario(@"Control Panel\Desktop", "MenuShowDelay", "10")],
        },
    ];

    public static List<Accion> Limpiezas(Equipo equipo) =>
    [
        new Accion
        {
            Titulo = "Borrar archivos temporales",
            SinVueltaAtras = true,
            Pregunta = "Se borran para siempre los temporales de más de 24 horas que no estén en uso (no van a la papelera). " +
                "Cierra antes los programas y las instalaciones que tengas abiertas.",
            Preparar = ContarTemporales,
            Ejecutar = BorrarTemporales,
        },
        new Accion
        {
            Titulo = "Vaciar la caché de DNS",
            Preparar = () => new List<string>
            {
                "ipconfig /flushdns (Windows olvida las direcciones de páginas web que tenía apuntadas)",
            },
            Ejecutar = () =>
            {
                ResultadoProceso resultado = Ejecutor.Sistema("ipconfig.exe", "/flushdns");
                return resultado.Correcto ? "vaciada" : throw new InvalidOperationException(resultado.Motivo);
            },
        },
        new Accion
        {
            Titulo = "Optimizar el SSD (ReTrim)",
            Preparar = () =>
            {
                var detalle = new List<string>();
                if (equipo.Disco == TipoDisco.Ssd)
                {
                    detalle.Add($"Optimize-Volume -DriveLetter {Rutas.DiscoWindows} -ReTrim " +
                        "(avisa al SSD de los huecos libres; puede tardar unos minutos)");
                }
                return detalle;
            },
            Ejecutar = () =>
            {
                ResultadoProceso resultado = Ejecutor.PowerShell(
                    $"Optimize-Volume -DriveLetter {Rutas.DiscoWindows} -ReTrim -ErrorAction Stop", 900);
                return resultado.Correcto ? "terminado" : throw new InvalidOperationException(resultado.Motivo);
            },
        },
    ];

    private static bool ElSensorYaEstaEncendido() => Plataforma.Registro.Leer(true, Sensor, "01")?.Dato is 1;

    private static List<string> ContarTemporales() =>
        Limpieza.Carpetas().SelectMany(carpeta => Limpieza.Contar(carpeta)).ToList();

    private static string BorrarTemporales()
    {
        List<ResumenLimpieza> hechas = Limpieza.Carpetas().ConvertAll(carpeta => Limpieza.Recorrer(carpeta, borrar: true));
        return new ResumenLimpieza(hechas.Sum(h => h.Archivos), hechas.Sum(h => h.Bytes), hechas.Sum(h => h.EnUso)).Explicar();
    }
}
