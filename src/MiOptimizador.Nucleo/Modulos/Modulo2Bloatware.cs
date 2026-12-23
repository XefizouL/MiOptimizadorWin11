using Microsoft.Win32;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Módulo 2: apps sobrantes, publicidad e inteligencia artificial opcional.</summary>
internal static class Modulo2Bloatware
{
    private const string Publicidad = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    private const string Explorador = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string Copilot = @"Software\Policies\Microsoft\Windows\WindowsCopilot";
    private const string Ia = @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI";
    private const string Widgets = @"SOFTWARE\Policies\Microsoft\Dsh";
    private const string WidgetsPermitidos = "AllowNewsAndInterests";

    private const string ObtenerAyuda = "Microsoft.GetHelp";

    /// <summary>Por qué no se tocan los Widgets cuando Windows los protege, y qué puede hacer la persona.</summary>
    private const string ProteccionUcpd = "Windows no deja que otros programas lo cambien (protección UCPD). Apágalos tú en " +
        "Configuración > Personalización > Barra de tareas";

    /// <summary>Las únicas apps que este programa sabe quitar, y volver a instalar con la opción T.</summary>
    public static readonly AppOpcional[] AppsOpcionales =
    [
        new("Noticias", "Microsoft.BingNews", "9WZDNCRFHVFW"),
        new("El Tiempo", "Microsoft.BingWeather", "9WZDNCRFJ3Q2"),
        new("Sugerencias", "Microsoft.Getstarted", "9WZDNCRDTBJJ") { Retirada = true },
        new("Solitario", "Microsoft.MicrosoftSolitaireCollection", "9WZDNCRFHWD2"),
        new("Contactos", "Microsoft.People", "9NBLGGH10PG8") { Retirada = true },
        new("Centro de opiniones", "Microsoft.WindowsFeedbackHub", "9NBLGGH4R32N"),
        new("Obtener ayuda", ObtenerAyuda, "9PKDZBMV1H3T"),
    ];

    /// <summary>Anuncios, consejos y apps patrocinadas que Windows muestra o instala por su cuenta.</summary>
    private static readonly string[] ValoresDePublicidad =
    [
        "SilentInstalledAppsEnabled",
        "PreInstalledAppsEnabled",
        "OemPreInstalledAppsEnabled",
        "SystemPaneSuggestionsEnabled",
        "SoftLandingEnabled",
        "SubscribedContent-310093Enabled",
        "SubscribedContent-338388Enabled",
        "SubscribedContent-338389Enabled",
        "SubscribedContent-338393Enabled",
        "SubscribedContent-353694Enabled",
        "SubscribedContent-353696Enabled",
        "SubscribedContent-353698Enabled",
    ];

    public static List<Ajuste> Ajustes() =>
    [
        new Ajuste
        {
            Modulo = 2,
            Titulo = "Quitar publicidad y sugerencias",
            Explicacion = "Windows deja de instalar apps patrocinadas por su cuenta y de poner anuncios y consejos en Inicio, Configuración y el Explorador.",
            Ganas = "Windows deja de instalar apps patrocinadas por su cuenta y de poner anuncios y consejos en Inicio, " +
                "Configuración y el Explorador.",
            Pierdes = "Casi nada: también dejan de salir los consejos de Windows, aunque alguno pudiera servirte.",
            Fuente = "Sin página oficial de Microsoft para estos valores. La mayoría son interruptores de consejos y " +
                "sugerencias de Configuración y de Opciones de carpeta.",
            Perfiles = Perfil.Ambos,
            Cambios =
            [
                .. ValoresDePublicidad.Select(nombre => Hacer.EnUsuario(Publicidad, nombre, 0)),
                Hacer.EnUsuario(Explorador, "ShowSyncProviderNotifications", 0),
                Hacer.EnUsuario(Explorador, "Start_IrisRecommendations", 0), // apps anunciadas en «Recomendado»
            ],
        },
        new Ajuste
        {
            Modulo = 2,
            Titulo = "Desactivar el Copilot integrado en Windows",
            Explicacion = "Quita el botón y el panel antiguos. La app nueva de Copilot no hace caso a esta opción: se desinstala en Configuración > Aplicaciones.",
            Ganas = "Quita el botón y el panel antiguos.",
            Pierdes = "El panel antiguo de Copilot. La app nueva de Copilot no hace caso a esta opción: se desinstala en " +
                "Configuración > Aplicaciones.",
            Fuente = "Directiva «Turn off Windows Copilot» (Policy CSP - WindowsAI).",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Cambios =
            [
                Hacer.EnEquipo(Copilot, "TurnOffWindowsCopilot", 1),
                Hacer.EnUsuario(Copilot, "TurnOffWindowsCopilot", 1),
                Hacer.EnUsuario(Explorador, "ShowCopilotButton", 0),
            ],
        },
        new Ajuste
        {
            Modulo = 2,
            Titulo = "Desactivar los Widgets",
            Explicacion = "Quita el panel de noticias y el tiempo de la barra de tareas.",
            Ganas = "Quita el panel de noticias y el tiempo de la barra de tareas.",
            Pierdes = "Ya no verás el tiempo ni las noticias en la barra de tareas.",
            Fuente = "Directiva «Allow widgets» (Policy CSP - NewsAndInterests).",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Bloqueo = _ => WindowsProtegeLosWidgets() ? ProteccionUcpd : null,
            Cambios = [new CambioWidgets()],
        },
        new Ajuste
        {
            Modulo = 2,
            Titulo = "Quitar la búsqueda web de Bing en Inicio",
            Explicacion = "Inicio busca solo en tu equipo y sin imágenes del día. A cambio, el Explorador de archivos deja de recordar lo que buscaste.",
            Ganas = "Inicio busca solo en tu equipo y sin imágenes del día.",
            Pierdes = "El Explorador de archivos deja de recordar lo que buscaste.",
            Fuente = "Directivas «Turn off display of recent search entries in the File Explorer search box» y «Allow " +
                "search highlights».",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Cambios =
            [
                Hacer.EnUsuario(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1),
                Hacer.EnUsuario(@"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDynamicSearchBoxEnabled", 0),
                // Las versiones nuevas de Windows protegen el valor anterior. Esta es la norma oficial que hace lo mismo
                // (Microsoft la admite en Pro, Enterprise y Education).
                Hacer.EnEquipo(@"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "EnableDynamicContentInWSB", 0),
            ],
        },
        new Ajuste
        {
            Modulo = 2,
            Titulo = "Desactivar Recall",
            Explicacion = "Windows deja de hacer capturas de tu pantalla para buscarlas después.",
            Ganas = "Windows deja de hacer capturas de tu pantalla para buscarlas después.",
            Pierdes = "Windows borra las capturas guardadas y eso NO se puede recuperar. También desinstala Recall: si " +
                "deshaces el cambio, Windows vuelve a permitirlo, pero tendrías que activarlo tú en «Activar o desactivar " +
                "las características de Windows».",
            Fuente = "Directivas «Allow Recall to be enabled» y «Turn off saving snapshots for use with Recall» (Policy CSP " +
                "- WindowsAI).",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Bloqueo = equipo => equipo.RecallActivado ? null : "no está activado en este equipo",
            Pregunta = _ => "Recall guarda capturas de tu pantalla para que puedas buscarlas luego (solo funciona en equipos " +
                "Copilot+). Al desactivarlo, Windows borra las capturas guardadas y eso NO se puede recuperar. También " +
                "desinstala Recall: la opción R vuelve a permitirlo, pero tendrías que activarlo tú en «Activar o " +
                "desactivar las características de Windows».",
            Cambios =
            [
                Hacer.EnEquipo(Ia, "AllowRecallEnablement", 0),
                Hacer.EnEquipo(Ia, "DisableAIDataAnalysis", 1),
            ],
        },
        new Ajuste
        {
            Modulo = 2,
            Titulo = "Desactivar el servicio de IA local (WSAIFabricSvc)",
            Explicacion = "Windows deja de tener preparada la inteligencia artificial que funciona dentro del equipo.",
            Ganas = "Un servicio menos esperando en segundo plano. En muchos equipos apenas gasta memoria, así que la mejora " +
                "suele ser pequeña.",
            Pierdes = "Pueden fallar algunas funciones de IA de Windows y de sus apps.",
            Fuente = "Sin página oficial de Microsoft para este servicio (WSAIFabricSvc).",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Pregunta = _ => "Este servicio prepara la inteligencia artificial que funciona sin Internet. Sin él pueden fallar " +
                "algunas funciones de IA de Windows y de sus apps. En muchos equipos apenas gasta memoria.",
            Cambios = [new CambioServicio("WSAIFabricSvc")],
        },
    ];

    /// <summary>
    /// UCPD es un controlador de Windows que protege algunos ajustes. Se mira antes de intentarlo porque deja crear la
    /// carpeta del Registro, pero no escribir el valor ni borrarla después: se quedaría ahí, vacía, para siempre.
    /// </summary>
    private static bool WindowsProtegeLosWidgets() =>
        Plataforma.Servicios.Leer("UCPD") is { EnMarcha: true }
        && Plataforma.Registro.Leer(false, Widgets, WidgetsPermitidos)?.Dato is not 0;

    /// <summary>Si Windows los protege después de haberlos apagado, tampoco se ofrece volver a apagarlos.</summary>
    private sealed class CambioWidgets() : CambioRegistro(false, Widgets, WidgetsPermitidos, RegistryValueKind.DWord, 0)
    {
        public override bool ExisteAqui(EntradaRespaldo actual) => !WindowsProtegeLosWidgets();

        /// <summary>El mismo aviso que el bloqueo del ajuste: así la ventana enseña «Protegido por Windows» y qué hacer.</summary>
        public override string? Proteccion(EntradaRespaldo actual) => WindowsProtegeLosWidgets() ? ProteccionUcpd : null;
    }

    public static List<Accion> Limpiezas()
    {
        // Se consulta una sola vez, y solo cuando se prepara la vista previa.
        var instaladas = new Lazy<List<AppInstalada>>(() => AppsWindows.Buscar(AppsOpcionales.Select(app => app.Paquete)));
        return
        [
            Quitar("Quitar apps sobrantes", instaladas, app => app.Nombre != ObtenerAyuda,
                "Noticias, El Tiempo, Sugerencias, Solitario, Contactos y Centro de opiniones (las que tengas). " +
                "Se quitan de tu cuenta y de las que se creen después. La opción R no las devuelve, pero la T " +
                "abre su página de Microsoft Store para instalarlas otra vez. Ojo: Microsoft ha retirado de la Tienda " +
                "Sugerencias y Contactos, y puede que esas dos ya no se puedan recuperar."),
            Quitar("Quitar la app Obtener ayuda", instaladas, app => app.Nombre == ObtenerAyuda,
                "OJO: los solucionadores de problemas de Windows 11 usan esta app. Si la quitas, algunos pueden dejar " +
                "de abrirse. Si dudas, contesta N."),
        ];
    }

    private static Accion Quitar(string titulo, Lazy<List<AppInstalada>> instaladas, Func<AppInstalada, bool> elegir, string pregunta)
    {
        List<AppInstalada> Elegidas() => instaladas.Value.Where(app => elegir(app) && !app.Protegida).ToList();
        return new Accion
        {
            Titulo = titulo,
            Pregunta = pregunta,
            SinVueltaAtras = true,
            Preparar = () => Detalle(Elegidas()),
            Ejecutar = () => AppsWindows.Quitar(Elegidas()),
        };
    }

    /// <summary>
    /// Las líneas de la vista previa, en la consola y en la ventana: cada app con el nombre que conoce la persona, el mismo
    /// de la pregunta, y entre paréntesis su nombre interno; por ejemplo, «Noticias (Microsoft.BingNews)». Salen en el orden
    /// de <see cref="AppsOpcionales"/> y una sola vez, aunque también esté la copia para las cuentas nuevas.
    /// </summary>
    internal static List<string> Detalle(IEnumerable<AppInstalada> apps)
    {
        List<string> nombres = AppsWindows.Nombres(apps);
        List<string> lineas = AppsOpcionales
            .Where(app => nombres.Contains(app.Paquete, StringComparer.OrdinalIgnoreCase))
            .Select(app => $"{app.Nombre} ({app.Paquete})")
            .ToList();
        // Si Windows diera alguna que no está en la lista, sale también, con el nombre que le da Windows: nunca se quita
        // nada que no se haya enseñado antes.
        lineas.AddRange(nombres.Where(nombre =>
            !Array.Exists(AppsOpcionales, app => app.Paquete.Equals(nombre, StringComparison.OrdinalIgnoreCase))));
        return lineas;
    }
}
