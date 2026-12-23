using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Enseña cómo está ahora mismo cada cosa que el programa sabe cambiar. No cambia nada.</summary>
internal static class EstadoAjustes
{
    public static void Mostrar(Equipo equipo)
    {
        Consola.Titulo("CÓMO ESTÁ CADA AJUSTE (solo lectura)");
        int modulo = 0;
        foreach (Ajuste ajuste in Catalogo.Ajustes(equipo))
        {
            if (ajuste.Modulo != modulo)
            {
                modulo = ajuste.Modulo;
                Consola.Seccion(Catalogo.NombreDelModulo(modulo));
            }
            MostrarAjuste(ajuste);
        }

        Consola.Seccion("SOLUCIÓN DE PARPADEOS (MPO)");
        MostrarAjuste(Modulo5Juegos.OpcionesMpo()[0]);
        MostrarRespaldo();
    }

    private static void MostrarAjuste(Ajuste ajuste)
    {
        int existentes = 0, puestos = 0;
        var detalle = new List<string>();
        foreach (Cambio cambio in ajuste.Cambios)
        {
            try
            {
                EntradaRespaldo actual = cambio.Capturar();
                if (!cambio.ExisteAqui(actual))
                {
                    detalle.Add($"{cambio.Ubicacion}: no existe o no está disponible en este equipo");
                    continue;
                }
                existentes++;
                if (cambio.YaAplicado(actual)) puestos++;
                detalle.Add($"{cambio.Ubicacion}: {cambio.Describir(actual)}");
            }
            catch (Exception e)
            {
                detalle.Add($"{cambio.Ubicacion}: no se puede leer ({e.Message})");
            }
        }

        string marca = existentes == 0 ? "[no disponible aquí]"
            : puestos == existentes ? "[puesto]"
            : puestos == 0 ? "[sin poner]"
            : "[a medias]";
        Consola.Linea($"    {marca} {ajuste.Titulo}", puestos > 0 && puestos == existentes ? ConsoleColor.Green : null);
        foreach (string linea in detalle) Consola.Linea("      " + linea, ConsoleColor.DarkGray);
    }

    private static void MostrarRespaldo()
    {
        Consola.Seccion("RESPALDO");
        if (!Respaldo.Existe)
        {
            Consola.Linea("    No hay respaldo guardado, así que no hay nada que revertir.");
            return;
        }
        try
        {
            int guardados = Respaldo.AbrirOCrear().Entradas.Count;
            Consola.Linea($"    {guardados} ajustes guardados en {Rutas.ArchivoRespaldo}");
        }
        catch (RespaldoInutilizableException e)
        {
            Consola.Error(e.Message);
        }
    }
}
