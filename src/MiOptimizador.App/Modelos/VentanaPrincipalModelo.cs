using System.Reflection;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Servicios;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>Los datos de la franja de arriba de la ventana principal: simulación, tema y versión.</summary>
public sealed class VentanaPrincipalModelo : Observable
{
    public VentanaPrincipalModelo()
    {
        MotorUi.OcupadoCambiado += (_, _) =>
        {
            Avisar(nameof(PuedeCambiarSimulacion));
            Comando.Revisar();
        };
    }

    /// <summary>
    /// Modo simulación: el programa enseña todo lo que haría, pero no cambia nada. Es el mismo interruptor que usa el motor.
    /// </summary>
    public bool Simulacion
    {
        get => Motor.Simulacion;
        set
        {
            if (Motor.Simulacion == value) return;
            Motor.Simulacion = value;
            Bitacora.Escribir(value ? "Simulación encendida." : "Simulación apagada.");
            Avisar(nameof(Simulacion));
        }
    }

    /// <summary>La simulación no se cambia a mitad de un trabajo del motor.</summary>
    public bool PuedeCambiarSimulacion => !MotorUi.Ocupado;

    /// <summary>El tema elegido en la lista: 0 = Automático, 1 = Claro, 2 = Oscuro (el orden de <see cref="ModoTema"/>).</summary>
    public int TemaElegido
    {
        get => (int)Tema.Modo;
        set
        {
            if (value < (int)ModoTema.Sistema || value > (int)ModoTema.Oscuro || value == (int)Tema.Modo) return;
            Tema.Aplicar((ModoTema)value);
            // Se recuerda para la próxima vez (preferencias.json, aparte del respaldo). La autoprueba no lo guarda.
            if (!App.EnAutoprueba) Tema.Recordar((ModoTema)value);
            Avisar(nameof(TemaElegido));
        }
    }

    /// <summary>Por ejemplo, «Versión 2.0.0».</summary>
    public string TextoVersion => "Versión " + VersionDelPrograma;

    /// <summary>Enseña las licencias de las piezas de otros que lleva el programa (botón «Licencias», arriba).</summary>
    public ComandoAsync VerLicencias { get; } = new(ServiciosUi.MostrarLicenciasAsync);

    /// <summary>La versión del programa, sin la marca de compilación que va detrás del «+».</summary>
    public static string VersionDelPrograma { get; } = LeerVersion();

    /// <summary>
    /// Vuelve a leer la simulación y el tema, por si se han cambiado desde fuera de la ventana (como en la autoprueba).
    /// </summary>
    public void Refrescar()
    {
        Avisar(nameof(Simulacion));
        Avisar(nameof(TemaElegido));
    }

    private static string LeerVersion()
    {
        string? version = typeof(VentanaPrincipalModelo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version)) return "2.1.0";
        int mas = version.IndexOf('+');
        return mas > 0 ? version[..mas] : version;
    }
}
