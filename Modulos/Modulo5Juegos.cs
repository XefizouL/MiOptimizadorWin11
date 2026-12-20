using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Módulo 5: juegos y gráficos, más los submenús de parpadeos (MPO) y de seguridad VBS.</summary>
internal static class Modulo5Juegos
{
    private const string BarraDeJuegos = @"Software\Microsoft\GameBar";
    private const string Graficos = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string Ventanas = @"SOFTWARE\Microsoft\Windows\Dwm";
    private const string SolucionMpo = "Solución de parpadeos (MPO)";

    public static List<Ajuste> Ajustes() =>
    [
        new Ajuste
        {
            Modulo = 5,
            Titulo = "Desactivar la grabación oculta de partidas (Game DVR)",
            Explicacion = "Windows deja de grabar mientras juegas. La barra de juegos (Win + G) sigue funcionando, aunque quizá no te deje grabar hasta que lo reviertas.",
            Perfiles = Perfil.Gaming,
            Cambios =
            [
                Hacer.EnUsuario(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0),
                Hacer.EnUsuario(@"System\GameConfigStore", "GameDVR_Enabled", 0),
            ],
        },
        new Ajuste
        {
            Modulo = 5,
            Titulo = "Activar el Modo Juego",
            Explicacion = "Mientras juegas, Windows da prioridad al juego y deja otras tareas para después.",
            Perfiles = Perfil.Gaming,
            Cambios =
            [
                Hacer.EnUsuario(BarraDeJuegos, "AllowAutoGameMode", 1),
                Hacer.EnUsuario(BarraDeJuegos, "AutoGameModeEnabled", 1),
            ],
        },
        new Ajuste
        {
            Modulo = 5,
            Titulo = "Activar las optimizaciones para juegos en ventana",
            Explicacion = "Menos retraso en juegos DirectX 10 y 11 en ventana o sin bordes. El resto de tus opciones gráficas se conserva.",
            Perfiles = Perfil.Gaming,
            Cambios = [new CambioJuegosEnVentana()],
        },
        new Ajuste
        {
            Modulo = 5,
            Titulo = "Activar la programación de GPU por hardware (HAGS)",
            Explicacion = "La tarjeta gráfica organiza su propio trabajo. Si la tuya no lo admite, Windows lo ignora.",
            Perfiles = Perfil.Gaming,
            Reinicio = true,
            Cambios = [Hacer.EnEquipo(Graficos, "HwSchMode", 2)],
        },
    ];

    /// <summary>MPO no está en ningún perfil: solo se cambia desde su propio submenú.</summary>
    public static List<Ajuste> OpcionesMpo() =>
    [
        new Ajuste
        {
            Modulo = 5,
            Titulo = "MPO por defecto (recomendado)",
            Grupo = SolucionMpo,
            Explicacion = "Quita los dos valores especiales y deja que Windows decida.",
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Cambios =
            [
                Hacer.BorrarEnEquipo(Ventanas, "OverlayTestMode"),
                Hacer.BorrarEnEquipo(Graficos, "DisableOverlays"),
            ],
        },
        new Ajuste
        {
            Modulo = 5,
            Titulo = "Solo OverlayTestMode = 5 (método clásico)",
            Grupo = SolucionMpo,
            Explicacion = "La forma de siempre de desactivar MPO. Puede quitar parpadeos, a cambio de algo más de trabajo para la tarjeta gráfica. En las versiones más nuevas de Windows quizá no haga nada.",
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Cambios =
            [
                Hacer.EnEquipo(Ventanas, "OverlayTestMode", 5),
                Hacer.BorrarEnEquipo(Graficos, "DisableOverlays"),
            ],
        },
        new Ajuste
        {
            Modulo = 5,
            Titulo = "Último recurso: DisableOverlays = 1",
            Grupo = SolucionMpo,
            Explicacion = "Desactiva MPO de una forma más agresiva.",
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Pregunta = _ => "ATENCIÓN: DisableOverlays puede causar cierres en juegos DirectX 12 y en otros muy jugados " +
                "(Valorant, CS2, Warzone, Cyberpunk 2077), y hacer que no se vean los paneles que otros programas ponen " +
                "encima del juego. Úsalo solo si el método clásico no ha quitado los parpadeos.",
            Cambios =
            [
                Hacer.BorrarEnEquipo(Ventanas, "OverlayTestMode"),
                Hacer.EnEquipo(Graficos, "DisableOverlays", 1),
            ],
        },
    ];

    public static void MenuMpo(Equipo equipo)
    {
        Consola.Titulo("SOLUCIÓN DE PARPADEOS (MPO)");
        Consola.Parrafo("MPO es una función que reparte la imagen en capas para que la tarjeta gráfica trabaje menos. " +
            "En algunos equipos provoca parpadeos o pantallazos negros. Si no tienes ese problema, no toques nada.");

        List<Ajuste> opciones = OpcionesMpo();
        Consola.Seccion("Cómo está ahora");
        foreach (Cambio cambio in opciones[0].Cambios)
            Consola.Linea($"    {cambio.Ubicacion}: {cambio.Describir(cambio.Capturar())}");

        Consola.Seccion("Opciones");
        for (int i = 0; i < opciones.Count; i++) Consola.Opcion((i + 1).ToString(), opciones[i].Titulo);
        Consola.Opcion("0", "Volver sin cambiar nada");
        string? elegida = Consola.LeerOpcion("Elige una opción");
        if (!int.TryParse(elegida, out int numero) || numero < 1 || numero > opciones.Count) return;
        Motor.Ejecutar(SolucionMpo, [opciones[numero - 1]], [], equipo);
    }

    public static string TextoVbs(Equipo equipo) => equipo.EstadoVbs switch
    {
        0 => "desactivada",
        1 => "configurada, pero sin arrancar",
        2 => "en marcha",
        _ => "no se ha podido leer",
    };

    public static string TextoIntegridad(Equipo equipo) => equipo.IntegridadDeMemoria switch
    {
        true => "activada",
        false => "desactivada",
        null => "no se ha podido leer",
    };

    public static void ExplicarVbs(Equipo equipo)
    {
        Consola.Titulo("SEGURIDAD VBS E INTEGRIDAD DE MEMORIA (solo información)");
        Consola.Campo("Seguridad VBS", TextoVbs(equipo));
        Consola.Campo("Integridad de memoria", TextoIntegridad(equipo));
        Consola.Seccion("Qué son");
        Consola.Parrafo("VBS crea una zona aislada dentro de Windows donde los virus no llegan. La Integridad de memoria " +
            "(HVCI) usa esa zona para impedir que se carguen controladores manipulados.", 4);
        Consola.Seccion("Si la dejas activada");
        Consola.Parrafo("Tienes mejor protección. En juegos puede quitar algunos fotogramas: en las pruebas publicadas, " +
            "alrededor de un 5 % de media y entre un 10 % y un 15 % en los peores casos. Se nota más en procesadores antiguos.", 4);
        Consola.Parrafo("Desde octubre de 2026, las actualizaciones de Windows la van encendiendo solas en más equipos. " +
            "Si tus juegos van peor desde entonces, puede ser por esto.", 4);
        Consola.Seccion("Si la desactivas");
        Consola.Parrafo("Puedes ganar algo de rendimiento, pero a un virus con permisos le resulta más fácil controlar el " +
            "equipo. Además, algunos sistemas antitrampas la piden para dejarte jugar.", 4);
        Consola.Seccion("Dónde se cambia");
        Consola.Parrafo("Seguridad de Windows > Seguridad del dispositivo > Detalles de aislamiento del núcleo > " +
            "Integridad de memoria. Después hay que reiniciar. Este programa no lo toca: es decisión tuya.", 4);
    }
}
