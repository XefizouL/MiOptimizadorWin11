using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11;

/// <summary>
/// Uso sin menú, para automatizar y hacer pruebas. Cada opción hace una sola cosa y termina. Salvo --revisar, no
/// preguntan nada: como no hay nadie delante, lo que en el menú pide confirmación aquí se deja sin hacer.
/// </summary>
internal static class LineaDeComandos
{
    public static Resultado Ejecutar(string[] argumentos, Func<Equipo> analizar)
    {
        Consola.Desatendida = true;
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
            case "--seguridad":
                // Solo mira. Termina con 0 aunque encuentre riesgos: se explican en pantalla, no son un fallo del programa.
                Auditoria.Mostrar(Auditoria.Revisar());
                return Resultado.Correcto;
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

    private static Resultado PerfilSeguro(Equipo equipo) =>
        Motor.Ejecutar("PERFIL SEGURO RECOMENDADO",
            Catalogo.DelPerfil(Perfil.Seguro, equipo), Catalogo.Limpiezas(equipo), equipo);

    private static void MostrarAyuda()
    {
        Consola.Titulo("CÓMO USARLO SIN MENÚ");
        Consola.Linea("  Sin opciones        Abre el menú normal");
        Consola.Linea("  --estado            Enseña el equipo y cómo está cada ajuste. No cambia nada");
        Consola.Linea("  --seguridad         Revisa la seguridad del equipo y la explica. No cambia nada");
        Consola.Linea("  --simular           Enseña lo que haría el perfil Seguro. No cambia nada");
        Consola.Linea("  --aplicar-seguro    Aplica el perfil Seguro, salvo lo que en el menú pide confirmación");
        Consola.Linea("  --revisar           Enseña qué ajustes ya no están como los dejaste y ofrece volver a ponerlos");
        Consola.Linea("  --revertir          Devuelve todo al estado original");
        Consola.Linea("  --licencias         Enseña las licencias de las piezas de otros que lleva el programa");
        Consola.Linea();
        Consola.Parrafo("--revisar espera tu respuesta. Para usarla en un script sin que pregunte: " +
            "cmd /c \"MiOptimizadorWin11-CLI.exe --revisar < NUL\"");
        Consola.Parrafo("--aplicar-seguro crea antes un punto de restauración. Si la Protección del sistema está apagada, la " +
            "enciende; si aun así no se puede crear, no cambia nada.");
        Consola.Parrafo("Código de salida: 0 = todo bien, 1 = no se ha hecho, 2 = opción desconocida, 3 = hecho, pero algo no " +
            "se ha podido cambiar, 4 = --revisar ha encontrado cambios y siguen sin reponer.");
        Consola.Parrafo("Abre antes la consola como administrador. Si no, Windows pide permiso y lo muestra en otra ventana " +
            "que se cierra al acabar; lo que haya pasado queda en " + Rutas.ArchivoBitacora + ".");
    }
}
