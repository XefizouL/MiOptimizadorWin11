using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Limpiezas grandes y opcionales. Cada una enseña cuánto ocupa antes de preguntar, y ninguna está en los perfiles.</summary>
internal static class LimpiezaProfunda
{
    private const string WindowsUpdate = "wuauserv";

    /// <summary>Donde Windows Update guarda lo que descarga. Solo las pruebas automáticas la cambian.</summary>
    public static string Descargas { get; set; } = Path.Combine(Rutas.Windows, "SoftwareDistribution", "Download");

    /// <summary>Donde DirectX guarda los gráficos ya preparados de cada juego. Solo las pruebas automáticas la cambian.</summary>
    public static string Sombreadores { get; set; } = Path.Combine(Sesion.Actual.Perfil, @"AppData\Local\D3DSCache");

    public static void Menu(Equipo equipo)
    {
        Consola.Titulo("LIMPIEZA PROFUNDA (opcional)");
        Consola.Parrafo("Sirve para recuperar espacio en el disco, no para que el equipo vaya más rápido. Verás cuánto ocupa " +
            "cada cosa y decidirás una por una.");
        Consola.Linea();
        bool conComponentes = Consola.Confirmar(
            "¿Miro también las versiones antiguas de las piezas de Windows? Solo mirarlas puede tardar varios minutos.", sinNadie: false);
        Motor.Ejecutar("LIMPIEZA PROFUNDA, COSA POR COSA", [], Acciones(conComponentes), equipo);
    }

    public static List<Accion> Acciones(bool conComponentes)
    {
        List<Accion> acciones = [DescargasDeWindowsUpdate(), OptimizacionDeDistribucion(), CacheDeDirectX()];
        if (conComponentes) acciones.Add(ComponentesAntiguos());
        return acciones;
    }

    private static Accion DescargasDeWindowsUpdate()
    {
        bool estabaEnMarcha = false;
        return new Accion
        {
            Titulo = "Borrar las descargas de Windows Update",
            Pregunta = "Son los archivos con los que se instalaron las actualizaciones. Para borrarlos hay que parar Windows " +
                "Update un momento; después se deja como estaba. Solo se borra lo que tiene más de 24 horas. Si hay alguna " +
                "actualización descargada y sin instalar, Windows la bajará otra vez.",
            Preparar = () =>
            {
                // Se mira antes de nada: preguntarle a Windows Update si está ocupado puede ponerlo en marcha.
                estabaEnMarcha = Plataforma.Servicios.Leer(WindowsUpdate) is { EnMarcha: true };
                List<string> detalle = Limpieza.Contar(Descargas, horas: 24);
                if (detalle.Count > 0) ComprobarQueNoHayaNadaAMedias();
                return detalle;
            },
            Ejecutar = () =>
            {
                ComprobarQueNoHayaNadaAMedias();
                Plataforma.Servicios.IntentarDetener(WindowsUpdate);
                string hecho;
                try
                {
                    if (Plataforma.Servicios.Leer(WindowsUpdate) is { EnMarcha: true })
                        throw new InvalidOperationException("Windows Update está trabajando y no se ha podido parar. Inténtalo más tarde");
                    hecho = Limpieza.Recorrer(Descargas, borrar: true).Explicar();
                }
                finally
                {
                    if (estabaEnMarcha) Plataforma.Servicios.IntentarArrancar(WindowsUpdate);
                }
                return estabaEnMarcha && Plataforma.Servicios.Leer(WindowsUpdate) is { EnMarcha: false }
                    ? hecho + ". Windows Update ha quedado parado: Windows lo arranca solo cuando lo necesita"
                    : hecho;
            },
        };
    }

    /// <summary>Si hay una actualización a medio instalar, sus archivos hacen falta: no se toca nada.</summary>
    private static void ComprobarQueNoHayaNadaAMedias()
    {
        ResultadoProceso resultado = Ejecutor.PowerShell(
            "'REINICIO=' + (New-Object -ComObject Microsoft.Update.SystemInfo -ErrorAction Stop).RebootRequired; " +
            "'OCUPADO=' + (New-Object -ComObject Microsoft.Update.Installer -ErrorAction Stop).IsBusy");
        if (resultado.Lineas.Contains("REINICIO=True"))
            throw new InvalidOperationException("Windows tiene que reiniciar para terminar una actualización. Reinicia y repite");
        if (!resultado.Lineas.Contains("REINICIO=False") || !resultado.Lineas.Contains("OCUPADO=False"))
            throw new InvalidOperationException("Windows Update está trabajando o no contesta. Inténtalo más tarde");
    }

    private static Accion OptimizacionDeDistribucion() => new()
    {
        Titulo = "Vaciar la caché de Optimización de distribución",
        Pregunta = "Son trozos de actualizaciones y de apps de la Tienda que Windows guarda para compartirlos con otros equipos.",
        Preparar = () =>
        {
            long bytes = MedirDistribucion();
            return bytes < 1024 * 1024 ? [] : [$"Delete-DeliveryOptimizationCache: {Limpieza.Tamano(bytes)}"];
        },
        Ejecutar = () =>
        {
            long antes = MedirDistribucion();
            ResultadoProceso resultado = Ejecutor.PowerShell("Delete-DeliveryOptimizationCache -Force -ErrorAction Stop", 300);
            if (!resultado.Correcto) throw new InvalidOperationException(resultado.Motivo);
            return $"{Limpieza.Tamano(Math.Max(0, antes - MedirDistribucion()))} liberados";
        },
    };

    private static long MedirDistribucion()
    {
        ResultadoProceso resultado = Ejecutor.PowerShell("(Get-DeliveryOptimizationPerfSnap -ErrorAction Stop).CacheSizeBytes");
        return resultado.Correcto && long.TryParse(resultado.Lineas.LastOrDefault(), out long bytes)
            ? bytes
            : throw new InvalidOperationException("Windows no dice cuánto ocupa. " + resultado.Motivo);
    }

    private static Accion CacheDeDirectX() => new()
    {
        Titulo = "Vaciar la caché de sombreadores de DirectX",
        Pregunta = "Cierra antes los juegos. Son gráficos ya preparados para que los juegos vayan fluidos. Vaciarla puede " +
            "arreglar fallos gráficos después de cambiar el controlador, pero la primera vez que abras cada juego puede dar " +
            "tirones mientras los prepara otra vez. Si no tienes problemas, contesta N.",
        Preparar = () => Limpieza.Contar(Sombreadores, horas: 0),
        Ejecutar = () => Limpieza.Recorrer(Sombreadores, borrar: true, horas: 0).Explicar(),
    };

    private static Accion ComponentesAntiguos() => new()
    {
        Titulo = "Borrar versiones antiguas de las piezas de Windows (DISM)",
        SinVueltaAtras = true,
        Pregunta = "Windows guarda la versión anterior de lo que actualiza. Si las borras, quizá no puedas desinstalar las " +
            "actualizaciones que tienes puestas. Puede tardar desde un minuto hasta más de media hora: mientras dure, no " +
            "apagues el equipo ni cierres esta ventana. Windows hace esta misma limpieza por su cuenta, más despacio.",
        Preparar = () =>
        {
            ResultadoProceso analisis = Dism(segundosMaximos: 30 * 60, "/AnalyzeComponentStore");
            if (Dato(analisis, "Component Store Cleanup Recommended") != "Yes") return [];
            return
            [
                "DISM /Online /Cleanup-Image /StartComponentCleanup",
                $"versiones anteriores y funciones desactivadas: {Dato(analisis, "Backups and Disabled Features")} (solo se libera una parte)",
                $"temporales: {Dato(analisis, "Cache and Temporary Data")}",
            ];
        },
        Ejecutar = () =>
        {
            long antes = EspacioLibre();
            // Pararlo a medias podría dejar Windows en mal estado, así que se le da tiempo de sobra.
            Dism(segundosMaximos: 6 * 60 * 60, "/StartComponentCleanup");
            return $"terminado; ahora hay {Limpieza.Tamano(Math.Max(0, EspacioLibre() - antes))} más libres en el disco";
        },
    };

    private static ResultadoProceso Dism(int segundosMaximos, string orden)
    {
        const int hechoPeroHayQueReiniciar = 3010;
        ResultadoProceso resultado = Ejecutor.SistemaLento("Dism.exe", segundosMaximos, "/Online", "/English", "/Cleanup-Image", orden);
        if (resultado.Codigo is 0 or hechoPeroHayQueReiniciar) return resultado;
        // DISM cuenta el fallo en dos líneas: «Error: 0x800f0806» y, debajo, la explicación.
        string[] motivo = resultado.Lineas.SkipWhile(linea => !linea.StartsWith("Error", StringComparison.Ordinal)).Take(2).ToArray();
        throw new InvalidOperationException(motivo.Length > 0 ? string.Join(" ", motivo) : resultado.Motivo);
    }

    /// <summary>Lee una línea como «Cache and Temporary Data :  0 bytes».</summary>
    private static string Dato(ResultadoProceso resultado, string nombre)
    {
        string? linea = Array.Find(resultado.Lineas, l => l.StartsWith(nombre, StringComparison.Ordinal));
        return linea is null ? "no se sabe" : linea[nombre.Length..].TrimStart(' ', ':').Trim();
    }

    private static long EspacioLibre() => new DriveInfo(Rutas.DiscoWindows.ToString()).AvailableFreeSpace;
}
