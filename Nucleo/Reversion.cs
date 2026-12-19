using MiOptimizadorWin11.Modulos;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Opción R: devuelve todo a como estaba, usando backup_original.json.</summary>
internal static class Reversion
{
    public static Resultado Ejecutar(Equipo equipo)
    {
        Consola.Titulo("REVERTIR TODO AL ESTADO ORIGINAL" + (Motor.Simulacion ? "  (SIMULACIÓN)" : ""));
        if (CarpetaDatos.Problema is string problema)
        {
            Consola.Error(problema); // Un respaldo que ha podido escribir otra cuenta no es de fiar.
            return Resultado.NoSeHaHecho;
        }
        if (!Respaldo.Existe)
        {
            Consola.Aviso($"No hay nada que revertir: no existe {Rutas.ArchivoRespaldo}.");
            return Resultado.Correcto;
        }

        Respaldo respaldo;
        try
        {
            respaldo = Respaldo.AbrirOCrear();
        }
        catch (RespaldoInutilizableException e)
        {
            Consola.Error(e.Message);
            return Resultado.NoSeHaHecho;
        }

        Dictionary<string, Cambio> catalogo = Catalogo.PorId(equipo);
        MostrarVistaPrevia(respaldo, catalogo);
        if (respaldo.Entradas.Count == 0)
        {
            Consola.Linea();
            Consola.Aviso("No hay ajustes guardados que devolver a su sitio.");
            return Resultado.Correcto;
        }

        Consola.Linea();
        if (Motor.Simulacion)
        {
            Consola.Aviso("SIMULACIÓN: no se ha escrito nada. Pulsa S en el menú para apagarla y repite.");
            return Resultado.Correcto;
        }
        if (!Consola.Confirmar($"¿Devuelvo a su estado original los ajustes guardados ({respaldo.Entradas.Count})?", sinNadie: true))
        {
            Consola.Linea("  No se ha cambiado nada.");
            return Resultado.NoSeHaHecho;
        }

        Bitacora.Escribir("--- Revertir todo ---");
        Consola.Seccion("Revirtiendo");
        (int restaurados, int pendientes) = RestaurarTodo(respaldo, catalogo);
        Consola.Linea();
        Bitacora.Escribir($"Reversión terminada: {restaurados} restaurados, {pendientes} pendientes.");
        if (pendientes > 0)
        {
            Consola.Aviso($"Ajustes devueltos a su estado original: {restaurados}. Siguen pendientes: {pendientes}. " +
                $"El motivo de cada uno está arriba, y su valor original sigue guardado en {Rutas.ArchivoRespaldo}.");
            Consola.Parrafo("Si es Windows quien no deja cambiarlo y se creó el punto de restauración «Antes de " +
                "MiOptimizadorWin11», puedes volver a él: busca «Recuperación» en Inicio > Abrir Restaurar sistema.");
            return Resultado.ConAvisos;
        }
        Consola.Bien($"Ajustes devueltos a su estado original y comprobados uno a uno: {restaurados}.");
        Consola.Parrafo("Reinicia el equipo para que todo haga efecto.");
        return Resultado.Correcto;
    }

    /// <summary>Restaura en orden inverso y comprueba cada valor. Lo que falle se queda en el respaldo.</summary>
    public static (int Restaurados, int Pendientes) RestaurarTodo(Respaldo respaldo, Dictionary<string, Cambio> catalogo)
    {
        int restaurados = 0;
        List<EntradaRespaldo> entradas = respaldo.Entradas.ToList();
        for (int i = entradas.Count - 1; i >= 0; i--)
        {
            EntradaRespaldo original = entradas[i];
            string? impedimento = Impedimento(original, catalogo, out Cambio? cambio);
            if (impedimento is not null || cambio is null)
            {
                Consola.Linea($"    [X]  {original.Ubicacion}: {impedimento}", ConsoleColor.Red);
                Bitacora.Escribir($"NO SE REVIERTE  {original.Ubicacion}: {impedimento}");
                continue;
            }

            try
            {
                if (!cambio.DesaparecioDeWindows(cambio.Capturar())) RestaurarYComprobar(cambio, original);
                respaldo.Quitar(original);
                restaurados++;
                Consola.Linea("    [OK] " + cambio.Ubicacion, ConsoleColor.Green);
                Bitacora.Escribir($"REVERTIDO  {cambio.Ubicacion}: {cambio.Describir(original)}");
            }
            catch (Exception e)
            {
                Consola.Linea($"    [X]  {cambio.Ubicacion}: {Motor.Explicar(e)}", ConsoleColor.Red);
                Bitacora.Escribir($"FALLO al revertir  {cambio.Ubicacion}: {e.Message}");
            }
        }

        int pendientes = respaldo.Entradas.Count;
        if (pendientes == 0) ArchivarRespaldo();
        return (restaurados, pendientes);
    }

    /// <summary>
    /// Lo que cuenta es cómo queda: si Windows no deja escribir pero el valor ya es el original (porque tampoco
    /// dejó aplicarlo), está bien y no debe quedarse pendiente para siempre.
    /// </summary>
    private static void RestaurarYComprobar(Cambio cambio, EntradaRespaldo original)
    {
        Exception? fallo = null;
        try
        {
            cambio.Restaurar(original);
            if (cambio.SeVeAlReiniciar) return;
        }
        catch (Exception e)
        {
            fallo = e;
        }
        if (cambio.EstaRestaurado(cambio.Capturar(), original))
        {
            if (fallo is not null) Bitacora.Escribir($"Aviso en {cambio.Ubicacion}: {fallo.Message}");
            return;
        }
        throw fallo ?? new InvalidOperationException("Windows no ha dejado devolverlo a su valor original");
    }

    private static void ArchivarRespaldo()
    {
        try
        {
            Bitacora.Escribir("Respaldo archivado como " + Respaldo.Archivar());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Todo está revertido y el archivo ya no tiene ajustes dentro: que conserve su nombre no estorba.
            Bitacora.Escribir("No se pudo cambiar el nombre del respaldo: " + e.Message);
        }
    }

    /// <summary>Del archivo solo se aceptan cosas que este programa conoce y que son de la persona que lo usa.</summary>
    private static string? Impedimento(EntradaRespaldo original, Dictionary<string, Cambio> catalogo, out Cambio? cambio)
    {
        if (!catalogo.TryGetValue(original.Id, out cambio)) return "esta versión del programa no lo reconoce";
        if (cambio.EsDeUsuario && original.UsuarioSid != Sesion.Actual.Sid)
            return "es de otra cuenta de Windows: abre el programa desde ella";
        return null;
    }

    private static void MostrarVistaPrevia(Respaldo respaldo, Dictionary<string, Cambio> catalogo)
    {
        if (respaldo.Entradas.Count > 0) Consola.Seccion("Volverán a su estado original");
        foreach (EntradaRespaldo original in respaldo.Entradas)
        {
            string destino = Impedimento(original, catalogo, out Cambio? cambio) is string impedimento
                ? "no se puede: " + impedimento
                : "volverá a: " + cambio?.Describir(original);
            Consola.Linea("    - " + original.Ubicacion);
            Consola.Linea("      " + destino, ConsoleColor.DarkGray);
        }

        if (respaldo.SinVueltaAtras.Count == 0) return;
        Consola.Seccion("Esto no lo puede devolver el programa");
        foreach (string hecho in respaldo.SinVueltaAtras) Consola.Parrafo("- " + hecho, 4, ConsoleColor.DarkGray);
        Consola.Parrafo("Las apps se vuelven a instalar desde Microsoft Store.", 4);
    }
}
