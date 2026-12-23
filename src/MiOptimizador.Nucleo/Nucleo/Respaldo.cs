using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Cómo estaba una cosa antes de tocarla.</summary>
public sealed class EntradaRespaldo
{
    public string Id { get; set; } = "";
    public string Tipo { get; set; } = "";
    public string Ubicacion { get; set; } = "";

    /// <summary>Número de cuenta de la persona, solo en los ajustes personales.</summary>
    public string? UsuarioSid { get; set; }

    public DateTime Fecha { get; set; }

    /// <summary>false = no existía antes, así que al revertir se borra.</summary>
    public bool Existia { get; set; }

    public string? TipoValor { get; set; }
    public string? Valor { get; set; }
    public List<string>? ClavesQueNoExistian { get; set; }

    public int? InicioServicio { get; set; }
    public bool? InicioRetrasado { get; set; }
    public bool? EstabaEnMarcha { get; set; }
    public bool? TareaHabilitada { get; set; }

    /// <summary>
    /// true = se cambió y se comprobó; false = el programa nunca ha podido cambiarlo; null = no se sabe, porque la versión
    /// 1.0 no lo apuntaba o porque el programa se cerró a mitad.
    /// </summary>
    public bool? Aplicado { get; set; }

    /// <summary>Qué se puso en su lugar, para saber después si sigue puesto.</summary>
    public string? Objetivo { get; set; }
}

/// <summary>Lo que se guarda en backup_original.json.</summary>
public sealed class ContenidoRespaldo
{
    public string Programa { get; set; } = "";
    public int Formato { get; set; }

    /// <summary>Huella del equipo, para no mezclar el respaldo de un ordenador con otro.</summary>
    public string HuellaEquipo { get; set; } = "";

    public DateTime Creado { get; set; }
    public List<EntradaRespaldo> Entradas { get; set; } = [];

    /// <summary>Apps quitadas y archivos borrados: el programa no puede devolverlos, solo recordarlos.</summary>
    public List<string> SinVueltaAtras { get; set; } = [];
}

internal sealed class RespaldoInutilizableException(string mensaje) : Exception(mensaje);

/// <summary>Cómo está el respaldo, para enseñarlo de un vistazo.</summary>
/// <param name="Existe">true si el archivo backup_original.json está en la carpeta de datos.</param>
/// <param name="Creado">Cuándo se creó (la primera vez que se cambió algo), o null si no hay o no se puede leer.</param>
/// <param name="Entradas">Cuántas cosas técnicas guarda: lo que cuenta la pregunta de la opción R.</param>
/// <param name="Problema">Por qué no se puede usar, ya explicado para la persona, o null si se puede (o si no hay).</param>
internal sealed record ResumenRespaldo(bool Existe, DateTime? Creado, int Entradas, string? Problema);

/// <summary>
/// El archivo backup_original.json. Guarda siempre el PRIMER estado de cada cosa: aunque se apliquen los
/// cambios varias veces, el original no se sobrescribe.
/// </summary>
internal sealed class Respaldo
{
    private const string NombrePrograma = "MiOptimizadorWin11";
    private const int FormatoActual = 1;

    private const string SiEstaMal =
        "Por seguridad no cambio nada. Para deshacer lo que ya habías aplicado, usa el punto de restauración de Windows; " +
        "para empezar de cero, mueve ese archivo a otra carpeta.";

    private static string ElArchivo => "El archivo " + Rutas.ArchivoRespaldo;

    private static readonly JsonSerializerOptions Opciones = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        RespectNullableAnnotations = true, // Un archivo con huecos donde no debe haberlos cuenta como dañado.
    };

    private readonly ContenidoRespaldo _contenido;

    /// <summary>Lo que seguro que el programa no había cambiado antes del intento de ahora.</summary>
    private readonly HashSet<EntradaRespaldo> _sinTocar = [];

    private Respaldo(ContenidoRespaldo contenido) => _contenido = contenido;

    public static bool Existe => File.Exists(Rutas.ArchivoRespaldo);

    public IReadOnlyList<EntradaRespaldo> Entradas => _contenido.Entradas;

    public IReadOnlyList<string> SinVueltaAtras => _contenido.SinVueltaAtras;

    /// <summary>Cuándo se creó este respaldo. El archivo se escribe la primera vez que se cambia algo.</summary>
    public DateTime Creado => _contenido.Creado;

    /// <summary>
    /// Cómo está el respaldo, sin escribir nada en la pantalla ni en el disco y sin lanzar errores: si el archivo está
    /// dañado, es de otro ordenador o la carpeta de datos no es de fiar, el motivo va en <see cref="ResumenRespaldo.Problema"/>.
    /// </summary>
    public static ResumenRespaldo Resumir()
    {
        if (CarpetaDatos.Problema is string problema) return new ResumenRespaldo(Existe, null, 0, problema);
        if (!Existe) return new ResumenRespaldo(false, null, 0, null);
        try
        {
            Respaldo respaldo = AbrirOCrear();
            return new ResumenRespaldo(true, respaldo.Creado, respaldo.Entradas.Count, null);
        }
        catch (Exception e) when (e is RespaldoInutilizableException or IOException or UnauthorizedAccessException
                                      or System.Security.SecurityException)
        {
            return new ResumenRespaldo(true, null, 0, e.Message);
        }
    }

    /// <exception cref="RespaldoInutilizableException">El archivo está dañado o es de otro ordenador.</exception>
    public static Respaldo AbrirOCrear()
    {
        if (!Existe)
        {
            return new Respaldo(new ContenidoRespaldo
            {
                Programa = NombrePrograma,
                Formato = FormatoActual,
                HuellaEquipo = CalcularHuella(),
                Creado = DateTime.Now,
            });
        }

        ContenidoRespaldo? contenido;
        try
        {
            contenido = JsonSerializer.Deserialize<ContenidoRespaldo>(File.ReadAllText(Rutas.ArchivoRespaldo), Opciones);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new RespaldoInutilizableException($"{ElArchivo} no se puede leer: {e.Message} {SiEstaMal}");
        }

        if (contenido is null || contenido.Programa != NombrePrograma || contenido.Formato != FormatoActual)
        {
            throw new RespaldoInutilizableException($"{ElArchivo} no es un respaldo de este programa. {SiEstaMal}");
        }
        if (contenido.HuellaEquipo != CalcularHuella())
        {
            throw new RespaldoInutilizableException(
                $"{ElArchivo} es de otro ordenador (o de antes de reinstalar Windows). Muévelo a otra carpeta y repite.");
        }
        return new Respaldo(contenido);
    }

    /// <summary>Guarda en el disco el estado de antes. Hay que llamarlo siempre antes de escribir ningún cambio.</summary>
    public void GuardarOriginales(IEnumerable<EntradaRespaldo> estados)
    {
        foreach (EntradaRespaldo estado in estados)
        {
            EntradaRespaldo? guardada = Buscar(estado);
            if (guardada is null) _contenido.Entradas.Add(guardada = estado);
            else if (guardada.Aplicado != false) continue;

            // Se va a intentar. Si la ventana se cierra a mitad no se sabrá si se cambió, y tiene que poder revertirse.
            guardada.Aplicado = null;
            _sinTocar.Add(guardada);
        }
        Guardar();
    }

    /// <summary>La entrada guardada de esa misma cosa y esa misma persona, o null si no hay.</summary>
    public EntradaRespaldo? Buscar(EntradaRespaldo estado) => _contenido.Entradas.Find(e =>
        e.Id.Equals(estado.Id, StringComparison.OrdinalIgnoreCase) && e.UsuarioSid == estado.UsuarioSid);

    /// <summary>Apunta qué se ha puesto y qué no, para poder revisarlo más adelante.</summary>
    public void AnotarResultados(IEnumerable<(Pendiente Pendiente, bool? Aplicado)> resultados)
    {
        foreach ((Pendiente pendiente, bool? aplicado) in resultados)
        {
            if (Buscar(pendiente.Actual) is not EntradaRespaldo entrada) continue;
            if (aplicado == true)
            {
                entrada.Aplicado = true;
                entrada.Objetivo = pendiente.Cambio.Objetivo;
            }
            else if (aplicado == false && _sinTocar.Contains(entrada))
            {
                entrada.Aplicado ??= false; // Si otra vez sí se pudo, o no se sabe, se queda como estaba: hay algo que revertir.
            }
        }
        Guardar();
    }

    /// <summary>
    /// La persona ha elegido algo que ya estaba puesto. No cambia nada en Windows, pero si antes había elegido otra cosa
    /// para lo mismo, como en las opciones contra parpadeos, la que vale ahora es esta.
    /// </summary>
    public void AnotarElegidos(IEnumerable<Pendiente> yaPuestos)
    {
        bool hayCambios = false;
        foreach ((Cambio cambio, EntradaRespaldo actual) in yaPuestos)
        {
            if (Buscar(actual) is not { Objetivo: string anterior } entrada || anterior == cambio.Objetivo) continue;
            entrada.Objetivo = cambio.Objetivo;
            hayCambios = true;
        }
        if (hayCambios) Guardar();
    }

    public void AnotarSinVueltaAtras(string texto)
    {
        _contenido.SinVueltaAtras.Add($"{DateTime.Now:yyyy-MM-dd HH:mm}  {texto}");
        Guardar();
    }

    /// <summary>Quita una entrada que ya ha vuelto a su sitio.</summary>
    public void Quitar(EntradaRespaldo entrada)
    {
        _contenido.Entradas.Remove(entrada);
        // Si otra entrada usa una carpeta del Registro que creó el programa, hereda el encargo de quitarla al final.
        foreach (string clave in entrada.ClavesQueNoExistian ?? [])
        {
            string raiz = entrada.Id[..entrada.Id.IndexOf('\\')];
            EntradaRespaldo? heredera = _contenido.Entradas.Find(otra => otra.UsuarioSid == entrada.UsuarioSid
                && (otra.Id.StartsWith($@"{raiz}\{clave}|", StringComparison.OrdinalIgnoreCase)
                    || otra.Id.StartsWith($@"{raiz}\{clave}\", StringComparison.OrdinalIgnoreCase)));
            if (heredera is null) continue;
            heredera.ClavesQueNoExistian ??= [];
            if (!heredera.ClavesQueNoExistian.Contains(clave, StringComparer.OrdinalIgnoreCase)) heredera.ClavesQueNoExistian.Add(clave);
        }
        Guardar();
    }

    /// <summary>Todo revertido: se aparta el archivo para que la próxima vez se guarde un original nuevo.</summary>
    /// <returns>El nombre nuevo del archivo.</returns>
    public static string Archivar()
    {
        string nombre = $"backup_revertido_{DateTime.Now:yyyyMMdd_HHmmss}.json";
        File.Move(Rutas.ArchivoRespaldo, Path.Combine(Rutas.Datos, nombre));
        return nombre;
    }

    private void Guardar()
    {
        // Primero se escribe aparte y luego se cambia el nombre: si se va la luz, nunca queda un archivo a medias.
        string provisional = Rutas.ArchivoRespaldo + ".tmp";
        using (var archivo = new FileStream(provisional, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(archivo, _contenido, Opciones);
            archivo.Flush(flushToDisk: true);
        }
        File.Move(provisional, Rutas.ArchivoRespaldo, overwrite: true);
    }

    /// <summary>Resumen irreversible del número de instalación de Windows: distingue equipos sin revelar nada.</summary>
    private static string CalcularHuella()
    {
        string numero = Plataforma.Registro.Leer(false, @"SOFTWARE\Microsoft\Cryptography", "MachineGuid")?.Dato as string ?? "";
        byte[] resumen = SHA256.HashData(Encoding.UTF8.GetBytes(NombrePrograma + "|" + numero));
        return Convert.ToHexString(resumen)[..16];
    }
}
