using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11;

/// <summary>
/// Uso sin menú, para automatizar y hacer pruebas. Cada opción hace una sola cosa y termina. Salvo --revisar, no
/// preguntan nada: como no hay nadie delante, lo que en el menú pide confirmación aquí se deja sin hacer. Solo
/// --auditar admite más opciones detrás (--anonimo y --guardar).
/// </summary>
internal static class LineaDeComandos
{
    public static Resultado Ejecutar(string[] argumentos, Func<Equipo> analizar)
    {
        Consola.Desatendida = true;
        if (argumentos.Length > 0 && argumentos[0].ToLowerInvariant() is "--auditar" or "--seguridad")
            return Auditar(argumentos[1..]);
        switch (argumentos is [string opcion] ? opcion.ToLowerInvariant() : "")
        {
            case "--estado":
                Equipo equipo = analizar();
                Modulo1Diagnostico.Resumen(equipo);
                EstadoAjustes.Mostrar(equipo);
                return Resultado.Correcto;
            case "--simular":
                Motor.Simulacion = true;
                return PerfilSeguro(analizar());
            case "--aplicar-seguro":
                Motor.Simulacion = false;
                return PerfilSeguro(analizar());
            case "--revertir":
                Motor.Simulacion = false;
                return Reversion.Ejecutar(analizar());
            case "--revisar":
                // La única que pregunta: ofrece volver a poner lo que se ha perdido. Si no hay nadie, solo lo enseña.
                Consola.Desatendida = !Environment.UserInteractive || Console.IsInputRedirected;
                Motor.Simulacion = false;
                Resultado revision = Revision.Ejecutar(analizar());
                Consola.Pausa();
                return revision;
            case "--licencias":
                // Solo enseña el texto: la licencia MIT pide que su aviso vaya con cada copia del programa.
                foreach (string linea in Licencias.Texto.Split('\n')) Consola.Linea(linea);
                return Resultado.Correcto;
            case "--ayuda" or "--help" or "-h" or "/?":
                MostrarAyuda();
                return Resultado.Correcto;
            default:
                Consola.Error("No conozco esa opción, o has puesto más de una.");
                MostrarAyuda();
                return Resultado.OpcionDesconocida;
        }
    }

    /// <summary>
    /// --auditar [--anonimo] [--guardar archivo], en cualquier orden. Solo mira: termina con 0 aunque encuentre riesgos,
    /// porque se explican en pantalla y no son un fallo del programa. Con --guardar, también lo deja en un archivo (.md
    /// o .txt). Con --anonimo, sin el nombre del equipo ni el de las cuentas, en pantalla y en el archivo.
    /// </summary>
    private static Resultado Auditar(string[] opciones)
    {
        bool anonimo = false;
        string? archivo = null;
        for (int i = 0; i < opciones.Length; i++)
        {
            string opcion = opciones[i].ToLowerInvariant();
            if (opcion == "--anonimo" && !anonimo)
            {
                anonimo = true;
            }
            else if (opcion == "--guardar" && archivo is null && i + 1 < opciones.Length && !opciones[i + 1].StartsWith('-')
                     && opciones[i + 1].Trim().Length > 0)
            {
                archivo = opciones[++i];
            }
            else
            {
                Consola.Error(opcion == "--guardar"
                    ? "Detrás de --guardar va el archivo donde guardar el informe, por ejemplo: --guardar informe.md"
                    : "No conozco esa opción, o la has puesto dos veces.");
                MostrarAyuda();
                return Resultado.OpcionDesconocida;
            }
        }
        InformeSeguridad informe = Auditoria.Revisar();
        Auditoria.Mostrar(informe, anonimo);
        if (archivo is null) return Resultado.Correcto;
        try
        {
            string ruta = Auditoria.Guardar(informe, Path.GetFullPath(archivo), anonimo);
            Consola.Bien("Informe guardado en " + ruta + (anonimo ? " (sin el nombre del equipo ni el de las cuentas)." : "."));
            return Resultado.Correcto;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
                                      or System.Security.SecurityException)
        {
            Consola.Error("No se ha podido guardar el informe: " + e.Message);
            return Resultado.NoSeHaHecho;
        }
    }

    private static Resultado PerfilSeguro(Equipo equipo) =>
        Motor.Ejecutar("PERFIL SEGURO RECOMENDADO",
            Catalogo.DelPerfil(Perfil.Seguro, equipo), Catalogo.Limpiezas(equipo), equipo);

    private static void MostrarAyuda()
    {
        Consola.Titulo("CÓMO USARLO SIN MENÚ");
        Consola.Linea("  Sin opciones        Abre el menú normal");
        Consola.Linea("  --estado            Enseña el equipo y cómo está cada ajuste. No cambia nada");
        Consola.Linea("  --auditar           Revisa la seguridad del equipo y la explica. No cambia nada (antes, --seguridad)");
        Consola.Linea("    --anonimo           Sin el nombre del equipo ni el de las cuentas, para compartirlo");
        Consola.Linea("    --guardar archivo   Además, lo guarda en un archivo (.md o .txt)");
        Consola.Linea("  --simular           Enseña lo que haría el perfil Seguro. No cambia nada");
        Consola.Linea("  --aplicar-seguro    Aplica el perfil Seguro, salvo lo que en el menú pide confirmación");
        Consola.Linea("  --revisar           Enseña qué ajustes ya no están como los dejaste y ofrece volver a ponerlos");
        Consola.Linea("  --revertir          Devuelve todo al estado original");
        Consola.Linea("  --licencias         Enseña las licencias de las piezas de otros que lleva el programa");
        Consola.Linea();
        Consola.Parrafo("--revisar espera tu respuesta. Para usarla en un script sin que pregunte: " +
            "cmd /c \"MiOptimizadorWin11-CLI.exe --revisar < NUL\"");
        Consola.Parrafo("Ejemplo: MiOptimizadorWin11-CLI.exe --auditar --anonimo --guardar informe.md");
        Consola.Parrafo("--aplicar-seguro crea antes un punto de restauración. Si no puede, mira por qué sin cambiar nada y lo " +
            "dice. Si lo único que falta es la Protección del sistema en el disco de Windows, la enciende; si es otra cosa (una " +
            "directiva o un servicio deshabilitado) o aun así no se puede crear, no cambia nada.");
        Consola.Parrafo("Código de salida: 0 = todo bien, 1 = no se ha hecho, 2 = opción desconocida, 3 = hecho, pero algo no " +
            "se ha podido cambiar, 4 = --revisar ha encontrado cambios y siguen sin reponer.");
        Consola.Parrafo("Abre antes la consola como administrador. Si no, Windows pide permiso y lo muestra en otra ventana " +
            "que se cierra al acabar; lo que haya pasado queda en " + Rutas.ArchivoBitacora + ".");
    }
}
