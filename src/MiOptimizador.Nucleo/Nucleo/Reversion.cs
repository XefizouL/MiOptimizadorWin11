using MiOptimizadorWin11.Modulos;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Una cosa guardada en el respaldo, explicada para personas.</summary>
/// <param name="Ubicacion">Dónde está, igual que en la consola.</param>
/// <param name="Fecha">Cuándo se guardó cómo estaba.</param>
/// <param name="Destino">El mismo texto que la consola: «volverá a: …», «no se puede: …» o por qué solo se olvida.</param>
/// <param name="Aplicado">true = se cambió y se comprobó; false = Windows no dejó cambiarlo; null = no consta.</param>
internal sealed record EntradaGuardada(string Ubicacion, DateTime Fecha, string Destino, bool? Aplicado);

/// <summary>Lo que deshace de una vez la opción H: un ajuste, una app de inicio o una cosa suelta.</summary>
/// <param name="Titulo">El nombre que enseña la opción H. Es lo que se pasa a <see cref="Reversion.Deshacer"/>.</param>
/// <param name="Desde">La fecha más antigua de sus entradas: la que enseña la opción H.</param>
internal sealed record GrupoGuardado(string Titulo, DateTime Desde, IReadOnlyList<EntradaGuardada> Entradas);

/// <summary>Opciones R y H: devuelven todo, o un solo ajuste, a como estaba, usando backup_original.json.</summary>
internal static class Reversion
{
    /// <summary>Lo que se enseña cuando la simulación está encendida y se iba a escribir algo.</summary>
    internal static string AvisoDeSimulacion => Consola.EnVentana
        ? "SIMULACIÓN: no se ha escrito nada. Apaga «Modo simulación» arriba en la ventana y repite."
        : "SIMULACIÓN: no se ha escrito nada. Pulsa S en el menú para apagarla y repite.";

    public static Resultado Ejecutar(Equipo equipo)
    {
        Consola.Titulo("REVERTIR TODO AL ESTADO ORIGINAL" + (Motor.Simulacion ? "  (SIMULACIÓN)" : ""));
        if (Abrir("No hay nada que revertir: no existe " + Rutas.ArchivoRespaldo + ".", out Resultado resultado) is not Respaldo respaldo)
            return resultado;

        ILookup<string, Conocido> conocidos = Catalogo.Conocidos(equipo);
        if (respaldo.Entradas.Count > 0) Consola.Seccion("Volverán a su estado original");
        MostrarVistaPrevia(respaldo, respaldo.Entradas, conocidos);
        MostrarSinVueltaAtras(respaldo);
        Consola.Linea();
        if (respaldo.Entradas.Count == 0)
        {
            Consola.Aviso("No hay ajustes guardados que devolver a su sitio.");
            return Resultado.Correcto;
        }
        return PedirYRestaurar(respaldo, respaldo.Entradas, conocidos,
            $"¿Devuelvo a su estado original los ajustes guardados ({respaldo.Entradas.Count})?");
    }

    /// <summary>Opción H: la lista de lo que se ha aplicado, para deshacer solo una cosa.</summary>
    public static void MenuDeshacerUno(Equipo equipo)
    {
        while (true)
        {
            Consola.Titulo("DESHACER UN SOLO AJUSTE" + (Motor.Simulacion ? "  (SIMULACIÓN)" : ""));
            if (Abrir("No hay nada que deshacer.", out _) is not Respaldo respaldo) return;
            ILookup<string, Conocido> conocidos = Catalogo.Conocidos(equipo);
            List<IGrouping<string, EntradaRespaldo>> grupos = respaldo.Entradas
                .GroupBy(entrada => TituloDe(conocidos, entrada))
                .ToList();
            if (grupos.Count == 0)
            {
                Consola.Aviso("No queda ningún ajuste guardado.");
                return;
            }

            for (int i = 0; i < grupos.Count; i++)
                Consola.Opcion((i + 1).ToString(), $"{grupos[i].Key}  ({grupos[i].Min(entrada => entrada.Fecha):yyyy-MM-dd})");
            Consola.Opcion("0", "Volver");
            string? elegida = Consola.LeerOpcion("¿Cuál deshago?");
            if (elegida is null or "" or "0") return;
            if (!int.TryParse(elegida, out int numero) || numero < 1 || numero > grupos.Count)
            {
                Consola.Aviso("No conozco esa opción.");
                continue;
            }

            List<EntradaRespaldo> entradas = grupos[numero - 1].ToList();
            Consola.Seccion(grupos[numero - 1].Key);
            MostrarVistaPrevia(respaldo, entradas, conocidos);
            Consola.Linea();
            PedirYRestaurar(respaldo, entradas, conocidos, "¿Deshago solo esto? Lo demás se queda como está.");
            Consola.Pausa();
        }
    }

    /// <summary>true si el original guardado de esa app de inicio es justo el estado que se quiere ahora.</summary>
    public static bool SirveParaDejarla(Cambio cambio, bool activada)
    {
        if (CarpetaDatos.Problema is not null || !Respaldo.Existe) return false;
        try
        {
            return Respaldo.AbrirOCrear().Buscar(cambio.Capturar()) is EntradaRespaldo { Aplicado: not false } original
                && CambioArranque.EstaActivada(original) == activada;
        }
        catch (RespaldoInutilizableException)
        {
            return false; // Al intentar aplicar el cambio se explicará qué le pasa al respaldo.
        }
    }

    /// <summary>Devuelve a su sitio lo que tocó ese cambio, y nada más.</summary>
    public static Resultado DeshacerCambio(Cambio cambio, Equipo equipo)
    {
        Consola.Titulo("DEVOLVER A COMO ESTABA" + (Motor.Simulacion ? "  (SIMULACIÓN)" : ""));
        if (Abrir("No hay nada que deshacer.", out Resultado resultado) is not Respaldo respaldo) return resultado;
        if (respaldo.Buscar(cambio.Capturar()) is not EntradaRespaldo entrada) return Resultado.Correcto;
        ILookup<string, Conocido> conocidos = Catalogo.Conocidos(equipo);
        MostrarVistaPrevia(respaldo, [entrada], conocidos);
        Consola.Linea();
        return PedirYRestaurar(respaldo, [entrada], conocidos, "¿Lo devuelvo a como estaba?");
    }

    /// <summary>
    /// Como <see cref="DeshacerCambio"/>, pero sin título, sin vista previa y sin preguntar: la persona ya ha dicho que sí en
    /// la ventana.
    /// </summary>
    public static Resultado DeshacerCambioSinPreguntar(Cambio cambio, Equipo equipo)
    {
        if (Abrir("No hay nada que deshacer.", out Resultado resultado) is not Respaldo respaldo) return resultado;
        if (respaldo.Buscar(cambio.Capturar()) is not EntradaRespaldo entrada) return Resultado.Correcto;
        return RestaurarElegidas(respaldo, [entrada], Catalogo.Conocidos(equipo));
    }

    /// <summary>
    /// Los mismos grupos, en el mismo orden y con los mismos nombres, que enseña la opción H. No escribe en la pantalla, pero
    /// lee Windows para saber qué pasaría con cada cosa: llámalo en el hilo del motor.
    /// </summary>
    public static List<GrupoGuardado> Grupos(Respaldo respaldo, Equipo equipo)
    {
        ILookup<string, Conocido> conocidos = Catalogo.Conocidos(equipo);
        return respaldo.Entradas
            .GroupBy(entrada => TituloDe(conocidos, entrada))
            .Select(grupo => new GrupoGuardado(
                grupo.Key,
                grupo.Min(entrada => entrada.Fecha),
                grupo.Select(entrada => new EntradaGuardada(entrada.Ubicacion, entrada.Fecha,
                    Destino(respaldo, entrada, conocidos.ParaDeshacer(entrada)?.Cambio), entrada.Aplicado)).ToList()))
            .ToList();
    }

    /// <summary>
    /// Devuelve a su sitio los grupos con esos títulos (los <see cref="GrupoGuardado.Titulo"/> de <see cref="Grupos"/>), o
    /// todo lo guardado si es null, como la opción R. La persona ya ha dicho que sí en la ventana: aquí no se pregunta nada.
    /// Vuelve a abrir el respaldo, así que da igual que la lista que vio la persona sea de hace un rato.
    /// </summary>
    public static Resultado Deshacer(Equipo equipo, IReadOnlySet<string>? titulos)
    {
        string siNoHay = titulos is null
            ? "No hay nada que revertir: no existe " + Rutas.ArchivoRespaldo + "."
            : "No hay nada que deshacer.";
        if (Abrir(siNoHay, out Resultado resultado) is not Respaldo respaldo) return resultado;

        ILookup<string, Conocido> conocidos = Catalogo.Conocidos(equipo);
        List<EntradaRespaldo> entradas = respaldo.Entradas
            .Where(entrada => titulos is null || titulos.Contains(TituloDe(conocidos, entrada)))
            .ToList();
        if (entradas.Count == 0)
        {
            Consola.Aviso("No hay ajustes guardados que devolver a su sitio.");
            return Resultado.Correcto;
        }
        return RestaurarElegidas(respaldo, entradas, conocidos);
    }

    /// <summary>El nombre con el que agrupa la opción H: el del ajuste (o su grupo), «App de inicio: …» o la ubicación.</summary>
    private static string TituloDe(ILookup<string, Conocido> conocidos, EntradaRespaldo entrada) =>
        conocidos.ParaDeshacer(entrada)?.Titulo ?? entrada.Ubicacion;

    /// <summary>Abre el respaldo si lo hay y es de fiar. Si no, explica por qué y devuelve null.</summary>
    public static Respaldo? Abrir(string siNoHay, out Resultado resultado)
    {
        resultado = Resultado.NoSeHaHecho;
        if (CarpetaDatos.Problema is string problema)
        {
            Consola.Error(problema); // Un respaldo que ha podido escribir otra cuenta no es de fiar.
            return null;
        }
        if (!Respaldo.Existe)
        {
            Consola.Aviso(siNoHay);
            resultado = Resultado.Correcto;
            return null;
        }
        try
        {
            return Respaldo.AbrirOCrear();
        }
        catch (RespaldoInutilizableException e)
        {
            Consola.Error(e.Message);
            return null;
        }
    }

    private static Resultado PedirYRestaurar(Respaldo respaldo, IReadOnlyList<EntradaRespaldo> entradas,
        ILookup<string, Conocido> conocidos, string pregunta)
    {
        if (Motor.Simulacion)
        {
            Consola.Aviso(AvisoDeSimulacion);
            return Resultado.Correcto;
        }
        if (!Consola.Confirmar(pregunta, sinNadie: true))
        {
            Consola.Linea("  No se ha cambiado nada.");
            return Resultado.NoSeHaHecho;
        }
        return RestaurarElegidas(respaldo, entradas, conocidos);
    }

    /// <summary>Lo que hacen R, H y la ventana después del «sí»: devolver esas entradas a su sitio y contar cómo ha ido.</summary>
    /// <param name="respaldo">El respaldo recién abierto del que salen <paramref name="entradas"/>.</param>
    internal static Resultado RestaurarElegidas(Respaldo respaldo, IReadOnlyList<EntradaRespaldo> entradas,
        ILookup<string, Conocido> conocidos)
    {
        if (Motor.Simulacion)
        {
            Consola.Aviso(AvisoDeSimulacion);
            return Resultado.Correcto;
        }

        Bitacora.Escribir($"--- Revertir ({entradas.Count} de {respaldo.Entradas.Count}) ---");
        Consola.Seccion("Revirtiendo");
        (int restaurados, int pendientes) = Restaurar(respaldo, entradas, entrada => conocidos.ParaDeshacer(entrada)?.Cambio);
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
        if (restaurados == 0)
        {
            Consola.Bien("No había nada que devolver a su sitio.");
            return Resultado.Correcto;
        }
        Consola.Bien($"Ajustes devueltos a su estado original y comprobados uno a uno: {restaurados}.");
        Consola.Parrafo("Reinicia el equipo para que todo haga efecto.");
        return Resultado.Correcto;
    }

    /// <summary>Restaura en orden inverso y comprueba cada valor. Lo que falle se queda en el respaldo.</summary>
    /// <param name="buscar">Da el cambio que corresponde a una entrada, o null si no se reconoce.</param>
    public static (int Restaurados, int Pendientes) Restaurar(Respaldo respaldo, IReadOnlyList<EntradaRespaldo> entradas,
        Func<EntradaRespaldo, Cambio?> buscar)
    {
        int restaurados = 0, pendientes = 0;
        EntradaRespaldo[] elegidas = entradas.Reverse().ToArray(); // Copia: la lista del respaldo se va vaciando.
        foreach (EntradaRespaldo original in elegidas)
        {
            Cambio? cambio = buscar(original);
            string? impedimento = Impedimento(respaldo, original, cambio);
            if (cambio is null || impedimento is not null)
            {
                pendientes++;
                Consola.Linea($"    [X]  {original.Ubicacion}: {impedimento}", ConsoleColor.Red);
                Bitacora.Escribir($"NO SE REVIERTE  {original.Ubicacion}: {impedimento}");
                continue;
            }

            try
            {
                if (MotivoParaDejarlo(original, cambio) is string motivo)
                {
                    respaldo.Quitar(original);
                    Consola.Linea($"    [--] {cambio.Ubicacion}: {motivo}", ConsoleColor.DarkGray);
                    Bitacora.Escribir($"SE DEJA  {cambio.Ubicacion}: {motivo}. Valor original: {cambio.Describir(original)}");
                    continue;
                }
                // Si antes no existía nada, aún puede quedar vacía la carpeta del Registro que creó el programa.
                if (!original.Existia || !cambio.DesaparecioDeWindows(cambio.Capturar())) RestaurarYComprobar(cambio, original);
                respaldo.Quitar(original);
                restaurados++;
                Consola.Linea("    [OK] " + cambio.Ubicacion, ConsoleColor.Green);
                Bitacora.Escribir($"REVERTIDO  {cambio.Ubicacion}: {cambio.Describir(original)}");
            }
            catch (Exception e)
            {
                pendientes++;
                Consola.Linea($"    [X]  {cambio.Ubicacion}: {Motor.Explicar(e)}", ConsoleColor.Red);
                Bitacora.Escribir($"FALLO al revertir  {cambio.Ubicacion}: {e.Message}");
            }
        }

        if (respaldo.Entradas.Count == 0) ArchivarRespaldo();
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
    private static string? Impedimento(Respaldo respaldo, EntradaRespaldo original, Cambio? cambio)
    {
        if (cambio is null) return "esta versión del programa no lo reconoce";
        if (Modulo6Almacenamiento.LoNecesitaOtraCuenta(original, respaldo))
            return "lo necesita otra cuenta de Windows que tiene encendido el Sensor: deshazlo antes desde ella";
        return cambio.EsDeUsuario && original.UsuarioSid != Sesion.Actual.Sid && Sesion.Existe(original.UsuarioSid)
            ? "es de otra cuenta de Windows: abre el programa desde ella"
            : null;
    }

    /// <summary>Por qué no hay nada que devolver y basta con olvidar esa entrada, o null si hay que devolverla a su sitio.</summary>
    private static string? MotivoParaDejarlo(EntradaRespaldo original, Cambio cambio)
    {
        if (cambio.EsDeUsuario && !Sesion.Existe(original.UsuarioSid)) return "era de una cuenta que ya no está en este equipo";
        // Si Windows no dejó cambiarlo y ahora está distinto, lo ha cambiado la persona o Windows: no es nuestro.
        return original.Aplicado == false && !cambio.EstaRestaurado(cambio.Capturar(), original)
            ? "no se llegó a cambiar, así que se queda como está"
            : null;
    }

    private static void MostrarVistaPrevia(Respaldo respaldo, IReadOnlyList<EntradaRespaldo> entradas, ILookup<string, Conocido> conocidos)
    {
        foreach (EntradaRespaldo original in entradas)
        {
            Cambio? cambio = conocidos.ParaDeshacer(original)?.Cambio;
            Consola.Linea("    - " + original.Ubicacion);
            Consola.Linea("      " + Destino(respaldo, original, cambio), ConsoleColor.DarkGray);
        }
    }

    private static string Destino(Respaldo respaldo, EntradaRespaldo original, Cambio? cambio)
    {
        string? impedimento = Impedimento(respaldo, original, cambio);
        if (cambio is null || impedimento is not null) return "no se puede: " + impedimento;
        try
        {
            return MotivoParaDejarlo(original, cambio) ?? "volverá a: " + cambio.Describir(original);
        }
        catch (Exception e)
        {
            return $"no se puede leer cómo está ahora ({e.Message})";
        }
    }

    private static void MostrarSinVueltaAtras(Respaldo respaldo)
    {
        if (respaldo.SinVueltaAtras.Count == 0) return;
        Consola.Seccion("Esto no lo puede devolver el programa");
        foreach (string hecho in respaldo.SinVueltaAtras) Consola.Parrafo("- " + hecho, 4, ConsoleColor.DarkGray);
        Consola.Parrafo(Consola.EnVentana
            ? "Las apps se vuelven a instalar desde Microsoft Store: en «Extras», «Reinstalar desde Microsoft Store (T)» abre la página de cada una."
            : "Las apps se vuelven a instalar desde Microsoft Store: la opción T del menú abre la página de cada una.", 4);
    }
}
