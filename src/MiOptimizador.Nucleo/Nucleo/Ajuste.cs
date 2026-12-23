using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

[Flags]
internal enum Perfil
{
    Ninguno = 0,
    Seguro = 1,
    Gaming = 2,
    Ambos = Seguro | Gaming,
}

/// <summary>Un ajuste tal como lo ve la persona: un título, una explicación y los cambios técnicos que lleva dentro.</summary>
internal sealed class Ajuste
{
    public required int Modulo { get; init; }
    public required string Titulo { get; init; }
    public required string Explicacion { get; init; }
    public required Perfil Perfiles { get; init; }
    public required IReadOnlyList<Cambio> Cambios { get; init; }

    /// <summary>
    /// Los ajustes con el mismo grupo se deshacen juntos, porque por separado harían daño. Si es null, se deshace solo.
    /// </summary>
    public string? Grupo { get; init; }

    /// <summary>true si no hace efecto hasta reiniciar o volver a iniciar sesión.</summary>
    public bool Reinicio { get; init; }

    /// <summary>Devuelve por qué no se puede usar en este equipo, o null si se puede.</summary>
    public Func<Equipo, string?> Bloqueo { get; init; } = _ => null;

    /// <summary>Devuelve qué hay que avisar antes de incluirlo, o null si no hace falta preguntar.</summary>
    public Func<Equipo, string?> Pregunta { get; init; } = _ => null;

    /// <summary>Qué ganas con este ajuste, en una o dos frases sencillas. La ventana lo enseña junto al ajuste.</summary>
    public string? Ganas { get; init; }

    /// <summary>Qué pierdes o qué riesgo tiene, en una o dos frases sencillas.</summary>
    public string? Pierdes { get; init; }

    /// <summary>
    /// Dónde lo explica Microsoft, en corto: el nombre de la directiva, el título de su página o su dirección (https://).
    /// Si Microsoft no lo documenta, lo dice tal cual. La ventana lo enseña en «Ver detalle técnico».
    /// </summary>
    public string? Fuente { get; init; }
}

/// <summary>Una limpieza: algo que se hace una vez y no queda guardado en el respaldo.</summary>
internal sealed class Accion
{
    public required string Titulo { get; init; }

    /// <summary>Busca qué hay que hacer, sin hacerlo, y lo describe para la vista previa. Lista vacía = nada.</summary>
    public required Func<List<string>> Preparar { get; init; }

    /// <summary>Lo hace y devuelve un resumen del resultado.</summary>
    public required Func<string> Ejecutar { get; init; }

    public string? Pregunta { get; init; }
    public bool SinVueltaAtras { get; init; }
}

/// <summary>Atajos para escribir los módulos de forma fácil de leer.</summary>
internal static class Hacer
{
    /// <summary>Número en un ajuste de todo el equipo (HKLM).</summary>
    public static Cambio EnEquipo(string ruta, string nombre, int valor) =>
        new CambioRegistro(false, ruta, nombre, RegistryValueKind.DWord, valor);

    /// <summary>Número en un ajuste de la persona (HKCU).</summary>
    public static Cambio EnUsuario(string ruta, string nombre, int valor) =>
        new CambioRegistro(true, ruta, nombre, RegistryValueKind.DWord, valor);

    /// <summary>Texto en un ajuste de la persona (HKCU).</summary>
    public static Cambio TextoEnUsuario(string ruta, string nombre, string valor) =>
        new CambioRegistro(true, ruta, nombre, RegistryValueKind.String, valor);

    /// <summary>Borra un número de un ajuste de todo el equipo (HKLM).</summary>
    public static Cambio BorrarEnEquipo(string ruta, string nombre) =>
        new CambioRegistro(false, ruta, nombre, RegistryValueKind.DWord, null);
}
