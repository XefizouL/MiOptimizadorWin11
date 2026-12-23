using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Ventana.Servicios;

/// <summary>
/// Pantalla para los trabajos del motor que no se enseñan, como leer los datos del equipo. Guarda lo que escribe el motor
/// por si hace falta apuntarlo, y a todas las preguntas contesta que no: sin nadie mirando, nunca se acepta un cambio.
/// </summary>
internal sealed class PantallaSilenciosa : IPantalla
{
    /// <summary>Para que un trabajo muy largo no llene la memoria.</summary>
    private const int MaximoDeLineas = 5000;

    private readonly List<string> _lineas = [];
    private readonly object _cerrojo = new();

    /// <summary>Copia de las líneas guardadas, en orden.</summary>
    public IReadOnlyList<string> Lineas
    {
        get
        {
            lock (_cerrojo) return _lineas.ToArray();
        }
    }

    public void Titulo(string texto) => Guardar(texto);

    public void Seccion(string texto) => Guardar(texto);

    public void Linea(string texto, ConsoleColor? color) => Guardar(texto);

    public void Parrafo(string texto, int sangria, ConsoleColor? color) => Guardar(texto);

    public void Escribir(string texto, ConsoleColor? color) => Guardar(texto);

    public void Campo(string nombre, string valor, ConsoleColor? color) => Guardar($"{nombre}: {valor}");

    public void Opcion(string tecla, string texto) => Guardar($"[{tecla}] {texto}");

    public void Bien(string texto) => Guardar("[OK] " + texto);

    public void Aviso(string texto) => Guardar("[!] " + texto);

    public void Error(string texto) => Guardar("[X] " + texto);

    public string? LeerOpcion(string mensaje)
    {
        Guardar(mensaje + " (sin nadie delante: no se elige nada)");
        return null;
    }

    public bool Confirmar(string pregunta, bool sinNadie)
    {
        Guardar(pregunta + " (sin nadie delante: no)");
        return false;
    }

    public void Pausa()
    {
        // No hay nadie que tenga que leer nada.
    }

    private void Guardar(string texto)
    {
        string limpio = Consola.QuitarCaracteresDeControl(texto).Trim();
        if (limpio.Length == 0) return;
        lock (_cerrojo)
        {
            if (_lineas.Count < MaximoDeLineas) _lineas.Add(limpio);
        }
    }
}
