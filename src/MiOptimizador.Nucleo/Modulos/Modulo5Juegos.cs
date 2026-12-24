using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Un apartado de la explicación sobre VBS: su título y sus párrafos, tal cual se enseñan.</summary>
internal sealed record SeccionVbs(string Titulo, IReadOnlyList<string> Parrafos);

/// <summary>Módulo 5: juegos y gráficos, más los submenús de parpadeos (MPO) y de seguridad VBS.</summary>
internal static class Modulo5Juegos
{
    private const string BarraDeJuegos = @"Software\Microsoft\GameBar";
    private const string Graficos = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string Ventanas = @"SOFTWARE\Microsoft\Windows\Dwm";

    /// <summary>Nombre de las tres opciones de MPO, que se deshacen juntas. También es el título de su operación.</summary>
    internal const string SolucionMpo = "Solución de parpadeos (MPO)";

    /// <summary>Lo único que Microsoft explica de MPO, y es para fabricantes: ninguno de los dos valores sale ahí.</summary>
    private const string MpoParaFabricantes = "Microsoft solo explica MPO a los fabricantes («Multiplane overlay support»).";

    public static List<Ajuste> Ajustes() =>
    [
        new Ajuste
        {
            Modulo = 5,
            Titulo = "Desactivar la grabación oculta de partidas (Game DVR)",
            Explicacion = "Windows deja de grabar mientras juegas. La barra de juegos (Win + G) sigue funcionando, aunque quizá no te deje grabar hasta que lo reviertas.",
            Ganas = "Windows deja de grabar mientras juegas.",
            Pierdes = "La barra de juegos (Win + G) sigue funcionando, pero quizá no te deje grabar hasta que deshagas este cambio.",
            Fuente = "Sin página oficial de Microsoft para estos valores. La directiva oficial parecida es «Enables or " +
                "disables Windows Game Recording and Broadcasting».",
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
            Ganas = "Mientras juegas, Windows da prioridad al juego y deja otras tareas para después.",
            Pierdes = "Casi nada: Windows ya lo trae encendido de fábrica. Mientras juegas, Windows Update espera para " +
                "instalar controladores o pedirte que reinicies.",
            Fuente = "Página de ayuda de Microsoft «Use Game Mode while gaming on your Windows device».",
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
            Ganas = "Menos retraso en juegos DirectX 10 y 11 en ventana o sin bordes.",
            Pierdes = "Casi nada: el resto de tus opciones gráficas se conserva. Si algún juego en ventana va raro, deshaz " +
                "este cambio.",
            Fuente = "Página de ayuda de Microsoft «Optimizations for windowed games in Windows 11».",
            Perfiles = Perfil.Gaming,
            Cambios = [new CambioJuegosEnVentana()],
        },
        new Ajuste
        {
            Modulo = 5,
            Titulo = "Activar la programación de GPU por hardware (HAGS)",
            Explicacion = "La tarjeta gráfica organiza su propio trabajo. Si la tuya no lo admite, Windows lo ignora.",
            Ganas = "La tarjeta gráfica organiza su propio trabajo.",
            Pierdes = "Hay que reiniciar, y en algunos equipos no se nota nada. Si tu tarjeta no lo admite, Windows lo ignora.",
            Fuente = "Artículo de Microsoft «Hardware Accelerated GPU Scheduling» (blog de DirectX).",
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
            Ganas = "Quita los dos valores especiales y deja que Windows decida, como viene de fábrica.",
            Pierdes = "Si tenías parpadeos y otra opción los quitaba, pueden volver.",
            Fuente = "Sin página oficial de Microsoft para estos dos valores. " + MpoParaFabricantes,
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
            Ganas = "La forma de siempre de desactivar MPO. Puede quitar parpadeos.",
            Pierdes = "Algo más de trabajo para la tarjeta gráfica. En las versiones más nuevas de Windows quizá no haga nada.",
            Fuente = "Sin página oficial de Microsoft: OverlayTestMode es un valor de pruebas muy usado para apagar MPO. " +
                MpoParaFabricantes,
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
            Ganas = "Desactiva MPO de una forma más agresiva, por si el método clásico no ha quitado los parpadeos.",
            Pierdes = "Puede causar cierres en juegos DirectX 12 y en otros muy jugados, y hacer que no se vean los paneles " +
                "que otros programas ponen encima del juego.",
            Fuente = "Sin página oficial de Microsoft: DisableOverlays solo aparece en foros y guías. " + MpoParaFabricantes,
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Pregunta = _ => "ATENCIÓN: DisableOverlays puede causar cierres en juegos DirectX 12 y en otros muy jugados, " +
                "y hacer que no se vean los paneles que otros programas ponen encima del juego. Úsalo solo si el método " +
                "clásico no ha quitado los parpadeos.",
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

    /// <summary>Título de la explicación sobre VBS e Integridad de memoria.</summary>
    internal const string TituloVbs = "SEGURIDAD VBS E INTEGRIDAD DE MEMORIA (solo información)";

    /// <summary>
    /// La explicación sobre VBS e Integridad de memoria, por apartados y en el orden en que se enseña. La consola y la
    /// ventana usan los mismos textos. Solo informa: este programa no lo cambia.
    /// </summary>
    internal static IReadOnlyList<SeccionVbs> SeccionesVbs() =>
    [
        new SeccionVbs("Qué son",
        [
            "VBS crea una zona aislada dentro de Windows donde los virus no llegan. La Integridad de memoria " +
                "(HVCI) usa esa zona para impedir que se carguen controladores manipulados.",
        ]),
        new SeccionVbs("Si la dejas activada",
        [
            "Tienes mejor protección. En juegos puede quitar algunos fotogramas: en las pruebas publicadas, " +
                "alrededor de un 5 % de media y entre un 10 % y un 15 % en los peores casos. Se nota más en procesadores antiguos.",
            "Desde octubre de 2026, las actualizaciones de Windows la van encendiendo solas en más equipos. " +
                "Si tus juegos van peor desde entonces, puede ser por esto.",
        ]),
        new SeccionVbs("Si la desactivas",
        [
            "Puedes ganar algo de rendimiento, pero a un virus con permisos le resulta más fácil controlar el " +
                "equipo. Además, algunos sistemas antitrampas la piden para dejarte jugar.",
        ]),
        new SeccionVbs("Dónde se cambia",
        [
            "Seguridad de Windows > Seguridad del dispositivo > Detalles de aislamiento del núcleo > " +
                "Integridad de memoria. Después hay que reiniciar. Este programa no lo toca: es decisión tuya.",
        ]),
    ];

    public static void ExplicarVbs(Equipo equipo)
    {
        Consola.Titulo(TituloVbs);
        Consola.Campo("Seguridad VBS", TextoVbs(equipo));
        Consola.Campo("Integridad de memoria", TextoIntegridad(equipo));
        foreach (SeccionVbs seccion in SeccionesVbs())
        {
            Consola.Seccion(seccion.Titulo);
            foreach (string parrafo in seccion.Parrafos) Consola.Parrafo(parrafo, 4);
        }
    }
}
