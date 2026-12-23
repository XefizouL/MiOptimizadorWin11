using System.Text;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Todo lo que se escribe y se pregunta en la ventana (la consola).</summary>
internal static class Consola
{
    /// <summary>true en la línea de comandos: no hay nadie delante, así que no se espera ninguna tecla.</summary>
    public static bool Desatendida { get; set; }

    private static int Ancho
    {
        get
        {
            try
            {
                return Math.Clamp(Console.WindowWidth - 2, 60, 110);
            }
            catch (IOException)
            {
                return 100; // La salida va a un archivo: no hay ventana que medir.
            }
        }
    }

    public static void Preparar()
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            Console.Title = "MiOptimizadorWin11";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Solo afecta al título o a los acentos.
        }
    }

    public static void Escribir(string texto, ConsoleColor? color = null)
    {
        if (color is ConsoleColor elegido) Console.ForegroundColor = elegido;
        Console.Write(QuitarCaracteresDeControl(texto));
        if (color is not null) Console.ResetColor();
    }

    public static void Linea(string texto = "", ConsoleColor? color = null)
    {
        Escribir(texto, color);
        Console.WriteLine();
    }

    /// <summary>Escribe un texto largo partiéndolo en líneas sin cortar palabras.</summary>
    public static void Parrafo(string texto, int sangria = 2, ConsoleColor? color = null)
    {
        string margen = new(' ', sangria);
        var linea = new StringBuilder();
        int ancho = Ancho - sangria;
        foreach (string palabra in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (linea.Length > 0 && linea.Length + 1 + palabra.Length > ancho)
            {
                Linea(margen + linea, color);
                linea.Clear();
            }
            if (linea.Length > 0) linea.Append(' ');
            linea.Append(palabra);
        }
        if (linea.Length > 0) Linea(margen + linea, color);
    }

    public static void Titulo(string texto)
    {
        string raya = new('═', Math.Min(Ancho, 78));
        Linea();
        Linea(raya, ConsoleColor.Cyan);
        Linea("  " + texto, ConsoleColor.Cyan);
        Linea(raya, ConsoleColor.Cyan);
    }

    public static void Seccion(string texto)
    {
        Linea();
        Linea("  " + texto, ConsoleColor.White);
    }

    public static void Campo(string nombre, string valor, ConsoleColor? color = null)
    {
        string etiqueta = (nombre + " ").PadRight(24, '.');
        Escribir($"  {etiqueta} ", ConsoleColor.DarkGray);
        Linea(valor, color);
    }

    public static void Opcion(string tecla, string texto)
    {
        string boton = $"[{tecla}]".PadRight(5);
        Escribir($"    {boton}", ConsoleColor.Yellow);
        Linea(texto);
    }

    public static void Bien(string texto) => Parrafo("[OK] " + texto, 2, ConsoleColor.Green);

    public static void Aviso(string texto) => Parrafo("[!] " + texto, 2, ConsoleColor.Yellow);

    public static void Error(string texto) => Parrafo("[X] " + texto, 2, ConsoleColor.Red);

    /// <returns>Lo escrito, en mayúsculas, o null si ya no hay teclado (ventana cerrada).</returns>
    public static string? LeerOpcion(string mensaje)
    {
        Linea();
        Escribir($"  {mensaje}: ", ConsoleColor.Yellow);
        return Console.ReadLine()?.Trim().ToUpperInvariant();
    }

    /// <summary>Pregunta de sí o no. Pulsar Intro sin escribir nada cuenta como "no".</summary>
    /// <param name="sinNadie">Lo que se contesta en la línea de comandos, donde no hay nadie para responder.</param>
    public static bool Confirmar(string pregunta, bool sinNadie)
    {
        while (true)
        {
            Escribir($"  {pregunta} [S = sí, N = no]: ", ConsoleColor.Yellow);
            if (Desatendida)
            {
                Linea(sinNadie ? "S (automático)" : "N (automático)");
                return sinNadie;
            }
            switch (Console.ReadLine()?.Trim().ToUpperInvariant())
            {
                case "S" or "SI" or "SÍ":
                    return true;
                case null or "" or "N" or "NO":
                    return false;
            }
            Linea("  Escribe S o N y pulsa Intro.", ConsoleColor.DarkGray);
        }
    }

    public static void Pausa()
    {
        if (Desatendida) return;
        Linea();
        Escribir("  Pulsa Intro para continuar...", ConsoleColor.DarkGray);
        Console.ReadLine();
    }

    /// <summary>Los nombres de otros programas podrían traer caracteres raros que descoloquen la ventana.</summary>
    private static string QuitarCaracteresDeControl(string texto) =>
        texto.Any(char.IsControl)
            ? new string(texto.Select(c => char.IsControl(c) ? ' ' : c).ToArray())
            : texto;
}
