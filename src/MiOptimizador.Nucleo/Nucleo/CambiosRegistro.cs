using System.Globalization;
using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Escribe (o borra) un valor del Registro de Windows.</summary>
internal class CambioRegistro : Cambio
{
    private readonly bool _deUsuario;
    private readonly string _ruta;
    private readonly string _nombre;
    private readonly RegistryValueKind _tipo;
    private readonly object? _valor;

    /// <param name="valor">Lo que se escribe, o null para borrar lo que haya.</param>
    public CambioRegistro(bool deUsuario, string ruta, string nombre, RegistryValueKind tipo, object? valor)
        : base("Registro",
            $@"registro:{NombreRaiz(deUsuario)}\{ruta}|{nombre}",
            $@"{NombreRaiz(deUsuario)}\{ruta} → {nombre}")
    {
        _deUsuario = deUsuario;
        _ruta = ruta;
        _nombre = nombre;
        _tipo = tipo;
        _valor = valor;
    }

    public override bool EsDeUsuario => _deUsuario;

    public override string Objetivo => _valor is null ? "(borrado)" : ValorRegistro.ATexto(_valor, _tipo);

    public override EntradaRespaldo Capturar()
    {
        EntradaRespaldo entrada = NuevaEntrada();
        ValorLeido? leido = Plataforma.Registro.Leer(_deUsuario, _ruta, _nombre);
        if (leido is null)
        {
            entrada.ClavesQueNoExistian = BuscarClavesAusentes();
            return entrada;
        }
        entrada.Existia = true;
        entrada.TipoValor = leido.Tipo.ToString();
        entrada.Valor = ValorRegistro.ATexto(leido.Dato, leido.Tipo);
        return entrada;
    }

    public override bool YaAplicado(EntradaRespaldo actual)
    {
        if (_valor is null) return !actual.Existia;
        return actual.Existia
            && actual.TipoValor == _tipo.ToString()
            && actual.Valor == ValorRegistro.ATexto(_valor, _tipo);
    }

    public override string Describir(EntradaRespaldo estado)
    {
        if (!estado.Existia) return "(no existe)";
        bool esNumero = estado.TipoValor == nameof(RegistryValueKind.DWord);
        return esNumero && uint.TryParse(estado.Valor, CultureInfo.InvariantCulture, out uint numero)
            ? DescribirNumero(numero)
            : $"\"{estado.Valor}\"";
    }

    public override string DescribirObjetivo(EntradaRespaldo actual) => _valor switch
    {
        null => "(se borra)",
        int numero => DescribirNumero((uint)numero),
        _ => $"\"{_valor}\"",
    };

    /// <summary>A partir de 10 se añade el número en hexadecimal, que es como suele salir en las guías.</summary>
    private static string DescribirNumero(uint numero) => numero > 9 ? $"{numero} (0x{numero:X})" : $"{numero}";

    public override void Aplicar(EntradaRespaldo actual)
    {
        if (_valor is null) Plataforma.Registro.BorrarValor(_deUsuario, _ruta, _nombre);
        else Escribir(_valor, _tipo);
    }

    public override void Restaurar(EntradaRespaldo original)
    {
        if (original.Existia)
        {
            if (!Enum.TryParse(original.TipoValor, out RegistryValueKind tipo) || original.Valor is null)
                throw new InvalidDataException("el respaldo de este valor está incompleto");
            Escribir(ValorRegistro.DeTexto(original.Valor, tipo), tipo);
            return;
        }
        Plataforma.Registro.BorrarValor(_deUsuario, _ruta, _nombre);
        BorrarClavesVacias(original.ClavesQueNoExistian ?? []);
    }

    protected void Escribir(object valor, RegistryValueKind tipo) =>
        Plataforma.Registro.Escribir(_deUsuario, _ruta, _nombre, valor, tipo);

    /// <summary>Carpetas del Registro que todavía no existen: si las crea el programa, al revertir se quitan.</summary>
    private List<string>? BuscarClavesAusentes()
    {
        var ausentes = new List<string>();
        for (string ruta = _ruta; ruta.Length > 0; ruta = RutaPadre(ruta))
        {
            if (Plataforma.Registro.ExisteClave(_deUsuario, ruta)) break;
            ausentes.Add(ruta);
        }
        return ausentes.Count > 0 ? ausentes : null;
    }

    /// <summary>Sube desde la carpeta del valor y quita solo las que creó el programa y se han quedado vacías.</summary>
    private void BorrarClavesVacias(List<string> creadas)
    {
        for (string ruta = _ruta; ruta.Length > 0; ruta = RutaPadre(ruta))
        {
            if (!creadas.Contains(ruta, StringComparer.OrdinalIgnoreCase)) return;
            if (!Plataforma.Registro.BorrarClaveSiEstaVacia(_deUsuario, ruta)) return;
        }
    }

    private static string RutaPadre(string ruta)
    {
        int corte = ruta.LastIndexOf('\\');
        return corte < 0 ? "" : ruta[..corte];
    }

    private static string NombreRaiz(bool deUsuario) => deUsuario ? "HKCU" : "HKLM";
}

/// <summary>
/// Pone un número solo si ese valor todavía no existe. Si ya hay uno, sea cual sea, lo eligió la persona o lo puso
/// Windows: cuenta como puesto y no se toca, así que tampoco se guarda en el respaldo. Si no había nada, se escribe y se
/// guarda como cualquier otro valor, y al revertir se borra. Revertir y comprobar funcionan igual que en
/// <see cref="CambioRegistro"/>: un respaldo antiguo que guarde otro valor de antes lo devuelve como siempre.
/// </summary>
internal sealed class CambioRegistroSiFalta : CambioRegistro
{
    public CambioRegistroSiFalta(bool deUsuario, string ruta, string nombre, int valor)
        : base(deUsuario, ruta, nombre, RegistryValueKind.DWord, valor)
    {
    }

    /// <summary>Basta con que exista, tenga el número que tenga.</summary>
    public override bool YaAplicado(EntradaRespaldo actual) => actual.Existia;

    /// <summary>Si ya existe, se queda como está.</summary>
    public override string DescribirObjetivo(EntradaRespaldo actual) =>
        actual.Existia ? Describir(actual) : base.DescribirObjetivo(actual);

    /// <summary>
    /// Se vuelve a mirar justo antes de escribir: si mientras tanto alguien ha puesto un valor (la persona en
    /// Configuración, por ejemplo), se respeta.
    /// </summary>
    public override void Aplicar(EntradaRespaldo actual)
    {
        if (!Capturar().Existia) base.Aplicar(actual);
    }
}

/// <summary>
/// Optimizaciones para juegos en ventana. Windows guarda varias opciones gráficas juntas en un mismo texto
/// («SwapEffectUpgradeEnable=1;VRROptimizeEnable=0;»), así que se cambia una sin perder las demás.
/// </summary>
internal sealed class CambioJuegosEnVentana : CambioRegistro
{
    private const string Opcion = "SwapEffectUpgradeEnable=";

    public CambioJuegosEnVentana()
        : base(true, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings",
            RegistryValueKind.String, Opcion + "1;")
    {
    }

    public override bool YaAplicado(EntradaRespaldo actual) => Leer(Cadena(actual)) == "1";

    public override string DescribirObjetivo(EntradaRespaldo actual) => $"\"{Poner(Cadena(actual), "1")}\"";

    /// <summary>Se vuelve a leer el texto justo antes, por si la persona ha cambiado otra opción gráfica mientras tanto.</summary>
    public override void Aplicar(EntradaRespaldo actual) =>
        Escribir(Poner(Cadena(Capturar()), "1"), RegistryValueKind.String);

    public override void Restaurar(EntradaRespaldo original)
    {
        string antes = Cadena(original);
        string ahora = Cadena(Capturar());
        string resultado = Poner(ahora, Leer(antes));
        // Si nadie ha tocado las otras opciones se devuelve el texto original; si no, solo se corrige la nuestra.
        if (ahora == Poner(antes, "1") || resultado.Length == 0) base.Restaurar(original);
        else Escribir(resultado, RegistryValueKind.String);
    }

    public override bool EstaRestaurado(EntradaRespaldo actual, EntradaRespaldo original) =>
        Leer(Cadena(actual)) == Leer(Cadena(original));

    private static string Cadena(EntradaRespaldo estado) => estado.Existia ? estado.Valor ?? "" : "";

    private static string? Leer(string cadena)
    {
        string? parte = Partir(cadena).Find(EsNuestra);
        return parte is null ? null : parte.Substring(Opcion.Length);
    }

    /// <param name="valor">El valor nuevo, o null para quitar la opción.</param>
    private static string Poner(string cadena, string? valor)
    {
        List<string> partes = Partir(cadena);
        int posicion = partes.FindIndex(EsNuestra);
        if (posicion >= 0) partes.RemoveAt(posicion);
        else posicion = partes.Count;
        if (valor is not null) partes.Insert(posicion, Opcion + valor);
        return string.Concat(partes.Select(parte => parte + ";"));
    }

    private static bool EsNuestra(string parte) => parte.StartsWith(Opcion, StringComparison.OrdinalIgnoreCase);

    private static List<string> Partir(string cadena) =>
        [.. cadena.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}

/// <summary>Deja de anotar cuándo se abrió por última vez cada archivo (lo hace fsutil, la herramienta de Microsoft).</summary>
internal sealed class CambioUltimoAcceso : CambioRegistro
{
    public CambioUltimoAcceso()
        : base(false, @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableLastAccessUpdate",
            RegistryValueKind.DWord, 1)
    {
    }

    /// <summary>
    /// Windows guarda aquí 0x8000000X. Si el último bit es 1, ya está desactivado, lo haya decidido
    /// el usuario (0x80000001) o el propio Windows (0x80000003).
    /// </summary>
    public override bool YaAplicado(EntradaRespaldo actual) =>
        uint.TryParse(actual.Valor, CultureInfo.InvariantCulture, out uint valor) && (valor & 1) == 1;

    public override string DescribirObjetivo(EntradaRespaldo actual) =>
        "2147483649 (0x80000001), con fsutil behavior set disablelastaccess 1";

    public override void Aplicar(EntradaRespaldo actual)
    {
        ResultadoProceso resultado = Ejecutor.Sistema("fsutil.exe", "behavior", "set", "disablelastaccess", "1");
        if (!resultado.Correcto) throw new InvalidOperationException("fsutil: " + resultado.Motivo);
    }
}
