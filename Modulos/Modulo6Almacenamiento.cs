using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Módulo 6: disco y limpieza segura.</summary>
internal static class Modulo6Almacenamiento
{
    private const string Sensor = @"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy";

    public static List<Ajuste> Ajustes() =>
    [
        new Ajuste
        {
            Modulo = 6,
            Titulo = "No anotar cuándo se abrió cada archivo",
            Explicacion = "Ahorra escrituras en el disco. Algún programa antiguo de copias de seguridad podría usar ese dato.",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Cambios = [new CambioUltimoAcceso()],
        },
        new Ajuste
        {
            Modulo = 6,
            Titulo = "Que el Sensor de almacenamiento solo toque los temporales",
            Explicacion = "De fábrica, el Sensor también vacía la papelera y deja solo en Internet los archivos de OneDrive que no abras en 30 días. Con esto no toca ni la papelera, ni Descargas, ni OneDrive.",
            Perfiles = Perfil.Ambos,
            Bloqueo = _ => ElSensorYaEstaEncendido()
                ? "el Sensor ya está encendido, así que se respeta lo que tenga puesto"
                : null,
            Cambios =
            [
                Hacer.EnUsuario(Sensor, "08", 0), // papelera
                Hacer.EnUsuario(Sensor, "32", 0), // Descargas
                Hacer.EnEquipo(@"SOFTWARE\Policies\Microsoft\Windows\StorageSense",
                    "ConfigStorageSenseCloudContentDehydrationThreshold", 0), // OneDrive: nunca
            ],
        },
        new Ajuste
        {
            Modulo = 6,
            Titulo = "Encender el Sensor de almacenamiento para los temporales",
            Explicacion = "Windows borrará los archivos temporales una vez al mes.",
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

    private static List<string> ContarTemporales()
    {
        var detalle = new List<string>();
        foreach (string carpeta in Limpieza.Carpetas())
        {
            ResumenLimpieza resumen = Limpieza.Recorrer(carpeta, borrar: false);
            if (resumen.Archivos > 0) detalle.Add($"{carpeta}: hasta {resumen.Archivos} archivos, {Megas(resumen.Bytes)} MB");
        }
        return detalle;
    }

    private static string BorrarTemporales()
    {
        int archivos = 0, enUso = 0;
        long bytes = 0;
        foreach (string carpeta in Limpieza.Carpetas())
        {
            ResumenLimpieza resumen = Limpieza.Recorrer(carpeta, borrar: true);
            archivos += resumen.Archivos;
            enUso += resumen.EnUso;
            bytes += resumen.Bytes;
        }
        return $"{archivos} archivos borrados, {Megas(bytes)} MB liberados ({enUso} estaban en uso y se han dejado)";
    }

    private static string Megas(long bytes) => (bytes / 1048576.0).ToString("N0");
}
