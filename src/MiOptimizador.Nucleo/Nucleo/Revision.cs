using MiOptimizadorWin11.Modulos;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// Compara lo que se aplicó con cómo está ahora: algunas actualizaciones de Windows vuelven a encender cosas. Solo mira
/// cuando se abre el programa o cuando la persona lo pide. No deja nada vigilando ni gastando memoria.
/// </summary>
internal static class Revision
{
    /// <param name="EsSeguro">false si no consta que el cambio se llegara a hacer.</param>
    public sealed record Perdido(Conocido Conocido, EntradaRespaldo Actual, bool EsSeguro);

    /// <param name="Puestos">Cuántos siguen como se dejaron.</param>
    /// <param name="Notas">Lo que no se ha podido comparar, y por qué.</param>
    public sealed record Informe(int Puestos, List<Perdido> Perdidos, List<string> Notas);

    /// <summary>Un cambio que se ha perdido, con los textos ya leídos para enseñarlo en la ventana.</summary>
    /// <param name="Id">El <see cref="Cambio.Id"/>: lo que se pasa a <see cref="Reponer"/> para volver a ponerlo.</param>
    /// <param name="Titulo">El ajuste al que pertenece, como lo agrupa la opción U.</param>
    /// <param name="Ahora">Cómo está ahora.</param>
    /// <param name="LoDejaste">Cómo lo dejó el programa.</param>
    /// <param name="EsSeguro">false si no consta que el cambio se llegara a hacer.</param>
    /// <param name="Reinicio">true si hace falta reiniciar para que vuelva a hacer efecto.</param>
    public sealed record PerdidoVisible(string Id, string Titulo, string Ubicacion, string Ahora, string LoDejaste,
        bool EsSeguro, bool Reinicio);

    /// <summary>Al abrir el programa: una línea, y solo si hay algo que contar.</summary>
    public static void Avisar(Equipo equipo)
    {
        if (CarpetaDatos.Problema is not null || !Respaldo.Existe) return;
        try
        {
            int cuantos = Comparar(Respaldo.AbrirOCrear(), equipo).Perdidos.Count;
            if (cuantos == 0) return;
            Consola.Linea();
            Consola.Aviso($"Cambios que ahora no están puestos: {cuantos}. Pulsa U para verlos y, si quieres, volver a ponerlos.");
        }
        catch (RespaldoInutilizableException e)
        {
            Bitacora.Escribir("No se pudo revisar el respaldo: " + e.Message); // Las opciones que lo usan ya lo explican.
        }
    }

    /// <summary>Opción U del menú y --revisar.</summary>
    public static Resultado Ejecutar(Equipo equipo)
    {
        Consola.Titulo("QUÉ HA CAMBIADO DESDE QUE APLICASTE LOS AJUSTES" + (Motor.Simulacion ? "  (SIMULACIÓN)" : ""));
        if (Reversion.Abrir("No hay nada que revisar: todavía no has aplicado nada.", out Resultado resultado) is not Respaldo respaldo)
            return resultado;

        Consola.Linea("  Comparando cada ajuste con cómo lo dejaste. No se cambia nada...", ConsoleColor.DarkGray);
        Informe informe = Comparar(respaldo, equipo);
        Mostrar(informe);
        Bitacora.Escribir($"Revisión: {informe.Puestos} siguen puestos, {informe.Perdidos.Count} han cambiado.");
        if (informe.Perdidos.Count == 0) return Resultado.Correcto;

        Consola.Linea();
        if (Motor.Simulacion)
        {
            Consola.Aviso(Reversion.AvisoDeSimulacion);
            return Resultado.HayCambios;
        }
        if (!Consola.Confirmar($"¿Vuelvo a poner solo lo que ha cambiado ({informe.Perdidos.Count})?", sinNadie: false))
        {
            Consola.Linea("  No se ha cambiado nada.");
            return Resultado.HayCambios;
        }
        resultado = Motor.Reponer(informe.Perdidos.ConvertAll(p => new Pendiente(p.Conocido.Cambio, p.Actual)), equipo,
            reinicio: informe.Perdidos.Exists(p => p.Conocido.Reinicio));
        return resultado == Resultado.NoSeHaHecho ? Resultado.HayCambios : resultado;
    }

    /// <summary>
    /// La comparación de la opción U, sin enseñar nada en la pantalla. Lee Windows: llámalo en el hilo del motor.
    /// </summary>
    /// <returns>null si no hay respaldo o si la carpeta de datos no es de fiar (<see cref="Respaldo.Resumir"/> dice por qué).</returns>
    /// <exception cref="RespaldoInutilizableException">El archivo está dañado o es de otro equipo.</exception>
    public static Informe? Revisar(Equipo equipo)
    {
        if (CarpetaDatos.Problema is not null || !Respaldo.Existe) return null;
        Informe informe = Comparar(Respaldo.AbrirOCrear(), equipo);
        Bitacora.Escribir($"Revisión: {informe.Puestos} siguen puestos, {informe.Perdidos.Count} han cambiado.");
        return informe;
    }

    /// <summary>Los textos «ahora» y «lo dejaste» de cada cambio perdido. Pueden leer Windows: llámalo en el hilo del motor.</summary>
    public static List<PerdidoVisible> Describir(Informe informe) => informe.Perdidos.ConvertAll(p => new PerdidoVisible(
        p.Conocido.Cambio.Id, p.Conocido.Titulo, p.Conocido.Cambio.Ubicacion,
        p.Conocido.Cambio.Describir(p.Actual), p.Conocido.Cambio.DescribirObjetivo(p.Actual),
        p.EsSeguro, p.Conocido.Reinicio));

    /// <summary>
    /// Vuelve a comparar y vuelve a poner lo que ha cambiado: todo (si <paramref name="ids"/> es null, como «sí» en la opción
    /// U) o solo los cambios con esos <see cref="PerdidoVisible.Id"/>. La persona ya ha dicho que sí en la ventana; solo
    /// puede preguntar por el punto de restauración.
    /// </summary>
    public static Resultado Reponer(Equipo equipo, IReadOnlySet<string>? ids)
    {
        if (Reversion.Abrir("No hay nada que revisar: todavía no has aplicado nada.", out Resultado resultado) is not Respaldo respaldo)
            return resultado;
        List<Perdido> perdidos = Comparar(respaldo, equipo).Perdidos
            .Where(p => ids is null || ids.Contains(p.Conocido.Cambio.Id))
            .ToList();
        if (perdidos.Count == 0)
        {
            Consola.Bien("Todo sigue como lo dejaste: no hay nada que volver a poner.");
            return Resultado.Correcto;
        }
        if (Motor.Simulacion)
        {
            Consola.Aviso(Reversion.AvisoDeSimulacion);
            return Resultado.HayCambios;
        }
        Bitacora.Escribir($"--- Volver a poner lo que ha cambiado ({perdidos.Count}) ---");
        return Motor.Reponer(perdidos.ConvertAll(p => new Pendiente(p.Conocido.Cambio, p.Actual)), equipo,
            reinicio: perdidos.Exists(p => p.Conocido.Reinicio));
    }

    public static Informe Comparar(Respaldo respaldo, Equipo equipo)
    {
        ILookup<string, Conocido> conocidos = Catalogo.Conocidos(equipo);
        var informe = new Informe(0, [], []);
        int puestos = 0;
        foreach (EntradaRespaldo entrada in respaldo.Entradas)
        {
            if (entrada.Aplicado == false)
            {
                informe.Notas.Add($"{entrada.Ubicacion}: Windows no dejó cambiarlo en su momento");
                continue;
            }
            if (conocidos.ParaRevisar(entrada) is not Conocido conocido)
            {
                informe.Notas.Add($"{entrada.Ubicacion}: no consta cómo lo dejaste");
                continue;
            }
            Cambio cambio = conocido.Cambio;
            if (cambio.EsDeUsuario && entrada.UsuarioSid != Sesion.Actual.Sid)
            {
                informe.Notas.Add($"{entrada.Ubicacion}: es de otra cuenta de Windows");
                continue;
            }

            try
            {
                EntradaRespaldo actual = cambio.Capturar();
                if (!cambio.ExisteAqui(actual)) informe.Notas.Add($"{entrada.Ubicacion}: ahora no existe o no está disponible");
                else if (cambio.YaAplicado(actual)) puestos++;
                else informe.Perdidos.Add(new Perdido(conocido, actual, EsSeguro: entrada.Aplicado == true));
            }
            catch (Exception e)
            {
                informe.Notas.Add($"{entrada.Ubicacion}: no se puede leer ({e.Message})");
            }
        }
        return informe with { Puestos = puestos };
    }

    private static void Mostrar(Informe informe)
    {
        if (informe.Notas.Count > 0)
        {
            Consola.Seccion("No se ha podido comparar");
            foreach (string nota in informe.Notas) Consola.Parrafo("- " + nota, 4, ConsoleColor.DarkGray);
        }

        Consola.Linea();
        Consola.Bien($"Siguen como los dejaste: {informe.Puestos}.");
        if (informe.Perdidos.Count == 0) return;

        Consola.Seccion($"Han cambiado ({informe.Perdidos.Count})");
        Consola.Parrafo("Lo ha podido hacer una actualización de Windows, otro programa o tú.", 4, ConsoleColor.DarkGray);
        if (informe.Perdidos.Exists(p => !p.EsSeguro))
        {
            Consola.Parrafo("Alguno quizá nunca llegó a ponerse: la versión 1.0 del programa no lo apuntaba, y tampoco consta si " +
                "se cerró a mitad.", 4, ConsoleColor.DarkGray);
        }
        foreach (IGrouping<string, Perdido> grupo in informe.Perdidos.GroupBy(p => p.Conocido.Titulo))
        {
            Consola.Linea("    " + grupo.Key, ConsoleColor.Cyan);
            foreach ((Conocido conocido, EntradaRespaldo actual, _) in grupo)
            {
                Consola.Linea("      - " + conocido.Cambio.Ubicacion, ConsoleColor.DarkGray);
                Consola.Linea($"        ahora: {conocido.Cambio.Describir(actual)}   →   " +
                    $"lo dejaste: {conocido.Cambio.DescribirObjetivo(actual)}", ConsoleColor.DarkGray);
            }
        }
    }
}
