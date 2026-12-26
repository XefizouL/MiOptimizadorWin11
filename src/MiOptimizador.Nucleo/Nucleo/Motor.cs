using System.Security;
using MiOptimizadorWin11.Modulos;

namespace MiOptimizadorWin11.Nucleo;

internal sealed record Pendiente(Cambio Cambio, EntradaRespaldo Actual);

/// <summary>
/// Lleva cada perfil o módulo por los mismos pasos: leer, preguntar lo que tiene impacto, enseñar la vista previa,
/// pedir el sí, crear el punto de restauración, guardar el respaldo y, solo entonces, cambiar algo.
/// </summary>
internal static class Motor
{
    /// <summary>true cuando ya hay punto de restauración en esta sesión, o la persona ha aceptado seguir sin él.</summary>
    public static bool PuntoResuelto { get; set; }

    /// <summary>En simulación se hace todo menos escribir.</summary>
    public static bool Simulacion { get; set; }

    /// <param name="YaPuestos">Lo que ya estaba como se quiere: no se toca.</param>
    private sealed record AjusteListo(Ajuste Ajuste, List<Pendiente> Pendientes, List<Pendiente> YaPuestos);

    private sealed record AccionLista(Accion Accion, List<string> Detalle);

    /// <summary>
    /// Lee cómo está el equipo y devuelve lo que haría la operación. No enseña nada, no pregunta nada y no cambia nada:
    /// solo apunta en el registro de actividad que empieza. Lee Windows, así que se llama en el hilo del motor.
    /// </summary>
    public static Plan Preparar(string nombre, IReadOnlyList<Ajuste> ajustes, IReadOnlyList<Accion> acciones, Equipo equipo)
    {
        Bitacora.Escribir($"--- {nombre}{(Simulacion ? " (simulación)" : "")} ---");
        var notas = new List<string>();
        List<AjusteListo> listos = PrepararAjustes(ajustes, equipo, notas);
        List<AccionLista> limpiezas = PrepararAcciones(acciones, notas);
        return new Plan(
            nombre,
            equipo,
            listos.Where(a => a.Pendientes.Count > 0).Select(a => new AjustePrevisto(
                a.Ajuste,
                a.Ajuste.Pregunta(equipo),
                a.Pendientes.ConvertAll(p => new CambioPrevisto(
                    p.Cambio.Ubicacion, p.Cambio.Describir(p.Actual), p.Cambio.DescribirObjetivo(p.Actual))),
                a.Pendientes,
                a.YaPuestos)).ToList(),
            limpiezas.ConvertAll(l => new LimpiezaPrevista(l.Accion, l.Detalle)),
            listos.Where(a => a.Pendientes.Count == 0).SelectMany(a => a.YaPuestos).ToList(),
            notas,
            DateTime.Now);
    }

    /// <summary>La operación entera en la consola: leer, preguntar lo que tiene impacto, vista previa, el sí y aplicar.</summary>
    public static Resultado Ejecutar(string nombre, IReadOnlyList<Ajuste> ajustes, IReadOnlyList<Accion> acciones, Equipo equipo)
    {
        Consola.Titulo(nombre + (Simulacion ? "  (SIMULACIÓN)" : ""));
        Consola.Linea("  Leyendo cómo está ahora tu equipo. Puede tardar unos segundos...", ConsoleColor.DarkGray);
        Plan plan = Preparar(nombre, ajustes, acciones, equipo);

        if (plan.Notas.Count > 0)
        {
            Consola.Seccion("No hace falta tocar o no se puede en este equipo");
            foreach (string nota in plan.Notas) Consola.Parrafo("- " + nota, 4, ConsoleColor.DarkGray);
        }

        // Se pregunta en el mismo orden de siempre: primero los ajustes, después las limpiezas.
        List<AjustePrevisto> elegidos = plan.Ajustes.Where(a => EstaAceptado(a.Titulo, a.Pregunta, [])).ToList();
        List<LimpiezaPrevista> limpiezas = plan.Limpiezas.Where(l => EstaAceptado(l.Titulo, l.Accion.Pregunta, l.Detalle)).ToList();
        if (elegidos.Count == 0 && limpiezas.Count == 0) return NadaQueCambiar(plan.YaPuestos);

        MostrarVistaPrevia(elegidos, limpiezas);
        string total = Total(elegidos, limpiezas);
        Consola.Linea();

        if (Simulacion) return TerminarSimulacion(total);
        if (MotivoParaNoCambiar(equipo) is string motivo)
        {
            Consola.Error(motivo);
            return Resultado.NoSeHaHecho;
        }
        if (!Consola.Confirmar($"¿Aplico ahora {total}?", sinNadie: true))
        {
            Consola.Linea("  No se ha cambiado nada.");
            return Resultado.NoSeHaHecho;
        }
        return AplicarPlan(plan, elegidos, limpiezas);
    }

    /// <summary>
    /// Lo que pasa después del «sí»: punto de restauración (puede preguntar por él), respaldo, cambios y limpiezas. La
    /// ventana llama aquí con lo que ha marcado la persona; la consola, después de «¿Aplico ahora…?». En simulación solo
    /// cuenta lo que habría hecho.
    /// </summary>
    /// <param name="elegidos">Ajustes de <paramref name="plan"/> que se aplican, en el orden del plan.</param>
    /// <param name="limpiezas">Limpiezas de <paramref name="plan"/> que se hacen, en el orden del plan.</param>
    public static Resultado AplicarPlan(Plan plan, IReadOnlyCollection<AjustePrevisto> elegidos,
        IReadOnlyCollection<LimpiezaPrevista> limpiezas)
    {
        List<Pendiente> yaPuestos = [.. plan.YaPuestos, .. elegidos.SelectMany(a => a.YaPuestos)];
        if (elegidos.Count == 0 && limpiezas.Count == 0) return NadaQueCambiar(yaPuestos);
        if (Simulacion) return TerminarSimulacion(Total(elegidos, limpiezas));
        if (MotivoParaNoCambiar(plan.Equipo) is string motivo)
        {
            Consola.Error(motivo);
            return Resultado.NoSeHaHecho;
        }

        List<Pendiente> pendientes = elegidos.SelectMany(a => a.Pendientes).ToList();
        List<AccionLista> acciones = limpiezas.Select(l => new AccionLista(l.Accion, [.. l.Detalle])).ToList();
        Resultado resultado = Realizar(pendientes, acciones, reinicio: elegidos.Any(a => a.Ajuste.Reinicio));
        if (resultado != Resultado.NoSeHaHecho) AnotarElegidos(yaPuestos);
        return resultado;
    }

    /// <summary>«3 cambios y 1 limpieza»: el mismo texto de «¿Aplico ahora …?».</summary>
    public static string Total(IReadOnlyCollection<AjustePrevisto> ajustes, IReadOnlyCollection<LimpiezaPrevista> limpiezas) =>
        $"{Contar(ajustes.Sum(a => a.Pendientes.Count), "cambio")} y {Contar(limpiezas.Count, "limpieza")}";

    /// <summary>No se ha elegido nada pendiente: solo se apunta lo que ya estaba puesto.</summary>
    internal static Resultado NadaQueCambiar(IReadOnlyList<Pendiente> yaPuestos)
    {
        AnotarElegidos(yaPuestos);
        Consola.Linea();
        Consola.Bien("No queda nada por cambiar.");
        return Resultado.Correcto;
    }

    /// <summary>El final de una simulación: cuenta lo que se habría hecho, sin escribir nada.</summary>
    /// <param name="total">El texto de <see cref="Total"/>.</param>
    internal static Resultado TerminarSimulacion(string total)
    {
        Consola.Aviso($"SIMULACIÓN: se habrían hecho {total}, pero no se ha escrito nada.");
        if (!Consola.Desatendida)
            Consola.Parrafo(Consola.EnVentana
                ? "Para aplicarlo de verdad, apaga «Modo simulación» arriba en la ventana y repite."
                : "Para aplicarlo de verdad, vuelve al menú, pulsa S para apagar la simulación y repite.");
        Bitacora.Escribir($"Simulación terminada: {total} sin aplicar.");
        return Resultado.Correcto;
    }

    private static void AnotarElegidos(IReadOnlyList<Pendiente> yaPuestos)
    {
        if (Simulacion || CarpetaDatos.Problema is not null || !Respaldo.Existe) return;
        try
        {
            Respaldo.AbrirOCrear().AnotarElegidos(yaPuestos);
        }
        catch (Exception e) when (e is RespaldoInutilizableException or IOException or UnauthorizedAccessException)
        {
            Bitacora.Escribir("No se pudo apuntar lo elegido en el respaldo: " + e.Message);
        }
    }

    /// <summary>Vuelve a poner cambios que ya se aplicaron una vez y se han perdido. La persona ya ha dicho que sí.</summary>
    public static Resultado Reponer(List<Pendiente> pendientes, Equipo equipo, bool reinicio)
    {
        if (MotivoParaNoCambiar(equipo) is not string motivo) return Realizar(pendientes, [], reinicio);
        Consola.Error(motivo);
        return Resultado.NoSeHaHecho;
    }

    /// <summary>El único camino por el que se escribe: punto de restauración, respaldo y, solo entonces, los cambios.</summary>
    private static Resultado Realizar(List<Pendiente> pendientes, List<AccionLista> limpiezas, bool reinicio)
    {
        Respaldo respaldo;
        try
        {
            respaldo = Respaldo.AbrirOCrear();
            // Vaciar la caché de DNS o repasar el SSD no cambia ningún ajuste. Si solo queda eso, un punto más no protege de
            // nada, y Windows borra los más antiguos cuando se queda sin sitio.
            bool hayAlgoQueProteger = pendientes.Count > 0 || limpiezas.Exists(l => l.Accion.SinVueltaAtras);
            if (hayAlgoQueProteger && !AsegurarPuntoDeRestauracion())
            {
                Consola.Linea("  Cancelado. No se ha cambiado nada.");
                return Resultado.NoSeHaHecho;
            }
            if (hayAlgoQueProteger) respaldo.GuardarOriginales(pendientes.Select(p => p.Actual));
        }
        catch (Exception e) when (e is RespaldoInutilizableException or IOException or UnauthorizedAccessException)
        {
            Consola.Error(e.Message);
            Consola.Linea("  Sin respaldo no se cambia nada.");
            Bitacora.Escribir("No se pudo guardar el respaldo: " + e.Message);
            return Resultado.NoSeHaHecho;
        }

        Consola.Seccion("Aplicando");
        (int hechos, int fallidos) = Aplicar(pendientes, respaldo);
        fallidos += HacerLimpiezas(limpiezas, respaldo);

        Consola.Linea();
        Consola.Bien($"Terminado. Cambios aplicados y comprobados: {hechos}.");
        if (fallidos > 0) Consola.Aviso($"No se ha podido hacer: {fallidos}. El motivo de cada cosa está arriba, en rojo.");
        if (hechos > 0)
        {
            Consola.Parrafo($"El estado de antes está en {Rutas.ArchivoRespaldo}. No lo borres: hace falta para revertir.");
        }
        if (hechos > 0 && reinicio)
            Consola.Aviso("Reinicia el equipo cuando te venga bien para que todo haga efecto.");
        Bitacora.Escribir($"Terminado: {hechos} aplicados, {fallidos} fallidos.");
        return fallidos > 0 ? Resultado.ConAvisos : Resultado.Correcto;
    }

    private static string Contar(int cuantos, string que) => cuantos == 1 ? $"1 {que}" : $"{cuantos} {que}s";

    /// <summary>Aplica los cambios uno a uno. Si uno falla, sigue con los demás. El respaldo ya debe estar guardado.</summary>
    public static (int Hechos, int Fallidos) Aplicar(IReadOnlyList<Pendiente> pendientes, Respaldo respaldo)
    {
        if (pendientes.Count == 0) return (0, 0);
        var resultados = new List<(Pendiente Pendiente, bool? Aplicado)>();
        foreach (Pendiente pendiente in pendientes)
        {
            (Cambio cambio, EntradaRespaldo actual) = pendiente;
            string detalle = $"{cambio.Ubicacion}: {cambio.Describir(actual)} → {cambio.DescribirObjetivo(actual)}";
            try
            {
                cambio.Aplicar(actual);
                if (!cambio.YaAplicado(cambio.Capturar()))
                    throw new InvalidOperationException("Windows no ha guardado el cambio");
                resultados.Add((pendiente, true));
                Consola.Linea("    [OK] " + cambio.Ubicacion, ConsoleColor.Green);
                Bitacora.Escribir("HECHO  " + detalle);
            }
            catch (Exception e)
            {
                resultados.Add((pendiente, SigueIgual(cambio, actual) ? false : null));
                Consola.Linea($"    [X]  {cambio.Ubicacion}: {Explicar(e)}", ConsoleColor.Red);
                Bitacora.Escribir($"FALLO  {detalle}: {e.Message}");
            }
        }

        try
        {
            respaldo.AnotarResultados(resultados);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Los originales ya estaban guardados: se puede revertir igual. Solo se pierde el dato para revisar después.
            Bitacora.Escribir("No se pudo apuntar el resultado en el respaldo: " + e.Message);
        }
        int hechos = resultados.Count(r => r.Aplicado == true);
        return (hechos, resultados.Count - hechos);
    }

    /// <summary>Un cambio puede dar error y aun así haber hecho una parte. Solo si está igual que antes no hay nada que devolver.</summary>
    private static bool SigueIgual(Cambio cambio, EntradaRespaldo antes)
    {
        try
        {
            return cambio.EstaRestaurado(cambio.Capturar(), antes);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>El error en palabras sencillas. Windows 11 impide que otros programas cambien algunos ajustes suyos.</summary>
    public static string Explicar(Exception e) => e is UnauthorizedAccessException or SecurityException
        ? "Windows protege este ajuste y no deja que otros programas lo cambien"
        : e.Message;

    private static int HacerLimpiezas(List<AccionLista> limpiezas, Respaldo respaldo)
    {
        int fallidas = 0;
        foreach (AccionLista limpieza in limpiezas)
        {
            Accion accion = limpieza.Accion;
            Consola.Linea($"    {accion.Titulo}...", ConsoleColor.DarkGray);
            try
            {
                string resultado = accion.Ejecutar();
                Consola.Linea($"    [OK] {accion.Titulo}: {resultado}", ConsoleColor.Green);
                Bitacora.Escribir($"HECHO  {accion.Titulo}: {resultado}");
                if (accion.SinVueltaAtras) respaldo.AnotarSinVueltaAtras($"{accion.Titulo}: {resultado}");
            }
            catch (Exception e)
            {
                fallidas++;
                Consola.Linea($"    [X]  {accion.Titulo}: {e.Message}", ConsoleColor.Red);
                Bitacora.Escribir($"FALLO  {accion.Titulo}: {e.Message}");
            }
        }
        return fallidas;
    }

    /// <summary>Lee el estado de cada cosa y separa lo que hay que cambiar en este equipo de lo que ya está puesto.</summary>
    private static List<AjusteListo> PrepararAjustes(IReadOnlyList<Ajuste> ajustes, Equipo equipo, List<string> notas)
    {
        var listos = new List<AjusteListo>();
        foreach (Ajuste ajuste in ajustes)
        {
            string? motivo;
            try
            {
                motivo = ajuste.Bloqueo(equipo);
            }
            catch (Exception e)
            {
                motivo = $"no se puede saber si conviene, así que no se toca ({e.Message})";
            }
            if (motivo is not null)
            {
                notas.Add($"{ajuste.Titulo}: {motivo}");
                continue;
            }

            var pendientes = new List<Pendiente>();
            var yaPuestos = new List<Pendiente>();
            int ilegibles = 0;
            foreach (Cambio cambio in ajuste.Cambios)
            {
                try
                {
                    EntradaRespaldo actual = cambio.Capturar();
                    if (!cambio.ExisteAqui(actual)) continue;
                    (cambio.YaAplicado(actual) ? yaPuestos : pendientes).Add(new Pendiente(cambio, actual));
                }
                catch (Exception e)
                {
                    ilegibles++;
                    notas.Add($"{cambio.Ubicacion}: no se puede leer, así que no se toca ({e.Message})");
                }
            }

            if (pendientes.Count + yaPuestos.Count > 0) listos.Add(new AjusteListo(ajuste, pendientes, yaPuestos));
            if (pendientes.Count > 0) continue;
            if (yaPuestos.Count > 0) notas.Add($"{ajuste.Titulo}: ya está así");
            else if (ilegibles == 0) notas.Add($"{ajuste.Titulo}: no existe o no está disponible en este equipo");
        }
        return listos;
    }

    private static List<AccionLista> PrepararAcciones(IReadOnlyList<Accion> acciones, List<string> notas)
    {
        var listas = new List<AccionLista>();
        foreach (Accion accion in acciones)
        {
            try
            {
                List<string> detalle = accion.Preparar();
                if (detalle.Count > 0) listas.Add(new AccionLista(accion, detalle));
                else notas.Add($"{accion.Titulo}: no hace falta en este equipo");
            }
            catch (Exception e)
            {
                notas.Add($"{accion.Titulo}: no se puede preparar ({e.Message})");
            }
        }
        return listas;
    }

    private static bool EstaAceptado(string titulo, string? pregunta, IReadOnlyList<string> detalle)
    {
        if (pregunta is null) return true;
        Consola.Seccion("¿Lo quieres? " + titulo);
        Consola.Parrafo(pregunta, 4);
        foreach (string linea in detalle) Consola.Parrafo("- " + linea, 4, ConsoleColor.Cyan);
        return Consola.Confirmar("¿Lo incluyo?", sinNadie: false);
    }

    private static void MostrarVistaPrevia(IReadOnlyList<AjustePrevisto> ajustes, IReadOnlyList<LimpiezaPrevista> limpiezas)
    {
        Consola.Titulo("VISTA PREVIA: lo que cambiaría en tu equipo");
        int modulo = 0;
        foreach (AjustePrevisto previsto in ajustes)
        {
            Ajuste ajuste = previsto.Ajuste;
            if (ajuste.Modulo != modulo)
            {
                modulo = ajuste.Modulo;
                Consola.Seccion(Catalogo.NombreDelModulo(modulo));
            }
            Consola.Linea("    " + ajuste.Titulo, ConsoleColor.Cyan);
            Consola.Parrafo(ajuste.Explicacion, 6);
            foreach (CambioPrevisto cambio in previsto.Cambios)
            {
                Consola.Linea("      - " + cambio.Ubicacion, ConsoleColor.DarkGray);
                Consola.Linea($"        ahora: {cambio.Ahora}   →   quedará: {cambio.Quedara}", ConsoleColor.DarkGray);
            }
        }

        if (limpiezas.Count == 0) return;
        Consola.Seccion("Limpiezas");
        foreach (LimpiezaPrevista limpieza in limpiezas)
        {
            Consola.Linea("    " + limpieza.Titulo + (limpieza.Accion.SinVueltaAtras ? "  (no se puede deshacer)" : ""),
                ConsoleColor.Cyan);
            foreach (string linea in limpieza.Detalle) Consola.Linea("      - " + linea, ConsoleColor.DarkGray);
        }
    }

    /// <summary>Por qué no se puede cambiar nada en este equipo, o null si se puede. La ventana lo usa para no ofrecer «Aplicar».</summary>
    internal static string? MotivoParaNoCambiar(Equipo equipo)
    {
        if (!equipo.EsWindows11) return "Este programa solo hace cambios en Windows 11.";
        return CarpetaDatos.Problema; // Sin carpeta no hay respaldo, y sin respaldo no se cambia nada.
    }

    /// <summary>
    /// Crea un punto de restauración la primera vez que se va a escribir algo en esta sesión. Si Windows no deja, mira por
    /// qué sin cambiar nada, lo explica y deja elegir: arreglarlo y volver a intentarlo, o seguir solo con el respaldo.
    /// </summary>
    /// <returns>false si la persona prefiere no seguir, o si no hay nadie delante y no se ha podido crear.</returns>
    private static bool AsegurarPuntoDeRestauracion()
    {
        if (PuntoResuelto) return true;
        Consola.Linea("  Creando un punto de restauración de Windows. Puede tardar un minuto...", ConsoleColor.DarkGray);

        FalloDeWindows? fallo = PuntoRestauracion.Crear();
        while (fallo is not null)
        {
            DiagnosticoDelPunto diagnostico = PuntoRestauracion.Diagnosticar();
            Bitacora.Escribir($"Punto de restauración no creado: {fallo}. {diagnostico.ParaElRegistro()}");
            AvisoDelPunto.Explicar(fallo, diagnostico);

            switch (Consola.Desatendida ? AvisoDelPunto.SinNadie(diagnostico) : AvisoDelPunto.Elegir(diagnostico))
            {
                case QueHacerSinPunto.Encender:
                    Bitacora.Escribir($"Se enciende la Protección del sistema en el disco {diagnostico.Disco}:");
                    Consola.Linea($"  Encendiendo la Protección del sistema en el disco {diagnostico.Disco}: y creando el punto...",
                        ConsoleColor.DarkGray);
                    fallo = PuntoRestauracion.ActivarProteccion() ?? PuntoRestauracion.Crear();
                    if (fallo is not null && Consola.Desatendida)
                    {
                        Bitacora.Escribir("Tampoco ha funcionado: " + fallo);
                        Consola.Aviso($"Tampoco ha funcionado. Lo que dice Windows: «{fallo}».");
                        return false;
                    }
                    break;
                case QueHacerSinPunto.Reintentar:
                    Consola.Linea("  Intentándolo otra vez...", ConsoleColor.DarkGray);
                    fallo = PuntoRestauracion.Crear();
                    break;
                case QueHacerSinPunto.SeguirSinPunto:
                    Bitacora.Escribir("Se sigue sin punto de restauración, solo con el respaldo.");
                    Consola.Linea("  Sigo sin punto de restauración, solo con el respaldo.", ConsoleColor.DarkGray);
                    PuntoResuelto = true;
                    return true;
                default:
                    return false;
            }
        }

        Consola.Bien("Punto de restauración creado: «Antes de MiOptimizadorWin11».");
        Bitacora.Escribir("Punto de restauración creado.");
        PuntoResuelto = true;
        return true;
    }
}
