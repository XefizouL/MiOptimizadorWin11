using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Módulo 1: enseña qué consume memoria y qué se abre solo. No cambia nada.</summary>
internal static class Modulo1Diagnostico
{
    /// <summary>Resumen que se ve al abrir el programa.</summary>
    public static void Resumen(Equipo equipo)
    {
        UsoMemoria memoria = UsoMemoria.Leer();
        Consola.Seccion("TU EQUIPO");
        Consola.Campo("Windows", TextoWindows(equipo), equipo.EsWindows11 ? null : ConsoleColor.Red);
        Consola.Campo("Procesador", equipo.Procesador);
        Consola.Campo("Memoria RAM",
            $"{equipo.RamInstaladaGb:0.#} GB instalados, {memoria.Porcentaje} % en uso ({memoria.LibreGb:0.#} GB libres)");
        Consola.Campo("Tipo de equipo", equipo.TieneBateria ? "portátil (con batería)" : "de mesa (sin batería)");
        Consola.Campo("Reposo moderno (S0)", equipo.ModernStandby ? "sí" : "no");
        Consola.Campo("Disco de Windows", equipo.Disco switch
        {
            TipoDisco.Ssd => "SSD (rápido, sin piezas móviles)",
            TipoDisco.Hdd => "HDD (con plato giratorio)",
            _ => "no se ha podido saber",
        });
        Consola.Campo("Seguridad VBS", Modulo5Juegos.TextoVbs(equipo));
        Consola.Campo("Integridad de memoria", Modulo5Juegos.TextoIntegridad(equipo));
        Consola.Campo("Ajustes personales de", Sesion.Actual.Nombre);
        if (!Sesion.Actual.EsLaMismaCuenta)
        {
            Consola.Aviso("El permiso de administrador es de otra cuenta. Los ajustes personales se aplicarán a " +
                Sesion.Actual.Nombre + ".");
        }

        List<GrupoApp> apps = Procesos.Agrupar();
        MostrarApps(apps, 8, conDetalle: false);
        MostrarWebView2(apps, 5);
        AnotarAnalisis(equipo);
    }

    /// <summary>Apunta en el registro de actividad cómo es el equipo. La ventana lo apunta igual que la consola.</summary>
    public static void AnotarAnalisis(Equipo equipo) =>
        Bitacora.Escribir($"Análisis: {TextoWindows(equipo)}; {equipo.RamInstaladaGb:0.#} GB; " +
            $"batería: {equipo.TieneBateria}; S0: {equipo.ModernStandby}; disco: {equipo.Disco}; VBS: {equipo.EstadoVbs}");

    /// <summary>Opción M1 del menú.</summary>
    public static void Detalle()
    {
        Consola.Titulo("MÓDULO 1 · RAM, arranque y WebView2 (solo lectura)");
        List<GrupoApp> apps = Procesos.Agrupar();
        MostrarApps(apps, 20, conDetalle: true);
        MostrarWebView2(apps, 20);
        MostrarArranque();
        MostrarGuia();
    }

    /// <summary>Qué Windows es, en una línea: nombre, edición, versión y compilación.</summary>
    internal static string TextoWindows(Equipo equipo)
    {
        string numero = $"compilación {equipo.Compilacion}.{equipo.Revision}";
        if (equipo.EsServidor) return $"Windows Server ({numero})";
        string nombre = equipo.EsWindows11 ? "Windows 11" : "Windows anterior al 11";
        return $"{nombre} {equipo.Edicion} {equipo.Version} ({numero})";
    }

    private static void MostrarApps(List<GrupoApp> apps, int cuantas, bool conDetalle)
    {
        Consola.Seccion("APPS QUE MÁS MEMORIA USAN AHORA (cada una sumada con los procesos que abre)");
        Consola.Linea("         MB  Procesos  Aplicación", ConsoleColor.DarkGray);
        foreach (GrupoApp app in apps.Take(cuantas))
        {
            string marca = app.EsDeWindows ? "[Windows: no cerrar]" : app.TieneVentana ? "[abierta]" : "[segundo plano]";
            Consola.Linea($"  {Megas(app.Bytes),9}  {app.Miembros.Count,8}  {app.NombreVisible()}  {marca}",
                app.EsDeWindows ? ConsoleColor.DarkGray : null);
            if (conDetalle && app.Miembros.Count > 1)
                Consola.Linea($"                       {app.Contenido()}", ConsoleColor.DarkGray);
        }
    }

    private static void MostrarWebView2(List<GrupoApp> apps, int cuantas)
    {
        List<GrupoApp> conWebView2 = apps
            .Where(app => app.CuantosWebView2 > 0)
            .OrderByDescending(app => app.BytesWebView2)
            .ToList();
        Consola.Seccion("WEBVIEW2 (el navegador que algunas apps llevan dentro)");
        if (conWebView2.Count == 0)
        {
            Consola.Linea("  Ninguna app lo está usando ahora.");
            return;
        }

        int procesos = conWebView2.Sum(app => app.CuantosWebView2);
        Consola.Linea($"  En total: {procesos} procesos y {Megas(conWebView2.Sum(app => app.BytesWebView2))} MB. " +
            $"Apps que lo usan: {conWebView2.Count}");
        foreach (GrupoApp app in conWebView2.Take(cuantas))
            Consola.Linea($"  {Megas(app.BytesWebView2),9} MB  {app.CuantosWebView2,3} procesos  {app.NombreVisible()}");
    }

    private static void MostrarArranque()
    {
        List<AppDeInicio> apps = Arranque.Listar();
        Consola.Seccion("SE ABREN SOLAS AL ENCENDER EL EQUIPO");
        List<AppDeInicio> activas = apps.Where(app => app.Habilitada).ToList();
        if (activas.Count == 0) Consola.Linea("  Ninguna.");
        foreach (AppDeInicio app in activas) Consola.Linea($"    - {app.Nombre}  ({app.Origen})");

        List<AppDeInicio> apagadas = apps.Where(app => !app.Habilitada).ToList();
        if (apagadas.Count == 0) return;
        Consola.Seccion("Ya desactivadas");
        Consola.Parrafo(string.Join(", ", apagadas.Select(app => app.Nombre)), 4, ConsoleColor.DarkGray);
    }

    private static void MostrarGuia()
    {
        Consola.Seccion("QUÉ PUEDES HACER");
        Consola.Parrafo("1. Cerrar una app libera su memoria ahora. Quitarla del arranque evita que vuelva a abrirse sola.", 4);
        Consola.Parrafo("2. Para quitarla del arranque usa la opción M7. También puedes hacerlo tú: Ctrl + Mayús + Esc > " +
            "Aplicaciones de arranque > clic derecho en la app > Deshabilitar.", 4);
        Consola.Parrafo("3. WebView2 no se desinstala: muchas apps dejarían de funcionar. Para que gaste menos, cierra " +
            "o quita del arranque la app que lo usa.", 4);
        Consola.Parrafo("4. No cierres lo marcado como [Windows: no cerrar].", 4);
        Consola.Parrafo("5. Tener RAM ocupada no es malo: Windows la usa para ir más rápido y la suelta cuando otro " +
            "programa la pide. Preocúpate si pasa del 85 % y el equipo va lento.", 4);
    }

    private static string Megas(long bytes) => (bytes / 1048576.0).ToString("N0");
}
