using System.Windows.Threading;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Ventanas;

namespace MiOptimizadorWin11.Ventana.Servicios;

/// <summary>Qué clase de línea es cada una del registro de la ventana de operación: decide su color y su tamaño.</summary>
internal enum TipoLinea
{
    Titulo,
    Seccion,
    Normal,
    /// <summary>Texto de apoyo, en gris.</summary>
    Detalle,
    /// <summary>El nombre de un ajuste o de una limpieza, resaltado.</summary>
    Elemento,
    Bien,
    Aviso,
    Error,
}

/// <summary>
/// Lleva a la ventana de operación lo que el motor escribe y pregunta. El motor trabaja en un hilo de fondo: cada línea
/// se manda a la ventana en el mismo orden en que se escribe, y en las preguntas el hilo del motor se queda parado hasta
/// que la persona contesta en la propia ventana (nunca en una ventana aparte).
/// </summary>
/// <remarks>
/// Solo se usa en la segunda fase de la ventana de operación, cuando el motor hace los cambios. La primera fase, la
/// vista previa de <c>VentanaOperacion.MostrarPlanAsync</c>, no pasa por aquí: el motor lee el equipo con la pantalla
/// silenciosa de <c>MotorUi</c> y la ventana enseña el plan con sus propias casillas.
/// </remarks>
internal sealed class PantallaVentana : IPantalla
{
    private readonly VentanaOperacion _ventana;
    private readonly Dispatcher _ui;
    private readonly bool _automatico;
    private readonly List<(string Tecla, string Texto)> _opciones = [];

    /// <summary>Las opciones ya se han preguntado: la próxima <see cref="Opcion"/> empieza un menú nuevo.</summary>
    private bool _opcionesPreguntadas;

    /// <summary>Texto de <see cref="Escribir"/> que espera al resto de su línea.</summary>
    private string _trozo = "";
    private ConsoleColor? _colorDelTrozo;

    /// <summary>Hubo una línea en blanco: la siguiente se separa un poco más.</summary>
    private bool _hueco;

    /// <param name="automatico">
    /// true en la autoprueba: nadie contesta, así que cada pregunta recibe la respuesta de «sin nadie delante».
    /// </param>
    public PantallaVentana(VentanaOperacion ventana, bool automatico)
    {
        _ventana = ventana;
        _ui = ventana.Dispatcher;
        _automatico = automatico;
    }

    public void Titulo(string texto)
    {
        SoltarTrozo();
        _opciones.Clear();
        _opcionesPreguntadas = false;
        Poner(TipoLinea.Titulo, texto.Trim(), 0);
    }

    public void Seccion(string texto)
    {
        SoltarTrozo();
        Poner(TipoLinea.Seccion, texto.Trim(), 0);
    }

    public void Linea(string texto, ConsoleColor? color)
    {
        ConsoleColor? colorFinal = color;
        if (_trozo.Length > 0)
        {
            texto = _trozo + texto;
            colorFinal ??= _colorDelTrozo;
            _trozo = "";
        }
        PonerConSangria(texto, Tipo(colorFinal));
    }

    public void Parrafo(string texto, int sangria, ConsoleColor? color)
    {
        SoltarTrozo();
        Poner(Tipo(color), texto.Trim(), Nivel(sangria));
    }

    /// <summary>Un trozo sin salto de línea: se junta con lo siguiente que se escriba en la misma línea.</summary>
    public void Escribir(string texto, ConsoleColor? color)
    {
        if (_trozo.Length == 0) _colorDelTrozo = color;
        _trozo += texto;
    }

    public void Campo(string nombre, string valor, ConsoleColor? color)
    {
        SoltarTrozo();
        Poner(Tipo(color), $"{nombre.Trim()}: {valor.Trim()}", 0);
    }

    public void Opcion(string tecla, string texto)
    {
        SoltarTrozo();
        if (_opcionesPreguntadas)
        {
            _opciones.Clear();
            _opcionesPreguntadas = false;
        }
        string teclaLimpia = Consola.QuitarCaracteresDeControl(tecla).Trim();
        string textoLimpio = Consola.QuitarCaracteresDeControl(texto).Trim();
        _opciones.Add((teclaLimpia, textoLimpio));
        Poner(TipoLinea.Normal, $"[{teclaLimpia}] {textoLimpio}", 1);
    }

    public void Bien(string texto)
    {
        SoltarTrozo();
        Poner(TipoLinea.Bien, "[OK] " + texto.Trim(), 0);
    }

    public void Aviso(string texto)
    {
        SoltarTrozo();
        Poner(TipoLinea.Aviso, "[!] " + texto.Trim(), 0);
    }

    public void Error(string texto)
    {
        SoltarTrozo();
        Poner(TipoLinea.Error, "[X] " + texto.Trim(), 0);
    }

    public string? LeerOpcion(string mensaje)
    {
        ComprobarHilo();
        SoltarTrozo();
        string pregunta = Consola.QuitarCaracteresDeControl(mensaje).Trim();
        List<(string Tecla, string Texto)> opciones = [.. _opciones];
        _opcionesPreguntadas = true;

        if (_automatico)
        {
            Poner(TipoLinea.Detalle, $"{pregunta} (automático: sin elegir nada)", 0);
            return null;
        }

        string? elegida = Esperar<string?>(() => _ventana.ElegirAsync(pregunta, opciones), null);
        Poner(TipoLinea.Detalle, $"{pregunta}: {(elegida is null ? "cancelado" : elegida)}", 0);
        return elegida?.Trim().ToUpperInvariant();
    }

    public bool Confirmar(string pregunta, bool sinNadie)
    {
        ComprobarHilo();
        SoltarTrozo();
        string limpia = Consola.QuitarCaracteresDeControl(pregunta).Trim();

        if (_automatico)
        {
            // Defensa extra: en la autoprueba solo se dice que sí dentro de una simulación, que nunca escribe nada.
            bool respuesta = sinNadie && !(App.EnAutoprueba && !Motor.Simulacion);
            Poner(TipoLinea.Detalle, $"{limpia} (automático: {(respuesta ? "sí" : "no")})", 0);
            return respuesta;
        }

        bool si = Esperar(() => _ventana.PreguntarSiNoAsync(limpia), false);
        Poner(TipoLinea.Detalle, $"{limpia} → {(si ? "Sí" : "No")}", 0);
        return si;
    }

    public void Pausa()
    {
        // En la ventana no hace falta: el resultado se queda a la vista hasta que la persona pulsa «Cerrar».
    }

    /// <summary>
    /// Espera en el hilo del motor a que la persona conteste en la ventana. Si la ventana ya no puede preguntar
    /// (se ha cerrado o el programa se está cerrando), cuenta como no contestar.
    /// </summary>
    private T Esperar<T>(Func<Task<T>> preguntar, T siNoHayRespuesta)
    {
        try
        {
            return _ui.InvokeAsync(preguntar, DispatcherPriority.Normal).Task.Unwrap().GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is OperationCanceledException or InvalidOperationException)
        {
            return siNoHayRespuesta;
        }
    }

    /// <summary>Preguntar desde el hilo de la ventana la dejaría bloqueada para siempre: es un error de programación.</summary>
    private void ComprobarHilo()
    {
        if (_ui.CheckAccess())
        {
            throw new InvalidOperationException(
                "El motor ha preguntado desde el hilo de la ventana. Los trabajos del motor tienen que ir por MotorUi.");
        }
    }

    /// <summary>Las líneas de la consola llevan sangría con espacios: cada dos espacios de más, un nivel.</summary>
    private void PonerConSangria(string texto, TipoLinea tipo)
    {
        string recortado = texto.Trim();
        if (recortado.Length == 0)
        {
            _hueco = true;
            return;
        }
        int espacios = texto.Length - texto.TrimStart().Length;
        Poner(tipo, recortado, Nivel(espacios));
    }

    /// <summary>La consola deja siempre dos espacios de margen: esos no cuentan como sangría.</summary>
    private static int Nivel(int espacios) => Math.Max(0, espacios / 2 - 1);

    private void SoltarTrozo()
    {
        if (_trozo.Length == 0) return;
        string trozo = _trozo;
        _trozo = "";
        PonerConSangria(trozo, Tipo(_colorDelTrozo));
    }

    private void Poner(TipoLinea tipo, string texto, int nivel)
    {
        string limpio = Consola.QuitarCaracteresDeControl(texto);
        if (limpio.Trim().Length == 0) return;
        bool conHueco = _hueco;
        _hueco = false;
        // En orden y sin esperar: el motor sigue trabajando mientras la ventana pinta.
        _ui.InvokeAsync(() => _ventana.PonerLinea(tipo, limpio, nivel, conHueco), DispatcherPriority.Normal);
    }

    /// <summary>Los colores de la consola, traducidos a la clase de línea de la ventana.</summary>
    private static TipoLinea Tipo(ConsoleColor? color) => color switch
    {
        ConsoleColor.Green or ConsoleColor.DarkGreen => TipoLinea.Bien,
        ConsoleColor.Red or ConsoleColor.DarkRed => TipoLinea.Error,
        ConsoleColor.Yellow or ConsoleColor.DarkYellow => TipoLinea.Aviso,
        ConsoleColor.Cyan or ConsoleColor.DarkCyan => TipoLinea.Elemento,
        ConsoleColor.DarkGray => TipoLinea.Detalle,
        ConsoleColor.White => TipoLinea.Seccion,
        _ => TipoLinea.Normal,
    };
}
