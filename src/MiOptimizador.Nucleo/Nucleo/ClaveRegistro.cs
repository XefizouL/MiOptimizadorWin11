using System.Globalization;
using System.Security;
using System.Text.Json;
using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Cómo llegar a cada parte del Registro de Windows.</summary>
internal static class ClaveRegistro
{
    public static RegistryKey Raiz(bool deUsuario) =>
        RegistryKey.OpenBaseKey(deUsuario ? RegistryHive.Users : RegistryHive.LocalMachine, RegistryView.Registry64);

    /// <summary>Ruta completa: los ajustes personales cuelgan del número de cuenta de la persona.</summary>
    public static string Completa(bool deUsuario, string ruta) =>
        deUsuario ? Sesion.Actual.Sid + @"\" + ruta : ruta;
}

/// <summary>El Registro de verdad.</summary>
internal sealed class RegistroDeWindows : IRegistro
{
    public ValorLeido? Leer(bool deUsuario, string ruta, string nombre)
    {
        using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario);
        using RegistryKey? clave = raiz.OpenSubKey(ClaveRegistro.Completa(deUsuario, ruta));
        object? dato = clave?.GetValue(nombre, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return clave is null || dato is null ? null : new ValorLeido(dato, clave.GetValueKind(nombre));
    }

    public bool ExisteClave(bool deUsuario, string ruta)
    {
        using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario);
        using RegistryKey? clave = raiz.OpenSubKey(ClaveRegistro.Completa(deUsuario, ruta));
        return clave is not null;
    }

    public IReadOnlyList<string> Nombres(bool deUsuario, string ruta) =>
        Enumerar(deUsuario, ruta, clave => clave.GetValueNames());

    public IReadOnlyList<string> Subclaves(bool deUsuario, string ruta) =>
        Enumerar(deUsuario, ruta, clave => clave.GetSubKeyNames());

    private static string[] Enumerar(bool deUsuario, string ruta, Func<RegistryKey, string[]> leer)
    {
        try
        {
            using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario);
            using RegistryKey? clave = raiz.OpenSubKey(ClaveRegistro.Completa(deUsuario, ruta));
            return clave is null ? [] : leer(clave);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }

    public void Escribir(bool deUsuario, string ruta, string nombre, object dato, RegistryValueKind tipo)
    {
        using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario);
        using RegistryKey clave = raiz.CreateSubKey(ClaveRegistro.Completa(deUsuario, ruta), writable: true);
        clave.SetValue(nombre, dato, tipo);
    }

    public void BorrarValor(bool deUsuario, string ruta, string nombre)
    {
        using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario);
        using RegistryKey? clave = raiz.OpenSubKey(ClaveRegistro.Completa(deUsuario, ruta), writable: true);
        clave?.DeleteValue(nombre, throwOnMissingValue: false);
    }

    public bool BorrarClaveSiEstaVacia(bool deUsuario, string ruta)
    {
        using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario);
        string completa = ClaveRegistro.Completa(deUsuario, ruta);
        using (RegistryKey? clave = raiz.OpenSubKey(completa))
        {
            if (clave is null) return true;
            if (clave.ValueCount > 0 || clave.SubKeyCount > 0) return false;
        }
        raiz.DeleteSubKey(completa, throwOnMissingSubKey: false);
        return true;
    }
}

/// <summary>Convierte los valores del Registro a texto (para el respaldo) y de vuelta, sin perder nada.</summary>
internal static class ValorRegistro
{
    public static string ATexto(object valor, RegistryValueKind tipo) => tipo switch
    {
        // Los números se guardan sin signo: 0x80000001 no debe acabar como un número negativo.
        RegistryValueKind.DWord => unchecked((uint)(int)valor).ToString(CultureInfo.InvariantCulture),
        RegistryValueKind.QWord => unchecked((ulong)(long)valor).ToString(CultureInfo.InvariantCulture),
        RegistryValueKind.String or RegistryValueKind.ExpandString => (string)valor,
        RegistryValueKind.MultiString => JsonSerializer.Serialize((string[])valor),
        _ => Convert.ToHexString((byte[])valor),
    };

    public static object DeTexto(string texto, RegistryValueKind tipo)
    {
        switch (tipo)
        {
            case RegistryValueKind.DWord:
                return unchecked((int)uint.Parse(texto, CultureInfo.InvariantCulture));
            case RegistryValueKind.QWord:
                return unchecked((long)ulong.Parse(texto, CultureInfo.InvariantCulture));
            case RegistryValueKind.String:
            case RegistryValueKind.ExpandString:
                return texto;
            case RegistryValueKind.MultiString:
                return JsonSerializer.Deserialize<string[]>(texto) ?? [];
            default:
                return Convert.FromHexString(texto);
        }
    }
}
