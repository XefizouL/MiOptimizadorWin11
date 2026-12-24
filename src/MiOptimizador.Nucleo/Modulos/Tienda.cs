using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <param name="Nombre">Como la conoce la persona.</param>
/// <param name="Paquete">Nombre interno, por ejemplo Microsoft.BingNews.</param>
/// <param name="Ficha">Su número en Microsoft Store.</param>
internal sealed record AppOpcional(string Nombre, string Paquete, string Ficha)
{
    /// <summary>true si Microsoft ya no la ofrece: su página se abre, pero puede que no deje instalarla.</summary>
    public bool Retirada { get; init; }
}

/// <summary>Abre en Microsoft Store la página oficial de las apps que quita este programa, para volver a instalarlas.</summary>
internal static class Tienda
{
    public static void Menu()
    {
        Consola.Titulo("VOLVER A INSTALAR UNA APP DESDE MICROSOFT STORE");
        Consola.Linea("  Mirando cuáles tienes...", ConsoleColor.DarkGray);
        AppOpcional[] apps = Modulo2Bloatware.AppsOpcionales;
        HashSet<string>? instaladas = BuscarInstaladas();
        for (int i = 0; i < apps.Length; i++)
        {
            string estado = instaladas is null ? "" : instaladas.Contains(apps[i].Paquete) ? "  [la tienes]" : "  [no la tienes]";
            string aviso = apps[i].Retirada ? "  (Microsoft la ha retirado: puede que ya no deje instalarla)" : "";
            Consola.Opcion((i + 1).ToString(), apps[i].Nombre + estado + aviso);
        }
        Consola.Opcion("0", "Volver");

        while (true)
        {
            string? elegida = Consola.LeerOpcion("¿Qué página abro?");
            if (elegida is null or "" or "0") return;
            if (int.TryParse(elegida, out int numero) && numero >= 1 && numero <= apps.Length) Abrir(apps[numero - 1]);
            else Consola.Aviso("No conozco esa opción.");
        }
    }

    /// <summary>Los paquetes de la lista que tiene la persona, o null si no se ha podido saber. Usa PowerShell: tarda.</summary>
    internal static HashSet<string>? BuscarInstaladas()
    {
        try
        {
            return AppsWindows.Buscar(Modulo2Bloatware.AppsOpcionales.Select(app => app.Paquete))
                .Where(app => !app.ParaCuentasNuevas)
                .Select(app => app.Nombre)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (InvalidOperationException)
        {
            return null; // No saberlo no impide abrir la página. El motivo ya está en el registro de actividad.
        }
    }

    /// <summary>Abre su página en Microsoft Store sin permisos de administrador, y dice qué hacer si no se abre.</summary>
    internal static void Abrir(AppOpcional app)
    {
        string enElNavegador = "https://apps.microsoft.com/detail/" + app.Ficha;
        try
        {
            Plataforma.Herramientas.Abrir("ms-windows-store://pdp/?ProductId=" + app.Ficha);
            Bitacora.Escribir("Página de la Tienda abierta: " + app.Paquete);
            Consola.Bien($"Se abre la página de {app.Nombre}. Pulsa allí el botón para instalarla.");
            Consola.Parrafo("Si no aparece, escribe esto en tu navegador: " + enElNavegador);
        }
        catch (Exception e)
        {
            Bitacora.Escribir("No se pudo abrir la Tienda: " + e.Message);
            Consola.Aviso("No puedo abrir la Tienda desde aquí. Escribe esto en tu navegador: " + enElNavegador);
        }
    }
}
