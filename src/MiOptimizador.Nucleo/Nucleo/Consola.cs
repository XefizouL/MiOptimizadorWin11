namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// Todo lo que se escribe y se pregunta. Por defecto va a la consola; la ventana pone su propia pantalla para cada
/// operación, así lo que se enseña y se pregunta es lo mismo en los dos programas.
/// </summary>
internal static class Consola
{
    private static readonly AsyncLocal<IPantalla?> Local = new();
    private static IPantalla _general = new PantallaConsola();

    /// <summary>true en la línea de comandos: no hay nadie delante, así que no se espera ninguna tecla.</summary>
    public static bool Desatendida { get; set; }

    /// <summary>
    /// true en el programa con ventana. Los pocos textos que hablan de teclas del menú de la consola (por ejemplo,
    /// «pulsa S») dicen entonces qué hay que hacer en la ventana.
    /// </summary>
    public static bool EnVentana { get; set; }

    /// <summary>Quién enseña y pregunta en este momento. Por defecto, la consola.</summary>
    public static IPantalla Pantalla
    {
        get => Local.Value ?? _general;
        set => _general = value;
    }

    /// <summary>
    /// Usa esa pantalla solo en el trabajo actual (también dentro de Task.Run y await) hasta cerrar el using.
    /// Así dos trabajos a la vez en la ventana no mezclan lo que escriben.
    /// </summary>
    public static IDisposable Usar(IPantalla pantalla)
    {
        IPantalla? anterior = Local.Value;
        Local.Value = pantalla;
        return new Devolver(anterior);
    }

    /// <summary>Acentos y título de la ventana de la consola.</summary>
    public static void Preparar() => PantallaConsola.Preparar();

    public static void Escribir(string texto, ConsoleColor? color = null) => Pantalla.Escribir(texto, color);

    public static void Linea(string texto = "", ConsoleColor? color = null) => Pantalla.Linea(texto, color);

    /// <summary>Escribe un texto largo partiéndolo en líneas sin cortar palabras.</summary>
    public static void Parrafo(string texto, int sangria = 2, ConsoleColor? color = null) => Pantalla.Parrafo(texto, sangria, color);

    public static void Titulo(string texto) => Pantalla.Titulo(texto);

    public static void Seccion(string texto) => Pantalla.Seccion(texto);

    public static void Campo(string nombre, string valor, ConsoleColor? color = null) => Pantalla.Campo(nombre, valor, color);

    public static void Opcion(string tecla, string texto) => Pantalla.Opcion(tecla, texto);

    public static void Bien(string texto) => Pantalla.Bien(texto);

    public static void Aviso(string texto) => Pantalla.Aviso(texto);

    public static void Error(string texto) => Pantalla.Error(texto);

    /// <returns>Lo escrito, en mayúsculas, o null si ya no hay teclado (ventana cerrada).</returns>
    public static string? LeerOpcion(string mensaje) => Pantalla.LeerOpcion(mensaje);

    /// <summary>Pregunta de sí o no. Pulsar Intro sin escribir nada cuenta como "no".</summary>
    /// <param name="sinNadie">Lo que se contesta en la línea de comandos, donde no hay nadie para responder.</param>
    public static bool Confirmar(string pregunta, bool sinNadie) => Pantalla.Confirmar(pregunta, sinNadie);

    public static void Pausa() => Pantalla.Pausa();

    /// <summary>Los nombres de otros programas podrían traer caracteres raros que descoloquen la ventana.</summary>
    internal static string QuitarCaracteresDeControl(string texto) =>
        texto.Any(char.IsControl)
            ? new string(texto.Select(c => char.IsControl(c) ? ' ' : c).ToArray())
            : texto;

    /// <summary>Vuelve a poner la pantalla que había antes de <see cref="Usar"/>.</summary>
    private sealed class Devolver(IPantalla? anterior) : IDisposable
    {
        private bool _hecho;

        public void Dispose()
        {
            if (_hecho) return;
            _hecho = true;
            Local.Value = anterior;
        }
    }
}
