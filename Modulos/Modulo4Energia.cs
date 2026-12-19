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
            Perfiles = Perfil.Gaming,
            Cambios = [Hacer.EnEquipo(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 0x26)],
        },
        new Ajuste
        {
            Modulo = 4,
            Titulo = "Usar el plan de energía de más rendimiento",
            Explicacion = "El procesador se mantiene a más velocidad. Gasta más electricidad y calienta más.",
            Perfiles = Perfil.Gaming,
            Pregunta = AvisoDelPlan,
            Cambios = [new CambioPlanEnergia(maximo: !equipo.TieneBateria)],
        },
        new Ajuste
        {
            Modulo = 4,
            Titulo = "Evitar que Windows frene programas para ahorrar energía",
            Explicacion = "Todos los programas pueden usar el procesador a plena velocidad, también los de segundo plano.",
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
            Perfiles = Perfil.Gaming,
            Reinicio = true,
            Bloqueo = e => e.Tiene16GbOMas
                ? null
                : $"bloqueado: tienes {e.RamInstaladaGb:0.#} GB de RAM y hacen falta 16 GB o más. Con menos, Windows usaría el disco y todo iría más lento",
            Pregunta = _ => "Windows comprime la memoria que no usas para que quepa más. Sin compresión el procesador trabaja " +
                "un poco menos, pero la RAM se llena antes. No hay mediciones claras de que mejore los juegos.",
            Cambios = [new CambioCompresionMemoria()],
        },
    ];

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
