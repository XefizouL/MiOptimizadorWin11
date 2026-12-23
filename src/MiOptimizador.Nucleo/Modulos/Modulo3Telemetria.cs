using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Módulo 3: datos que Windows envía a Microsoft, Edge y programas en segundo plano.</summary>
internal static class Modulo3Telemetria
{
    private const string Compatibilidad = @"\Microsoft\Windows\Application Experience";
    private const string Experiencia = @"\Microsoft\Windows\Customer Experience Improvement Program";
    private const string Edge = @"SOFTWARE\Policies\Microsoft\Edge";

    public static List<Ajuste> Ajustes() =>
    [
        new Ajuste
        {
            Modulo = 3,
            Titulo = "Reducir los datos que Windows envía a Microsoft",
            Explicacion = "Pide el nivel más bajo de diagnóstico. En Home y Pro, Windows sigue enviando los datos obligatorios.",
            Ganas = "Windows envía menos datos: pide el nivel más bajo de diagnóstico.",
            Pierdes = "Nada que se note en el uso diario. En Home y Pro, Windows sigue enviando los datos obligatorios.",
            Fuente = "Directiva «Allow diagnostic data» (antes «Allow Telemetry»). Página de Microsoft: «Configure Windows " +
                "diagnostic data in your organization».",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Cambios =
            [
                Hacer.EnEquipo(@"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0),
                Hacer.EnEquipo(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", 0),
            ],
        },
        new Ajuste
        {
            Modulo = 3,
            Titulo = "Desactivar el servicio de telemetría (DiagTrack)",
            Explicacion = "Es el servicio que recoge y manda esos datos. Algunos juegos de Xbox para PC podrían dejar de anotar logros mientras esté apagado.",
            Ganas = "Se apaga el servicio que recoge y manda esos datos a Microsoft.",
            Pierdes = "Algunos juegos de Xbox para PC podrían dejar de anotar logros mientras esté apagado.",
            Fuente = "Servicio «Connected User Experiences and Telemetry», en la página de Microsoft «Configure Windows " +
                "diagnostic data in your organization».",
            Perfiles = Perfil.Ambos,
            Cambios = [new CambioServicio("DiagTrack")],
        },
        new Ajuste
        {
            Modulo = 3,
            Titulo = "Desactivar las tareas programadas de telemetría",
            Explicacion = "Trabajos que Windows lanza solo para recoger datos de uso. Una de ellas también mira si tu equipo puede recibir la próxima versión de Windows, así que Windows Update podría tardar en ofrecértela. Las actualizaciones de seguridad siguen llegando.",
            Ganas = "Se apagan trabajos que Windows lanza solo para recoger datos de uso.",
            Pierdes = "Una de estas tareas también mira si tu equipo puede recibir la próxima versión de Windows, así que " +
                "Windows Update podría tardar en ofrecértela. Las actualizaciones de seguridad siguen llegando.",
            Fuente = "Página de Microsoft «Optimizing Windows 10, Build 2004, for a Virtual Desktop role», que explica " +
                "varias de estas tareas.",
            Perfiles = Perfil.Ambos,
            Cambios =
            [
                new CambioTarea(Compatibilidad, "Microsoft Compatibility Appraiser"),
                // Desde Windows 11 24H2 el trabajo lo hace esta otra tarea; sin ella, lo anterior no serviría de nada.
                new CambioTarea(Compatibilidad, "Microsoft Compatibility Appraiser Exp"),
                new CambioTarea(Compatibilidad, "ProgramDataUpdater"),
                new CambioTarea(Experiencia, "Consolidator"),
                new CambioTarea(Experiencia, "KernelCeipTask"),
                new CambioTarea(Experiencia, "UsbCeip"),
                new CambioTarea(@"\Microsoft\Windows\DiskDiagnostic", "Microsoft-Windows-DiskDiagnosticDataCollector"),
            ],
        },
        new Ajuste
        {
            Modulo = 3,
            Titulo = "Impedir que las apps de la Tienda trabajen en segundo plano",
            Explicacion = "Las apps de la Tienda solo funcionan mientras las tienes abiertas.",
            Ganas = "Las apps de la Tienda solo funcionan mientras las tienes abiertas: cerradas no trabajan por detrás.",
            Pierdes = "Algunas no podrán avisarte de mensajes, correos o alarmas hasta que las abras.",
            Fuente = "Sin página oficial de Microsoft para este valor. La directiva oficial parecida es «Let Windows apps " +
                "run in the background» (Policy CSP - Privacy).",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Pregunta = _ => "Las apps de la Tienda no trabajarán cuando estén cerradas: algunas no podrán avisarte de " +
                "mensajes, correos o alarmas hasta que las abras.",
            Cambios =
            [
                Hacer.EnUsuario(@"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1),
            ],
        },
        new Ajuste
        {
            Modulo = 3,
            Titulo = "Evitar que Edge se quede trabajando por detrás",
            Explicacion = "Edge no se precarga al encender ni sigue abierto al cerrarlo. Mostrará «Administrado por tu organización»: es normal.",
            Ganas = "Edge no se precarga al encender ni sigue abierto al cerrarlo.",
            Pierdes = "Edge puede tardar un poco más en abrirse. Mostrará «Administrado por tu organización»: es normal.",
            Fuente = "Directivas de Microsoft Edge «Enable startup boost» y «Continue running background apps after " +
                "Microsoft Edge closes».",
            Perfiles = Perfil.Ambos,
            Cambios =
            [
                Hacer.EnEquipo(Edge, "StartupBoostEnabled", 0),
                Hacer.EnEquipo(Edge, "BackgroundModeEnabled", 0),
            ],
        },
        new Ajuste
        {
            Modulo = 3,
            Titulo = "No compartir actualizaciones con otros equipos",
            Explicacion = "Windows Update sigue funcionando igual, pero descarga solo de Microsoft y no usa tu conexión para enviar a otros PC.",
            Ganas = "Windows Update descarga solo de Microsoft y no usa tu conexión para enviar a otros PC.",
            Pierdes = "Nada importante: Windows Update sigue funcionando igual. Si tienes varios PC en casa, cada uno " +
                "descargará sus actualizaciones por su cuenta.",
            Fuente = "Directiva «Download Mode» de Optimización de distribución (página de Microsoft «Delivery " +
                "Optimization reference»).",
            Perfiles = Perfil.Ambos,
            Cambios =
            [
                Hacer.EnEquipo(@"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0),
            ],
        },
    ];
}
