using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

internal sealed record AppDeInicio(string Nombre, string Origen, bool Habilitada);

/// <summary>Lista, en modo solo lectura, los programas que se abren solos al encender el equipo.</summary>
internal static class Arranque
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Aprobadas = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    private const string AppsDeTienda =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    public static List<AppDeInicio> Listar()
    {
        var apps = new List<AppDeInicio>();
        AgregarRun(apps, deUsuario: true, Run, "Run", "tu usuario");
        AgregarRun(apps, deUsuario: false, Run, "Run", "todo el equipo");
        AgregarRun(apps, deUsuario: false, Run32, "Run32", "todo el equipo");
        AgregarCarpeta(apps, deUsuario: true,
            Path.Combine(Sesion.Actual.Perfil, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup"));
        AgregarCarpeta(apps, deUsuario: false,
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));
        AgregarTienda(apps);
        return apps
            .OrderByDescending(a => a.Habilitada)
            .ThenBy(a => a.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static void AgregarRun(List<AppDeInicio> apps, bool deUsuario, string ruta, string grupo, string origen)
    {
        using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario);
        using RegistryKey? clave = raiz.OpenSubKey(ClaveRegistro.Completa(deUsuario, ruta));
        if (clave is null) return;
        foreach (string nombre in clave.GetValueNames())
        {
            if (nombre.Length == 0) continue;
            apps.Add(new AppDeInicio(nombre, origen, EstaHabilitada(deUsuario, grupo, nombre)));
        }
    }

    private static void AgregarCarpeta(List<AppDeInicio> apps, bool deUsuario, string carpeta)
    {
        if (!Directory.Exists(carpeta)) return;
        foreach (string archivo in Directory.EnumerateFiles(carpeta))
        {
            string nombre = Path.GetFileName(archivo);
            if (nombre.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            apps.Add(new AppDeInicio(Path.GetFileNameWithoutExtension(nombre), "carpeta Inicio",
                EstaHabilitada(deUsuario, "StartupFolder", nombre)));
        }
    }

    /// <summary>
    /// Las apps de la Tienda guardan su estado aparte: 2 (activada) o 4 (activada por una norma);
    /// cualquier otro número significa desactivada.
    /// </summary>
    private static void AgregarTienda(List<AppDeInicio> apps)
    {
        using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario: true);
        using RegistryKey? paquetes = raiz.OpenSubKey(ClaveRegistro.Completa(deUsuario: true, AppsDeTienda));
        if (paquetes is null) return;
        foreach (string paquete in paquetes.GetSubKeyNames())
        {
            using RegistryKey? clavePaquete = paquetes.OpenSubKey(paquete);
            if (clavePaquete is null) continue;
            foreach (string tarea in clavePaquete.GetSubKeyNames())
            {
                using RegistryKey? claveTarea = clavePaquete.OpenSubKey(tarea);
                if (claveTarea?.GetValue("State") is int estado)
                    apps.Add(new AppDeInicio(paquete.Split('_')[0], "app de la Tienda", estado is 2 or 4));
            }
        }
    }

    /// <summary>
    /// El Administrador de tareas apunta aquí lo que se desactiva: si el primer byte es impar, está desactivado.
    /// Si no hay nada apuntado, está activado.
    /// </summary>
    private static bool EstaHabilitada(bool deUsuario, string grupo, string nombre)
    {
        if (Plataforma.Registro.Leer(deUsuario, Aprobadas + grupo, nombre)?.Dato is not byte[] datos || datos.Length == 0) return true;
        return (datos[0] & 1) == 0;
    }
}
