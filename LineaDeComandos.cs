using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11;

/// <summary>
/// Uso sin menú, para automatizar y hacer pruebas. Cada opción hace una sola cosa, no pregunta nada y termina.
/// Como no hay nadie delante, lo que en el menú pide confirmación aquí se deja sin hacer.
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
        Consola.Linea("  --simular           Enseña lo que haría el perfil Seguro. No cambia nada");
        Consola.Linea("  --aplicar-seguro    Aplica el perfil Seguro, salvo lo que en el menú pide confirmación");
        Consola.Linea("  --revertir          Devuelve todo al estado original");
        Consola.Linea();
        Consola.Parrafo("--aplicar-seguro crea antes un punto de restauración. Si la Protección del sistema está apagada, la " +
            "enciende; si aun así no se puede crear, no cambia nada.");
        Consola.Parrafo("Código de salida: 0 = todo bien, 1 = no se ha hecho, 2 = opción desconocida, 3 = hecho, pero algo no " +
            "se ha podido cambiar.");
        Consola.Parrafo("Abre antes la consola como administrador. Si no, Windows pide permiso y lo muestra en otra ventana " +
            "que se cierra al acabar; lo que haya pasado queda en " + Rutas.ArchivoBitacora + ".");
    }
}
