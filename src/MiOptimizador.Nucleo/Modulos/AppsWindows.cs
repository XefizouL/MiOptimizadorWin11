using System.Text.RegularExpressions;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <param name="Nombre">Nombre interno de la app, por ejemplo Microsoft.BingNews.</param>
/// <param name="Paquete">Nombre completo con versión, que es lo que pide Windows para quitarla.</param>
/// <param name="ParaCuentasNuevas">true = la copia que Windows instala en las cuentas que se creen después.</param>
/// <param name="Protegida">true = Windows no permite quitarla.</param>
internal sealed record AppInstalada(string Nombre, string Paquete, bool ParaCuentasNuevas, bool Protegida);

/// <summary>Busca y quita apps de la Tienda por su nombre exacto, con los comandos oficiales de PowerShell.</summary>
internal static class AppsWindows
{
    /// <summary>Si el permiso de administrador es de otra cuenta, hay que decir de quién son las apps.</summary>
    private static string DeQuien => Sesion.Actual.EsLaMismaCuenta ? "" : $" -User '{Sesion.Actual.Sid}'";

    public static List<AppInstalada> Buscar(IEnumerable<string> nombres)
    {
        string lista = Lista(nombres);
        ResultadoProceso resultado = Ejecutor.PowerShell(
            $"$nombres = {lista}; " +
            "foreach ($n in $nombres) { " +
            $"foreach ($p in @(Get-AppxPackage -Name $n{DeQuien})) " +
            "{ 'USUARIO|' + $p.Name + '|' + $p.PackageFullName + '|' + $p.NonRemovable } }; " +
            "foreach ($p in @(Get-AppxProvisionedPackage -Online)) " +
            "{ if ($nombres -contains $p.DisplayName) { 'NUEVAS|' + $p.DisplayName + '|' + $p.PackageName + '|False' } }", 180);

        var apps = new List<AppInstalada>();
        foreach (string linea in resultado.Lineas)
        {
            string[] partes = linea.Split('|');
            if (partes.Length != 4 || partes[0] is not ("USUARIO" or "NUEVAS")) continue;
            apps.Add(new AppInstalada(partes[1], partes[2], partes[0] == "NUEVAS", partes[3] == "True"));
        }
        if (!resultado.Correcto)
        {
            Bitacora.Escribir("Aviso al buscar apps: " + resultado.Motivo);
            if (apps.Count == 0) throw new InvalidOperationException(resultado.Motivo);
        }
        return apps;
    }

    /// <returns>Resumen de lo que se ha quitado y lo que no.</returns>
    public static string Quitar(IReadOnlyCollection<AppInstalada> apps)
    {
        string deUsuario = Lista(apps.Where(a => !a.ParaCuentasNuevas).Select(a => a.Paquete));
        string paraNuevas = Lista(apps.Where(a => a.ParaCuentasNuevas).Select(a => a.Paquete));
        ResultadoProceso resultado = Ejecutor.PowerShell(
            $"foreach ($p in {deUsuario}) " +
            $"{{ try {{ Remove-AppxPackage -Package $p{DeQuien} -ErrorAction Stop; 'OK|' + $p }} " +
            "catch { 'ERROR|' + $p + '|' + $_.Exception.Message } }; " +
            $"foreach ($p in {paraNuevas}) " +
            "{ try { Remove-AppxProvisionedPackage -Online -PackageName $p -ErrorAction Stop | Out-Null; 'OK|' + $p } " +
            "catch { 'ERROR|' + $p + '|' + $_.Exception.Message } }", 600);

        var quitados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string linea in resultado.Lineas)
        {
            if (linea.StartsWith("OK|", StringComparison.Ordinal)) quitados.Add(linea[3..]);
            else if (linea.StartsWith("ERROR|", StringComparison.Ordinal)) Bitacora.Escribir("App no quitada: " + linea[6..]);
        }

        List<string> hechas = Nombres(apps.Where(a => quitados.Contains(a.Paquete)));
        List<string> fallidas = Nombres(apps.Where(a => !quitados.Contains(a.Paquete)));
        if (hechas.Count == 0)
            throw new InvalidOperationException("Windows no ha dejado quitar ninguna. " + resultado.Motivo);
        string resumen = "quitadas " + string.Join(", ", hechas);
        return fallidas.Count == 0 ? resumen : resumen + "; con errores " + string.Join(", ", fallidas);
    }

    public static List<string> Nombres(IEnumerable<AppInstalada> apps) =>
        apps.Select(a => a.Nombre).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();

    /// <summary>Lista para PowerShell. Solo deja pasar los caracteres que usan los nombres de las apps.</summary>
    private static string Lista(IEnumerable<string> nombres) =>
        "@(" + string.Join(",", nombres.Where(n => Regex.IsMatch(n, @"^[\w.~-]+$")).Select(n => $"'{n}'")) + ")";
}
