using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11;

internal static class Program
{
    private static int Main(string[] argumentos)
    {
        Consola.Preparar();
        Consola.Desatendida = argumentos.Length > 0;
        // «Global» abarca también las otras cuentas con la sesión abierta: dos copias a la vez se pisarían el respaldo.
        using var unico = new Mutex(true, @"Global\MiOptimizadorWin11", out bool esElPrimero);
        if (!esElPrimero)
        {
            Consola.Error("El programa ya está abierto en otra ventana o en otra cuenta de este equipo.");
            Consola.Pausa();
            return (int)Resultado.NoSeHaHecho;
        }

        try
        {
            CarpetaDatos.Preparar();
            Bitacora.Escribir($"===== Programa abierto {string.Join(' ', argumentos)} =====");
            if (CarpetaDatos.Problema is string problema) Consola.Aviso(problema);

            if (argumentos.Length > 0) return (int)LineaDeComandos.Ejecutar(argumentos, Equipo.Analizar);
            AbrirMenu();
            Bitacora.Escribir("Programa cerrado.");
            return (int)Resultado.Correcto;
        }
        catch (Exception e)
        {
            Bitacora.Escribir("ERROR INESPERADO: " + e);
            Consola.Linea();
            Consola.Error("Ha ocurrido un error que no esperaba: " + e.Message);
            Consola.Parrafo($"Los detalles están en {Rutas.ArchivoBitacora}. Si ya se había aplicado algo, abre el programa " +
                "otra vez y usa la opción R para volver al estado original.");
            Consola.Pausa();
            return (int)Resultado.NoSeHaHecho;
        }
    }

    private static void AbrirMenu()
    {
        Consola.Titulo("MI OPTIMIZADOR PARA WINDOWS 11");
        Equipo equipo = Analizar();
        while (true)
        {
            MostrarOpciones();
            switch (Consola.LeerOpcion("Escribe una opción y pulsa Intro"))
            {
                case null or "0":
                    return;
                case "1":
                    Motor.Ejecutar("PERFIL SEGURO RECOMENDADO",
                        Catalogo.DelPerfil(Perfil.Seguro, equipo), Catalogo.Limpiezas(equipo), equipo);
                    break;
                case "2":
                    Motor.Ejecutar("PERFIL GAMING / BAJA LATENCIA",
                        Catalogo.DelPerfil(Perfil.Gaming, equipo), Catalogo.Limpiezas(equipo), equipo);
                    break;
                case "M1":
                    Modulo1Diagnostico.Detalle();
                    break;
                case "M2":
                    EjecutarModulo(2, Modulo2Bloatware.Limpiezas(), equipo);
                    break;
                case "M3":
                    EjecutarModulo(3, [], equipo);
                    break;
                case "M4":
                    EjecutarModulo(4, [], equipo);
                    break;
                case "M5":
                    EjecutarModulo(5, [], equipo);
                    break;
                case "M6":
                    EjecutarModulo(6, Modulo6Almacenamiento.Limpiezas(equipo), equipo);
                    break;
                case "M7":
                    Modulo7Inicio.Menu(equipo);
                    break;
                case "O":
                    Opcionales.Menu(equipo);
                    break;
                case "O3":
                    Multimedia.Menu(equipo, reserva: true);
                    break;
                case "O4":
                    Multimedia.Menu(equipo, reserva: false);
                    break;
                case "L":
                    LimpiezaProfunda.Menu(equipo);
                    break;
                case "C":
                    Medicion.Menu();
                    break;
                case "U":
                    Revision.Ejecutar(equipo);
                    break;
                case "A":
                    Consola.Linea("  Mirando cómo está la seguridad de tu equipo, sin cambiar nada. " +
                        "Puede tardar unos segundos...", ConsoleColor.DarkGray);
                    Auditoria.Mostrar(Auditoria.Revisar());
                    break;
                case "H":
                    Reversion.MenuDeshacerUno(equipo);
                    break;
                case "T":
                    Tienda.Menu();
                    break;
                case "P":
                    Modulo5Juegos.MenuMpo(equipo);
                    break;
                case "V":
                    Modulo5Juegos.ExplicarVbs(equipo);
                    break;
                case "S":
                    Motor.Simulacion = !Motor.Simulacion;
                    Consola.Aviso(Motor.Simulacion
                        ? "Simulación encendida: verás lo que haría el programa, pero no escribirá nada."
                        : "Simulación apagada: el programa aplicará lo que confirmes.");
                    continue;
                case "D":
                    equipo = Analizar();
                    break;
                case "R":
                    Reversion.Ejecutar(equipo);
                    break;
                default:
                    Consola.Aviso("No conozco esa opción. Escribe lo que hay entre corchetes, por ejemplo 1 o M3.");
                    continue;
            }
            Consola.Pausa();
        }
    }

    private static Equipo Analizar()
    {
        Consola.Linea("  Analizando tu equipo en modo solo lectura. No se cambia nada...", ConsoleColor.DarkGray);
        Equipo equipo = Equipo.Analizar();
        Modulo1Diagnostico.Resumen(equipo);
        Revision.Avisar(equipo);
        return equipo;
    }

    private static void EjecutarModulo(int modulo, List<Accion> limpiezas, Equipo equipo) =>
        Motor.Ejecutar(Catalogo.NombreDelModulo(modulo), Catalogo.DelModulo(modulo, equipo), limpiezas, equipo);

    private static void MostrarOpciones()
    {
        Consola.Titulo("MENÚ" + (Motor.Simulacion ? "  ·  SIMULACIÓN ENCENDIDA: no se escribe nada" : ""));
        Consola.Seccion("Perfiles (siempre verás la vista previa antes de cambiar nada)");
        Consola.Opcion("1", "Seguro Recomendado, para cualquier PC");
        Consola.Opcion("2", "Gaming / Baja latencia (incluye el Seguro)");
        Consola.Seccion("Por módulos");
        Consola.Opcion("M1", "Diagnóstico de RAM, arranque y WebView2 (solo lectura)");
        Consola.Opcion("M2", "Apps sobrantes, publicidad e IA");
        Consola.Opcion("M3", "Telemetría, Edge y segundo plano");
        Consola.Opcion("M4", "Energía y respuesta");
        Consola.Opcion("M5", "Juegos y gráficos");
        Consola.Opcion("M6", "Almacenamiento y limpieza");
        Consola.Opcion("M7", "Apps que se abren al encender el equipo");
        Consola.Seccion("Opcional (no está en los perfiles)");
        Consola.Opcion("O", "Ajustes de riesgo: SysMain y Prefetch");
        Consola.Opcion("O3", "Multimedia: reserva de procesador (SystemResponsiveness)");
        Consola.Opcion("O4", "Multimedia: límite de red (NetworkThrottlingIndex)");
        Consola.Opcion("L", "Limpieza profunda del disco");
        Consola.Opcion("P", "Solución de parpadeos (MPO)");
        Consola.Opcion("V", "Seguridad VBS e Integridad de memoria (información)");
        Consola.Seccion("Comprobar y deshacer");
        Consola.Opcion("C", "Medir antes y después");
        Consola.Opcion("U", "Ver si una actualización de Windows ha cambiado algo");
        Consola.Opcion("A", "Auditoría de seguridad (solo lectura)");
        Consola.Opcion("H", "Deshacer un solo ajuste");
        Consola.Opcion("R", "Revertir todo al estado original");
        Consola.Opcion("T", "Volver a instalar una app quitada");
        Consola.Seccion("Programa");
        Consola.Opcion("D", "Analizar el equipo otra vez");
        Consola.Opcion("S", Motor.Simulacion ? "Apagar el modo simulación" : "Encender el modo simulación");
        Consola.Opcion("0", "Salir");
    }
}
