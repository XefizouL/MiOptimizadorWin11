using System.Text;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// La pantalla de la consola: escribe con colores y lee el teclado. Usa Console.In y Console.Out en cada llamada,
/// porque las pruebas automáticas los cambian por un texto preparado.
/// </summary>
internal sealed class PantallaConsola : IPantalla
{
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

    /// <summary>Acentos y título de la ventana. Solo tiene sentido en una consola.</summary>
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

    public void Escribir(string texto, ConsoleColor? color)
    {
        if (color is ConsoleColor elegido) Console.ForegroundColor = elegido;
        Console.Write(Consola.QuitarCaracteresDeControl(texto));
        if (color is not null) Console.ResetColor();
    }

    public void Linea(string texto, ConsoleColor? color)
    {
        Escribir(texto, color);
        Console.WriteLine();
    }

    /// <summary>Escribe un texto largo partiéndolo en líneas sin cortar palabras.</summary>
    public void Parrafo(string texto, int sangria, ConsoleColor? color)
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

    public void Titulo(string texto)
    {
        string raya = new('═', Math.Min(Ancho, 78));
        Linea("", null);
        Linea(raya, ConsoleColor.Cyan);
        Linea("  " + texto, ConsoleColor.Cyan);
        Linea(raya, ConsoleColor.Cyan);
    }

    public void Seccion(string texto)
    {
        Linea("", null);
        Linea("  " + texto, ConsoleColor.White);
    }

    public void Campo(string nombre, string valor, ConsoleColor? color)
    {
        string etiqueta = (nombre + " ").PadRight(24, '.');
        Escribir($"  {etiqueta} ", ConsoleColor.DarkGray);
        Linea(valor, color);
    }

    public void Opcion(string tecla, string texto)
    {
        string boton = $"[{tecla}]".PadRight(5);
        Escribir($"    {boton}", ConsoleColor.Yellow);
        Linea(texto, null);
    }

    public void Bien(string texto) => Parrafo("[OK] " + texto, 2, ConsoleColor.Green);

    public void Aviso(string texto) => Parrafo("[!] " + texto, 2, ConsoleColor.Yellow);

    public void Error(string texto) => Parrafo("[X] " + texto, 2, ConsoleColor.Red);

    /// <returns>Lo escrito, en mayúsculas, o null si ya no hay teclado (ventana cerrada).</returns>
    public string? LeerOpcion(string mensaje)
    {
        Linea("", null);
        Escribir($"  {mensaje}: ", ConsoleColor.Yellow);
        return Console.ReadLine()?.Trim().ToUpperInvariant();
    }

    /// <summary>Pregunta de sí o no. Pulsar Intro sin escribir nada cuenta como "no".</summary>
    public bool Confirmar(string pregunta, bool sinNadie)
    {
        while (true)
        {
            Escribir($"  {pregunta} [S = sí, N = no]: ", ConsoleColor.Yellow);
            if (Consola.Desatendida)
            {
                Linea(sinNadie ? "S (automático)" : "N (automático)", null);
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

    public void Pausa()
    {
        if (Consola.Desatendida) return;
        Linea("", null);
        Escribir("  Pulsa Intro para continuar...", ConsoleColor.DarkGray);
        Console.ReadLine();
    }
}
