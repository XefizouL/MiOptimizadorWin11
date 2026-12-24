namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// Dónde se enseña lo que hace el motor y quién contesta a sus preguntas: la consola o la ventana.
/// El motor llama a estos métodos desde su propio hilo, uno detrás de otro, nunca dos a la vez.
/// </summary>
internal interface IPantalla
{
    /// <summary>Encabezado de una pantalla u operación. Puede acabar en "  (SIMULACIÓN)".</summary>
    void Titulo(string texto);

    /// <summary>Subtítulo dentro de una pantalla.</summary>
    void Seccion(string texto);

    /// <summary>Una línea tal cual. Puede empezar con espacios (sangría) y con "[OK] ", "[X]  " o "[--] ".</summary>
    void Linea(string texto, ConsoleColor? color);

    /// <summary>Texto largo sin partir; la consola lo parte a su ancho. sangria = espacios delante (2, 4, 6 o 9).</summary>
    void Parrafo(string texto, int sangria, ConsoleColor? color);

    /// <summary>Trozo de texto sin salto de línea.</summary>
    void Escribir(string texto, ConsoleColor? color);

    /// <summary>Dato con nombre: «Windows ......... Windows 11 Pro 25H2 (…)».</summary>
    void Campo(string nombre, string valor, ConsoleColor? color);

    /// <summary>Una opción de un menú; la siguiente llamada a LeerOpcion pregunta entre las que haya.</summary>
    void Opcion(string tecla, string texto);

    /// <summary>Algo que ha salido bien. El texto llega sin el "[OK] " de delante.</summary>
    void Bien(string texto);

    /// <summary>Algo a tener en cuenta. El texto llega sin el "[!] " de delante.</summary>
    void Aviso(string texto);

    /// <summary>Algo que ha fallado. El texto llega sin el "[X] " de delante.</summary>
    void Error(string texto);

    /// <returns>Lo elegido, sin espacios y en mayúsculas, o null si se cierra sin elegir.</returns>
    string? LeerOpcion(string mensaje);

    /// <summary>Pregunta de sí o no. Cerrar o no contestar cuenta como no.</summary>
    /// <param name="sinNadie">La respuesta automática cuando no hay nadie delante (Consola.Desatendida).</param>
    bool Confirmar(string pregunta, bool sinNadie);

    /// <summary>Espera a que la persona haya leído el resultado. Sin nadie delante no espera.</summary>
    void Pausa();
}
