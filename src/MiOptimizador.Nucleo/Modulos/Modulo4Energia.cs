using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Módulo 4: energía y rapidez de respuesta, adaptado a lo que tiene cada equipo.</summary>
internal static class Modulo4Energia
{
    private const string Inicio = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize";

    public static List<Ajuste> Ajustes(Equipo equipo) =>
    [
        new Ajuste
        {
            Modulo = 4,
            Titulo = "Abrir antes las apps de inicio",
            Explicacion = "Quita la espera que Windows pone a las apps que arrancan con él. A cambio, el escritorio puede tardar algo más en responder.",
            Ganas = "Quita la espera que Windows pone a las apps que arrancan con él.",
            Pierdes = "El escritorio puede tardar algo más en responder.",
            Fuente = "Sin página oficial de Microsoft para estos valores (clave «Serialize» del Explorador).",
            Perfiles = Perfil.Ambos,
            Reinicio = true,
            Cambios =
            [
                Hacer.EnUsuario(Inicio, "StartupDelayInMSec", 0),
                // Las versiones nuevas de Windows esperan además a que el equipo esté tranquilo.
                Hacer.EnUsuario(Inicio, "WaitForIdleState", 0),
            ],
        },
        new Ajuste
        {
            Modulo = 4,
            Titulo = "Dar prioridad al programa que estás usando",
            Explicacion = "Windows 11 ya viene ajustado casi igual de fábrica, así que no esperes notar diferencia.",
            Ganas = "El programa que estás usando recibe algo más de tiempo de procesador que los de fondo.",
            Pierdes = "Nada, pero tampoco esperes notar diferencia: Windows 11 ya viene ajustado casi igual de fábrica.",
            Fuente = "Valor «Win32PrioritySeparation» de la documentación antigua de Microsoft (es el ajuste «Programas» de " +
                "Opciones de rendimiento > Opciones avanzadas).",
            Perfiles = Perfil.Gaming,
            Cambios = [Hacer.EnEquipo(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 0x26)],
        },
        new Ajuste
        {
            Modulo = 4,
            Titulo = "Usar el plan de energía de más rendimiento",
            Explicacion = "El procesador se mantiene a más velocidad. Gasta más electricidad y calienta más.",
            Ganas = "El procesador se mantiene a más velocidad.",
            Pierdes = "Gasta más electricidad y calienta más.",
            Fuente = "Planes de energía de Windows («Alto rendimiento» y «Máximo rendimiento»). Página de Microsoft: " +
                "«Powercfg command-line options».",
            Perfiles = Perfil.Gaming,
            Bloqueo = e => UsaModosDeEnergia(e)
                ? "tu portátil usa el reposo moderno (S0), pensado para el plan Equilibrado. En su lugar se usa el modo de " +
                    "energía «Mejor rendimiento»"
                : null,
            Pregunta = AvisoDelPlan,
            Cambios = [new CambioPlanEnergia(maximo: !equipo.TieneBateria)],
        },
        new Ajuste
        {
            Modulo = 4,
            Titulo = "Modo de energía «Mejor rendimiento» con el portátil enchufado",
            Explicacion = "Es el mismo interruptor de Configuración > Sistema > Energía. Con la batería no cambia nada.",
            Ganas = "Con el cargador puesto, el portátil irá a más velocidad.",
            Pierdes = "Se calentará más y hará más ruido. Con la batería seguirá gastando lo mismo que ahora.",
            Fuente = "Página de Microsoft «Customize the Windows performance power slider» (modo «Best Performance»).",
            Perfiles = Perfil.Gaming,
            Bloqueo = e => !UsaModosDeEnergia(e) ? "es solo para portátiles con reposo moderno (S0)"
                : CambioPlanEnergia.AnulaElModoDeEnergia(Plataforma.Energia.PlanActivo())
                    ? "Windows no le hace caso con el plan de energía que tienes puesto. Vuelve antes al plan Equilibrado"
                : null,
            Pregunta = _ => "Con el cargador puesto, el portátil irá a más velocidad, pero se calentará más y hará más ruido. " +
                "Con la batería seguirá gastando lo mismo que ahora.",
            Cambios = [new CambioModoEnergia()],
        },
        new Ajuste
        {
            Modulo = 4,
            Titulo = "Evitar que Windows frene programas para ahorrar energía",
            Explicacion = "Todos los programas pueden usar el procesador a plena velocidad, también los de segundo plano.",
            Ganas = "Todos los programas pueden usar el procesador a plena velocidad, también los de segundo plano.",
            Pierdes = "Gasta algo más de electricidad. Con batería, durará menos y se calentará más.",
            Fuente = "Directiva «Turn off Power Throttling» (Policy CSP - ADMX_Power).",
            Perfiles = Perfil.Gaming,
            Reinicio = true,
            Pregunta = e => e.TieneBateria
                ? "Tu equipo tiene batería: con esto durará menos y se calentará más. Recomendado solo si siempre lo usas enchufado."
                : null,
            Cambios = [Hacer.EnEquipo(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1)],
        },
        new Ajuste
        {
            Modulo = 4,
            Titulo = "Desactivar la compresión de memoria",
            Explicacion = "Windows deja de comprimir la memoria que no se usa. La RAM se llena antes.",
            Ganas = "Sin compresión el procesador trabaja un poco menos.",
            Pierdes = "La RAM se llena antes. No hay mediciones claras de que mejore los juegos.",
            Fuente = "Página de Microsoft «Disable-MMAgent» (opción -MemoryCompression).",
            Perfiles = Perfil.Gaming,
            Reinicio = true,
            Bloqueo = e => CambioCompresionMemoria.SysMainEstaParado()
                ? "con el servicio SysMain apagado, Windows ya no comprime la memoria"
                : e.Tiene16GbOMas ? null
                : $"bloqueado: tienes {e.RamInstaladaGb:0.#} GB de RAM y hacen falta 16 GB o más. Con menos, Windows usaría el disco y todo iría más lento",
            Pregunta = _ => "Windows comprime la memoria que no usas para que quepa más. Sin compresión el procesador trabaja " +
                "un poco menos, pero la RAM se llena antes. No hay mediciones claras de que mejore los juegos.",
            Cambios = [new CambioCompresionMemoria()],
        },
    ];

    /// <summary>Los portátiles con reposo moderno trabajan con el plan Equilibrado y, encima, un modo de energía.</summary>
    private static bool UsaModosDeEnergia(Equipo equipo) =>
        equipo is { ModernStandby: true, TieneBateria: true } && Plataforma.Energia.ModoEnchufado() is not null;

    private static string? AvisoDelPlan(Equipo equipo)
    {
        var avisos = new List<string>();
        if (equipo.TieneBateria)
            avisos.Add("Tu equipo tiene batería: durará menos y se calentará más.");
        if (equipo.ModernStandby)
            avisos.Add("Tu equipo usa el reposo moderno (S0), pensado para el plan Equilibrado: con otro plan puede gastar más en reposo o no notarse ninguna mejora.");
        if (equipo.EsX3dDeDosBloques)
            avisos.Add("Tu procesador X3D tiene dos bloques y solo uno lleva la memoria extra para juegos. Para que Windows elija el bueno se recomienda el plan Equilibrado, así que este cambio puede empeorar los juegos.");
        return avisos.Count == 0 ? null : string.Join(" ", avisos);
    }
}
