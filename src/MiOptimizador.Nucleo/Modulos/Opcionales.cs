using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Ajustes que en unos equipos ayudan y en otros empeoran. No están en ningún perfil: solo se ponen desde su propia opción
/// del menú, preguntando por cada uno.
/// </summary>
internal static class Opcionales
{
    public const int Numero = 8;

    public static List<Ajuste> Ajustes() =>
    [
        new Ajuste
        {
            Modulo = Numero,
            Titulo = "Desactivar SysMain (precarga de apps en la memoria)",
            Explicacion = "Windows deja de adivinar qué apps vas a abrir y de cargarlas antes de tiempo.",
            Ganas = "No hay precargas ni picos de uso del disco al 100 %, algo que se nota en discos lentos o con poca RAM.",
            Pierdes = "En un SSD rápido y en buen estado no suele acelerar nada, y tus apps habituales pueden tardar unas " +
                "décimas más la primera vez (o varios segundos en un equipo muy justo). Además, mientras esté apagado Windows " +
                "tampoco comprime la memoria, así que la RAM se llena antes.",
            Fuente = "Servicio «SysMain» (antes Superfetch). Sale en la página de Microsoft «Optimizing Windows 10, Build " +
                "2004, for a Virtual Desktop role».",
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Pregunta = _ => "SysMain (antes Superfetch) carga en la RAM las apps que sueles abrir. " +
                "GANAS: no hay precargas ni picos de uso del disco al 100 %, algo que se nota en discos lentos o con poca RAM. " +
                "PIERDES: en un SSD rápido y en buen estado no suele acelerar nada, y tus apps habituales pueden tardar unas " +
                "décimas más la primera vez (o varios segundos en un equipo muy justo). Además, mientras esté apagado Windows " +
                "tampoco comprime la memoria, así que la RAM se llena antes. Si tienes un SSD y 16 GB o más, contesta N.",
            Cambios = [new CambioServicio("SysMain")],
        },
        new Ajuste
        {
            Modulo = Numero,
            Titulo = "Desactivar Prefetch (EnablePrefetcher = 0)",
            Explicacion = "Le pide a Windows que no apunte qué archivos usa cada app al abrirse.",
            Ganas = "Muy poco: algunas escrituras menos en el disco. Además, hay quien ha comprobado que las versiones nuevas " +
                "de Windows siguen tomando notas mientras SysMain esté en marcha, así que por sí solo puede no hacer nada.",
            Pierdes = "Las apps y el arranque pueden tardar más, sobre todo con un disco HDD.",
            Fuente = "Valor «EnablePrefetcher» de la documentación antigua de Microsoft para Windows Embedded («Disable " +
                "Prefetch»).",
            Perfiles = Perfil.Ninguno,
            Reinicio = true,
            Pregunta = _ => "Con esas notas, Windows abre las apps y arranca más rápido. " +
                "GANAS: muy poco, algunas escrituras menos en el disco. Además, hay quien ha comprobado que las versiones nuevas " +
                "de Windows siguen tomando notas mientras SysMain esté en marcha, así que por sí solo puede no hacer nada. " +
                "PIERDES: las apps y el arranque pueden tardar más, sobre todo con un disco HDD. Si dudas, contesta N.",
            Cambios =
            [
                Hacer.EnEquipo(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters",
                    "EnablePrefetcher", 0),
            ],
        },
    ];

    public static void Menu(Equipo equipo)
    {
        Consola.Titulo(Catalogo.NombreDelModulo(Numero));
        Consola.Parrafo("Circulan mucho por Internet, pero no siempre ayudan: lee qué ganas y qué pierdes con cada uno. " +
            "Ninguno se pone si no contestas que sí, y los dos se pueden deshacer con H o con R.");
        Consola.Parrafo("Una actualización de Windows puede volver a encenderlos. El programa no se queda vigilando, porque " +
            "gastaría memoria: la opción U los revisa cuando tú quieras y te ofrece volver a apagarlos.");
        Motor.Ejecutar("AJUSTES DE RIESGO, UNO POR UNO", Ajustes(), [], equipo);
    }
}
