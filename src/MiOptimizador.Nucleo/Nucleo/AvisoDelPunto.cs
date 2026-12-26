using System.ComponentModel;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Qué hacer cuando Windows no deja crear el punto de restauración.</summary>
internal enum QueHacerSinPunto
{
    /// <summary>No seguir: no se cambia nada.</summary>
    NoSeguir,

    /// <summary>Encender la Protección del sistema en el disco de Windows y volver a intentarlo.</summary>
    Encender,

    Reintentar,

    /// <summary>Seguir solo con el respaldo (backup_original.json).</summary>
    SeguirSinPunto,
}

/// <summary>
/// Lo que se enseña y se pregunta cuando Windows no deja crear el punto de restauración: lo que ha dicho Windows, entero;
/// lo que se ha visto al mirar, sin cambiar nada; y qué se puede hacer. Es lo mismo en la consola y en la ventana, donde
/// cada opción es un botón. Este programa nunca cambia por su cuenta esos servicios ni esas directivas.
/// </summary>
internal static class AvisoDelPunto
{
    /// <summary>Lo que dice Windows y lo que se ha visto al mirar, con cómo arreglar cada cosa.</summary>
    public static void Explicar(FalloDeWindows fallo, DiagnosticoDelPunto diagnostico)
    {
        string disco = diagnostico.Disco + ":";
        Consola.Linea();
        Consola.Aviso("No se ha podido crear el punto de restauración.");
        Consola.Parrafo($"Lo que dice Windows: «{fallo.Mensaje}»" + (fallo.Codigo is null ? "." : $" (código: {fallo.Codigo})."),
            4, ConsoleColor.DarkGray);

        Consola.Linea("  Lo que he mirado, sin cambiar nada:");
        foreach (string directiva in diagnostico.Directivas) Consola.Parrafo("- " + Directiva(directiva), 4);
        foreach (ServicioDelPunto servicio in diagnostico.Deshabilitados)
        {
            Consola.Parrafo($"- El servicio «{servicio.Visible}» ({servicio.Nombre}) está deshabilitado. Windows lo necesita para " +
                $"crear puntos de restauración, y normalmente está en «{servicio.InicioNormalEnTexto}».", 4);
        }
        if (diagnostico.ProteccionApagada)
        {
            Consola.Parrafo($"- La Protección del sistema está apagada en el disco {disco}. Es la parte de Windows que guarda los " +
                $"puntos de restauración, y solo hace falta en el disco donde está instalado Windows, el {disco}. Da igual en " +
                "qué disco o carpeta tengas este programa: no hace falta moverlo.", 4);
        }
        else if (diagnostico.ProteccionEncendida is null)
        {
            Consola.Parrafo($"- No he podido saber si la Protección del sistema está encendida en el disco {disco}, donde está " +
                "instalado Windows.", 4);
        }
        if (diagnostico.SinCausa) Consola.Parrafo("- " + SinCausa(fallo, diagnostico), 4);

        Consola.Linea();
        if (diagnostico.Directivas.Count > 0)
        {
            Consola.Parrafo("Para quitar una directiva: en Windows Pro, abre el Editor de directivas de grupo (gpedit.msc) y, en " +
                "Configuración del equipo > Plantillas administrativas > Sistema > Restaurar sistema, déjala en «No " +
                "configurada». Windows Home no tiene ese editor: hay que borrar el valor del Registro. Si el equipo es del " +
                "trabajo o de un centro de estudios, pregúntalo antes a quien lo administra. Este programa no cambia directivas.");
        }
        if (diagnostico.Deshabilitados.Count > 0)
        {
            Consola.Parrafo($"Para arreglar un servicio: abre «Servicios»{Letra("V")}, busca ese servicio en la lista, ábrelo con " +
                "doble clic, pon «Tipo de inicio» como dice arriba y pulsa «Aceptar». Después, vuelve a intentarlo" +
                $"{Letra("I")}. Este programa no cambia esos servicios por su cuenta.");
        }
        if (diagnostico.SoloFaltaLaProteccion && !Consola.Desatendida)
        {
            Consola.Parrafo($"Con la opción E la enciendo yo en el disco {disco} y lo vuelvo a intentar. Se queda encendida: usa " +
                "algo de espacio del disco, y «Revertir todo» no la apaga. También puedes encenderla tú: abre «Protección del " +
                $"sistema» (opción P), elige el disco {disco}, pulsa «Configurar» y marca «Activar protección del sistema».");
        }
        else if (diagnostico.ProteccionApagada && !diagnostico.SoloFaltaLaProteccion)
        {
            Consola.Parrafo($"Cuando esté arreglado lo de arriba, habrá que encender también la Protección del sistema en el disco " +
                $"{disco}.");
        }
        if (!Consola.Desatendida)
        {
            string revertir = Consola.EnVentana ? "en «Medir y revisar»" : "la R del menú principal";
            Consola.Parrafo($"Si sigues sin punto de restauración (opción C), el respaldo de {Rutas.Datos} (backup_original.json) " +
                $"sí te deja deshacer lo que cambie este programa con «Revertir todo» ({revertir}). Pero no sustituye a un " +
                "punto de restauración completo: solo guarda lo que toca este programa, no todo Windows.");
        }
    }

    /// <summary>Qué hacer, eligiéndolo la persona. «Abrir…» abre la ventana de Windows y vuelve a preguntar.</summary>
    public static QueHacerSinPunto Elegir(DiagnosticoDelPunto diagnostico)
    {
        string disco = diagnostico.Disco + ":";
        bool hayServicios = diagnostico.Deshabilitados.Count > 0;
        while (true)
        {
            Consola.Linea();
            if (diagnostico.SoloFaltaLaProteccion)
                Consola.Opcion("E", $"Encender la Protección del sistema en el disco {disco} y volver a intentarlo");
            Consola.Opcion("P", "Abrir «Protección del sistema» de Windows");
            if (hayServicios) Consola.Opcion("V", "Abrir «Servicios» de Windows");
            Consola.Opcion("I", "Intentarlo otra vez");
            Consola.Opcion("C", "Continuar sin punto de restauración, solo con el respaldo");
            string? elegida = Consola.LeerOpcion(Consola.EnVentana
                ? "No se ha podido crear el punto de restauración. ¿Qué hago?"
                : "¿Qué hago? Escribe una letra y pulsa Intro (solo Intro = no seguir, sin cambiar nada)");
            switch (elegida)
            {
                case null or "":
                    return QueHacerSinPunto.NoSeguir;
                case "E" when diagnostico.SoloFaltaLaProteccion:
                    return QueHacerSinPunto.Encender;
                case "P":
                    Abrir("SystemPropertiesProtection.exe", "Protección del sistema");
                    break;
                case "V" when hayServicios:
                    Abrir("services.msc", "Servicios");
                    break;
                case "I":
                    return QueHacerSinPunto.Reintentar;
                case "C":
                    return QueHacerSinPunto.SeguirSinPunto;
                default:
                    Consola.Linea("  No conozco esa opción. Escribe una de las letras de arriba, o pulsa solo Intro para no seguir.",
                        ConsoleColor.DarkGray);
                    break;
            }
        }
    }

    /// <summary>
    /// Sin nadie delante (--aplicar-seguro), como hasta ahora: si lo único que falta es la Protección del sistema, se
    /// enciende; si es otra cosa, no se sigue.
    /// </summary>
    public static QueHacerSinPunto SinNadie(DiagnosticoDelPunto diagnostico)
    {
        if (diagnostico.SoloFaltaLaProteccion)
        {
            Consola.Linea($"  Sin nadie delante, la enciendo en el disco {diagnostico.Disco}: para poder crearlo.", ConsoleColor.DarkGray);
            return QueHacerSinPunto.Encender;
        }
        Consola.Linea("  Sin nadie delante no sigo sin punto de restauración.", ConsoleColor.DarkGray);
        return QueHacerSinPunto.NoSeguir;
    }

    private static string Directiva(string nombre) =>
        (nombre == "DisableSR"
            ? "Una directiva de Windows apaga Restaurar sistema: «Desactivar Restaurar sistema» (DisableSR). Mientras esté " +
              "puesta, Windows no crea puntos de restauración."
            : "Una directiva de Windows bloquea la Protección del sistema: «Desactivar configuración» (DisableConfig). Mientras " +
              "esté puesta, su ventana no deja encenderla ni cambiarla.") +
        $" Está en HKLM\\{PuntoRestauracion.RutaDirectivas}. Las directivas las pone quien administra el equipo, o algún " +
        "programa o guía de optimización.";

    private static string SinCausa(FalloDeWindows fallo, DiagnosticoDelPunto diagnostico)
    {
        string disco = diagnostico.Disco + ":";
        string visto = diagnostico.ProteccionEncendida == true
            ? "No he encontrado nada que lo impida: ninguna directiva lo bloquea, ninguno de los servicios que hacen falta está " +
              $"deshabilitado y la Protección del sistema está encendida en el disco {disco}."
            : "No he encontrado ninguna directiva que lo bloquee ni ningún servicio deshabilitado de los que hacen falta.";
        string siguiente = fallo.Codigo == "ServiceDisabled"
            ? $" Aun así, Windows dice que Restaurar sistema está desactivado: abre «Protección del sistema»{Letra("P")} y mira " +
              $"si el disco {disco} dice «Activada»."
            : $" Puede ser algo pasajero: vuelve a intentarlo{Letra("I")} dentro de un rato, o reinicia el equipo y prueba otra vez.";
        return visto + siguiente;
    }

    /// <summary>« (opción X)» si hay alguien delante para elegirla; sin nadie no hay opciones.</summary>
    private static string Letra(string letra) => Consola.Desatendida ? "" : $" (opción {letra})";

    /// <summary>Abre esa ventana de Windows con el permiso normal del escritorio. Si no se puede, dice cómo abrirla.</summary>
    private static void Abrir(string programa, string nombre)
    {
        try
        {
            Plataforma.Herramientas.Abrir(Path.Combine(Rutas.System32, programa));
            Bitacora.Escribir($"Abierto {programa} para arreglar el punto de restauración.");
            Consola.Linea($"  He abierto «{nombre}». Cuando lo hayas arreglado, elige I para intentarlo otra vez.", ConsoleColor.DarkGray);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            Consola.Aviso($"No he podido abrir «{nombre}» ({e.Message}). Ábrelo tú: pulsa Windows + R, escribe {programa} y pulsa " +
                "Intro.");
        }
    }
}
