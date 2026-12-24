using System.Security;
using Microsoft.Win32;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// MMCSS, el servicio de Windows que da prioridad al sonido, al vídeo y a algunos juegos para que no se corten. Aquí se
/// cambian dos valores de todo el equipo, con dos opciones cada uno. No están en ningún perfil ni en la opción O: solo se
/// cambian desde su propio menú (O3 y O4) o desde la ventana, y nunca se mandan juntas dos opciones del mismo valor.
/// </summary>
internal static class Multimedia
{
    public const int Numero = 9;

    /// <summary>Cómo se llama la reserva de procesador en H y en U. Sus dos opciones se deshacen juntas.</summary>
    public const string GrupoReserva = "Multimedia: reserva de procesador (SystemResponsiveness)";

    /// <summary>Cómo se llama el límite de red en H y en U. Sus dos opciones se deshacen juntas.</summary>
    public const string GrupoRed = "Multimedia: límite de red (NetworkThrottlingIndex)";

    /// <summary>El nombre de la operación de <see cref="Rapida"/>, el mismo en la consola y en la ventana.</summary>
    public const string NombreRapida = "CONFIGURACIÓN MULTIMEDIA RÁPIDA";

    /// <summary>0xFFFFFFFF = sin límite. Los DWORD se escriben como int: es el -1, y el respaldo lo apunta como 4294967295.</summary>
    public const int SinLimite = unchecked((int)0xFFFFFFFF);

    // Ojo: ningún miembro puede llamarse Perfil, porque taparía el enum de «Perfiles = Perfil.Ninguno».
    private const string Clave = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string Reserva = "SystemResponsiveness";
    private const string Red = "NetworkThrottlingIndex";

    // Lo de la reserva (menos de 10, más de 100, redondeo hacia abajo) está en la página de MMCSS desde 2025. El freno de
    // la red no sale en esa página: lo explicaba un artículo del archivo de blogs de Microsoft y la nota de soporte
    // KB948066, que ya no está publicada.
    private const string FuenteReserva = "Página de Microsoft «Multimedia Class Scheduler Service» (valor SystemResponsiveness).";

    private const string FuenteRed = "No sale en la página de Microsoft sobre MMCSS. Lo explica el artículo de Microsoft " +
        "«Vista Multimedia Playback and Network Throughput», de su archivo de blogs.";

    /// <summary>
    /// [0] reserva del 20 % (lo normal en Windows) · [1] reserva del 10 % · [2] límite de red 10 (lo normal en Windows) ·
    /// [3] red sin límite. Ninguna pone 0: Windows no acepta una reserva de menos de 10, y un límite de red 0 no está
    /// documentado. Tampoco borran nada: sin el valor de la reserva, Windows podría apagar el servicio.
    /// </summary>
    public static List<Ajuste> Opciones() =>
    [
        new Ajuste
        {
            Modulo = Numero,
            Titulo = "Reserva de procesador para los demás programas: 20 % (lo normal en Windows)",
            Grupo = GrupoReserva,
            Explicacion = "Mientras suena audio o vídeo, Windows les da prioridad, pero guarda el 20 % del procesador para " +
                "los demás programas. Es lo normal en Windows: sirve para volver a ello si otro programa lo cambió. " +
                "Hace efecto al reiniciar el equipo.",
            Ganas = "Vuelves al reparto normal: el audio y el vídeo tienen prioridad y los demás programas conservan su parte.",
            Pierdes = "Nada: es como viene Windows.",
            Fuente = FuenteReserva,
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Cambios = [Hacer.EnEquipo(Clave, Reserva, 20)],
        },
        new Ajuste
        {
            Modulo = Numero,
            Titulo = "Reserva de procesador para los demás programas: 10 % (lo mínimo que acepta Windows)",
            Grupo = GrupoReserva,
            Explicacion = "Windows guarda solo el 10 % del procesador para los demás programas, así que el audio, el vídeo " +
                "y los juegos que usan este servicio pueden llegar al 90 %. Es lo mínimo que acepta Windows: con menos de " +
                "10 o más de 100 usa el 20 %, y con 100 apaga el servicio. Hace efecto al reiniciar el equipo.",
            Ganas = "El audio, el vídeo y los juegos que usan este servicio tienen algo más de margen cuando el procesador " +
                "va al máximo.",
            Pierdes = "Los programas de fondo (descargas, antivirus, copias de seguridad) tienen menos procesador mientras " +
                "suena algo. En la mayoría de equipos no se nota nada, y no hay pruebas de que dé más FPS.",
            Fuente = FuenteReserva,
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Pregunta = _ => "Con el 10 %, lo que suena o se ve tiene algo más de margen, pero los programas de fondo " +
                "(descargas, antivirus, copias de seguridad) se quedan con menos procesador. Solo se nota con el procesador " +
                "al máximo: en la mayoría de equipos no cambia nada, y no hay pruebas de que dé más FPS. Si oyes cortes o " +
                "algo va peor, vuelve al 20 %.",
            Cambios = [Hacer.EnEquipo(Clave, Reserva, 10)],
        },
        new Ajuste
        {
            Modulo = Numero,
            Titulo = "Límite de red mientras suena audio o vídeo: 10 (lo normal en Windows)",
            Grupo = GrupoRed,
            Explicacion = "Mientras suena audio o vídeo, Windows deja pasar como mucho 10 paquetes de red por milisegundo " +
                "(unos 15 MB por segundo) para que el sonido no se corte. Es lo normal en Windows: sirve para volver a ello " +
                "si otro programa quitó el límite. Hace efecto al reiniciar el equipo.",
            Ganas = "Vuelves al valor normal, que evita cortes de sonido cuando la red va muy cargada.",
            Pierdes = "Mientras suena algo, las descargas y las copias muy rápidas (más de unos 15 MB por segundo, unos " +
                "120 Mbit/s) pueden ir algo más lentas. Por debajo de eso no se nota.",
            Fuente = FuenteRed,
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Cambios = [Hacer.EnEquipo(Clave, Red, 10)],
        },
        new Ajuste
        {
            Modulo = Numero,
            Titulo = "Límite de red mientras suena audio o vídeo: sin límite (0xFFFFFFFF)",
            Grupo = GrupoRed,
            Explicacion = "Windows deja de frenar la red mientras suena audio o vídeo. Solo se nota al descargar, copiar o " +
                "ver vídeo a mucha velocidad (más de unos 15 MB por segundo) mientras suena algo. Hace efecto al reiniciar " +
                "el equipo.",
            Ganas = "Las descargas, las copias por la red y el vídeo muy rápidos ya no se frenan mientras suena algo.",
            Pierdes = "No baja el ping ni acelera Internet normal. Con la red muy cargada, el sonido puede dar pequeños " +
                "cortes o chasquidos.",
            Fuente = FuenteRed,
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Pregunta = _ => "Windows pone este freno para que el sonido no se corte cuando entran muchos datos por la red. " +
                "Quitarlo solo ayuda si descargas, copias o ves vídeo a mucha velocidad (más de unos 15 MB por segundo, " +
                "unos 120 Mbit/s) mientras suena algo. No baja el ping ni acelera Internet normal, y con la red muy cargada " +
                "el sonido puede dar pequeños cortes o chasquidos. Si los oyes, vuelve al valor 10.",
            Cambios = [Hacer.EnEquipo(Clave, Red, SinLimite)],
        },
    ];

    /// <summary>
    /// La configuración multimedia rápida: reserva del 20 % (lo normal) y red sin límite. Lleva una opción de cada valor,
    /// nunca dos del mismo: si fueran juntas, el respaldo podría apuntar como elegida la que no se ha puesto.
    /// </summary>
    public static List<Ajuste> Rapida()
    {
        List<Ajuste> opciones = Opciones();
        return [opciones[0], opciones[3]];
    }

    /// <summary>El número que hay ahora en el Registro, sin signo: 0xFFFFFFFF sale como 4294967295, no como -1.</summary>
    /// <param name="reserva">true = SystemResponsiveness; false = NetworkThrottlingIndex.</param>
    /// <returns>null si el valor no existe o no es un número DWORD.</returns>
    /// <exception cref="SecurityException">Windows no deja leerlo (pasa lo mismo con el resto de ajustes).</exception>
    public static uint? ValorActual(bool reserva) => ComoNumero(Plataforma.Registro.Leer(false, Clave, Nombre(reserva)));

    /// <summary>
    /// El número en decimal y en hexadecimal, que es como suele salir en las guías: «20 (0x14)», «10 (0xA)», «0 (0x0)»,
    /// «4294967295 (0xFFFFFFFF)». El hexadecimal se escribe igual que en la vista previa de los cambios. Si no existe,
    /// «(no existe)».
    /// </summary>
    public static string Describir(uint? valor) => valor is uint numero ? $"{numero} (0x{numero:X})" : "(no existe)";

    /// <summary>
    /// Qué hace Windows de verdad con ese número cuando no es lo que parece, según la documentación de Microsoft: por
    /// ejemplo, una reserva de 0 vale como 20. null si no hay nada que aclarar.
    /// </summary>
    /// <param name="reserva">true = SystemResponsiveness; false = NetworkThrottlingIndex.</param>
    /// <param name="valor">Lo que da <see cref="ValorActual"/>.</param>
    public static string? QueHaceWindows(bool reserva, uint? valor)
    {
        if (reserva)
        {
            return valor switch
            {
                null => "Microsoft no explica qué hace Windows si falta: lo normal es que esté en 20.",
                < 10 or > 100 => "Windows no acepta menos de 10 ni más de 100: con este número usa el 20 %.",
                100 => "Con 100, el servicio MMCSS está apagado: el sonido puede cortarse cuando el procesador va al máximo.",
                uint numero when numero % 10 != 0 => $"Windows lo redondea hacia abajo: usa el {numero / 10 * 10} %.",
                _ => null,
            };
        }
        return valor switch
        {
            null => "Si no existe, Windows hace lo mismo que con 10.",
            0xFFFFFFFF => "Sin límite: Windows no frena la red mientras suena algo.",
            >= 1 and <= 70 => null,
            _ => "Microsoft solo explica los números del 1 al 70 y 0xFFFFFFFF: no se sabe qué hace Windows con este.",
        };
    }

    /// <summary>
    /// Opciones O3 (reserva = true) y O4 (reserva = false) del menú de la consola. Como la P (MPO): se elige una sola opción
    /// cada vez, así nunca van juntas dos opciones del mismo valor.
    /// </summary>
    public static void Menu(Equipo equipo, bool reserva)
    {
        Consola.Titulo(reserva
            ? "MULTIMEDIA: RESERVA DE PROCESADOR (SystemResponsiveness)"
            : "MULTIMEDIA: LÍMITE DE RED (NetworkThrottlingIndex)");
        Consola.Parrafo("MMCSS es el servicio de Windows que da prioridad al sonido, al vídeo y a algunos juegos para que no " +
            "se corten. Por Internet circulan muchos «trucos» con sus valores: aquí solo se ofrecen los que Windows acepta de " +
            "verdad. Los cambios hacen efecto al reiniciar el equipo y se deshacen con H o con R.");
        Consola.Parrafo(reserva
            ? "SystemResponsiveness es la parte del procesador que Windows guarda para los demás programas mientras suena " +
              "audio o vídeo. Muchas guías dicen que pongas 0, pero Windows no acepta menos de 10 ni más de 100: con esos " +
              "números usa el 20 %. Y con 100 apaga el servicio. Por eso aquí solo hay 20 y 10."
            : "NetworkThrottlingIndex es un freno que Windows pone a la red mientras suena audio o vídeo, para que el sonido " +
              "no se corte. Quitarlo solo ayuda si descargas, copias o ves vídeo a mucha velocidad mientras suena algo: no " +
              "baja el ping ni acelera Internet normal.");

        Consola.Seccion("Cómo está ahora");
        MostrarValor(reserva: true);
        MostrarValor(reserva: false);
        Consola.Linea(@"    Los dos están en HKLM\" + Clave, ConsoleColor.DarkGray);

        List<Ajuste> opciones = Opciones();
        Ajuste primera = reserva ? opciones[0] : opciones[2];
        Ajuste segunda = reserva ? opciones[1] : opciones[3];
        string nombre = reserva ? GrupoReserva : GrupoRed;
        Consola.Seccion("Opciones");
        Consola.Opcion("1", primera.Titulo);
        Consola.Opcion("2", segunda.Titulo);
        Consola.Opcion("3", "Configuración multimedia rápida: reserva del 20 % y red sin límite (0xFFFFFFFF)");
        Consola.Opcion("0", "Volver sin cambiar nada");
        switch (Consola.LeerOpcion("Elige una opción"))
        {
            case "1":
                Motor.Ejecutar(nombre, [primera], [], equipo);
                break;
            case "2":
                Motor.Ejecutar(nombre, [segunda], [], equipo);
                break;
            case "3":
                Motor.Ejecutar(NombreRapida, Rapida(), [], equipo);
                break;
        }
    }

    /// <summary>Una línea de «Cómo está ahora» y, debajo, lo que hace Windows con ese número si no es lo que parece.</summary>
    private static void MostrarValor(bool reserva)
    {
        string nombre = Nombre(reserva);
        try
        {
            ValorLeido? leido = Plataforma.Registro.Leer(false, Clave, nombre);
            uint? valor = ComoNumero(leido);
            if (leido is not null && valor is null)
            {
                Consola.Linea($"    {nombre}: no es un número, sino un valor de tipo {leido.Tipo}");
                return;
            }
            Consola.Linea($"    {nombre}: {Describir(valor)}");
            if (QueHaceWindows(reserva, valor) is string aclaracion) Consola.Parrafo(aclaracion, 6, ConsoleColor.DarkGray);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            Consola.Linea($"    {nombre}: no se puede leer ({e.Message})");
        }
    }

    private static string Nombre(bool reserva) => reserva ? Reserva : Red;

    /// <summary>El Registro devuelve los DWORD como int con signo: 0xFFFFFFFF llega como -1.</summary>
    private static uint? ComoNumero(ValorLeido? leido)
    {
        if (leido is not { Tipo: RegistryValueKind.DWord, Dato: int numero }) return null;
        return unchecked((uint)numero);
    }
}
