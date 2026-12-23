using System.Globalization;
using System.Text.RegularExpressions;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Reglas de Windows Update y de los programas que se abren solos al encender el equipo.</summary>
internal static partial class Auditoria
{
    private const string EnlaceUpdate = "ms-settings:windowsupdate";
    private const string TextoUpdate = "Configuración > Windows Update";
    private const string EnlaceInicio = "ms-settings:startupapps";
    private const string TextoInicio = "Configuración > Aplicaciones > Inicio";

    // ---------- Windows Update ----------

    private static Veredicto Actualizaciones(Contexto contexto)
    {
        var detalle = new List<string>();
        var rojos = new List<string>();
        var amarillos = new List<string>();
        var consejos = new List<string>();

        (bool leido, EstadoServicio? servicio) = Servicio("wuauserv");
        if (leido && servicio?.Inicio == TipoInicio.Deshabilitado)
        {
            rojos.Add("El servicio de Windows Update está desactivado: el equipo no recibe los parches de seguridad.");
            consejos.Add("Vuelve a activar Windows Update: Microsoft publica parches de seguridad cada mes. Si lo desactivó algún " +
                "programa de «optimización», deshaz ese cambio; si el equipo es de tu empresa o centro de estudios, pregunta a quien " +
                "lo administra.");
        }
        if (Dword(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate") == 1)
        {
            rojos.Add("Una directiva impide que Windows Update instale las actualizaciones automáticamente.");
            if (consejos.Count == 0)
            {
                consejos.Add("Si el equipo es tuyo, quita esa directiva (la suelen poner los programas de «optimización»). Si es de " +
                    "tu empresa o centro de estudios, las actualizaciones pueden llegar de otra forma: pregunta a quien lo administra.");
            }
        }

        UltimoParche parche = contexto.Fuentes.LeerUltimoParche();
        int? dias = parche.Fecha is DateTime fecha ? Math.Max(0, (DateTime.Today - fecha.Date).Days) : null;
        if (parche.Fecha is DateTime instalada && dias is int antiguedad)
        {
            string cual = parche.Kb.Length > 0 ? parche.Kb + ", " : "";
            detalle.Add($"Última actualización instalada: {cual}el {Fecha(instalada)} (hace {Dias(antiguedad)}).");
            if (antiguedad > 75)
            {
                rojos.Add($"La última actualización de Windows es de hace {Dias(antiguedad)}: faltan al menos dos meses de parches de seguridad.");
                consejos.Add("Abre Windows Update, pulsa «Buscar actualizaciones» e instala lo que salga.");
            }
            else if (antiguedad > 45)
            {
                amarillos.Add($"La última actualización de Windows es de hace {Dias(antiguedad)}: seguramente falta el parche de este mes.");
                consejos.Add("Abre Windows Update, pulsa «Buscar actualizaciones» e instala lo que salga.");
            }
        }
        else
        {
            detalle.Add("No se ha podido saber cuándo se instaló la última actualización. " + parche.Motivo);
        }

        if (FinDeLaPausa() is DateTime pausa)
        {
            amarillos.Add($"Las actualizaciones están en pausa hasta el {Fecha(pausa)}.");
            consejos.Add("Si no necesitas la pausa, pulsa «Reanudar actualizaciones» en Windows Update.");
        }
        if (ExisteClave(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")
            || ExisteClave(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending"))
        {
            amarillos.Add("Hay actualizaciones esperando a que reinicies el equipo.");
            consejos.Add("Reinicia el equipo cuando puedas para terminar de instalarlas.");
        }

        // El motivo más grave va en el resumen; los demás, en el detalle.
        List<string> motivos = [.. rojos, .. amarillos];
        detalle.AddRange(motivos.Skip(1));
        string? consejo = consejos.Count > 0 ? string.Join(" ", consejos.Distinct()) : null;
        if (rojos.Count > 0) return new Veredicto(Semaforo.Rojo, rojos[0], detalle, consejo);
        if (amarillos.Count > 0) return new Veredicto(Semaforo.Amarillo, amarillos[0], detalle, consejo);
        if (dias is int al)
            return new Veredicto(Semaforo.Verde, $"Windows está al día: la última actualización es de hace {Dias(al)}.", detalle);
        return new Veredicto(Semaforo.SinDatos, "No se ha podido comprobar si Windows está al día.", detalle,
            "Mira en Windows Update la fecha de la última actualización instalada.");
    }

    /// <returns>Hasta cuándo están en pausa las actualizaciones de seguridad, o null si no lo están.</returns>
    private static DateTime? FinDeLaPausa()
    {
        // Los guarda la página de Windows Update en hora UTC, como «2027-01-01T01:56:52Z». La pausa de las
        // actualizaciones grandes (PauseFeatureUpdatesEndTime) no frena los parches de seguridad: no se mira.
        const string Ruta = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
        DateTime? fin = null;
        foreach (string nombre in new[] { "PauseUpdatesExpiryTime", "PauseQualityUpdatesEndTime" })
        {
            if (Texto(Ruta, nombre) is string texto
                && DateTime.TryParse(texto.Trim(), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime fecha)
                && fecha > DateTime.UtcNow
                && (fin is null || fecha > fin))
            {
                fin = fecha;
            }
        }
        return fin?.ToLocalTime();
    }

    // ---------- Programas de inicio ----------

    /// <summary>Herramientas de Windows que sirven para abrir otra cosa: lo que importa es lo que abren.</summary>
    private static readonly HashSet<string> Lanzadores = new(StringComparer.OrdinalIgnoreCase)
    {
        "rundll32.exe", "regsvr32.exe", "mshta.exe", "wscript.exe", "cscript.exe", "cmd.exe", "powershell.exe", "pwsh.exe",
        "conhost.exe", "msiexec.exe", "explorer.exe",
    };

    /// <summary>Una ruta completa de un archivo que se puede ejecutar, dentro de una orden. Con comillas puede llevar espacios.</summary>
    private static readonly Regex RutaEnOrden = new(
        @"(?<![\w\\])(?<ruta>[A-Za-z]:\\[^""<>|*?\r\n]*?\.(?:exe|dll|ocx|cpl|scr|com|pif|js|jse|vbs|vbe|wsf|wsh|hta|ps1|bat|cmd|msi))(?=$|[\s"",])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Veredicto ProgramasDeInicio(Contexto contexto)
    {
        List<AppDeInicio> apps = Arranque.Listar();
        List<AppDeInicio> revisables = apps.Where(app => app.Habilitada && app.Sitio is not null).ToList();
        int deLaTienda = apps.Count(app => app.Habilitada && app.Sitio is null);
        int desactivadas = apps.Count(app => !app.Habilitada);

        string perfil = PerfilDeLaPersona();
        string temporal = TemporalDeLaPersona(perfil);
        try
        {
            temporal = Normalizar(temporal, contexto.Fuentes);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException)
        {
            temporal = ""; // Queda la comprobación de las carpetas temporales de Windows.
        }

        var revisadas = revisables.Select(app => RevisarEntrada(app, perfil, temporal, contexto.Fuentes)).ToList();
        int rojas = revisadas.Count(revisada => revisada.Estado == Semaforo.Rojo);
        int amarillas = revisadas.Count(revisada => revisada.Estado == Semaforo.Amarillo);
        var detalle = new List<string>
        {
            "Se mira si cada programa que se abre solo al encender está en una carpeta temporal (donde los programas normales casi " +
            "nunca se instalan) y si tiene una firma digital válida (la que dice quién lo ha hecho y que nadie lo ha modificado).",
        };
        detalle.AddRange(revisadas
            .OrderBy(revisada => revisada.Estado switch
            {
                Semaforo.Rojo => 0,
                Semaforo.Amarillo => 1,
                Semaforo.Verde => 2,
                _ => 3,
            })
            .Select(revisada => revisada.Estado switch
            {
                Semaforo.Rojo or Semaforo.Amarillo => InformeSeguridad.Etiqueta(revisada.Estado) + ": " + revisada.Texto,
                _ => revisada.Texto,
            }));
        if (deLaTienda > 0)
        {
            detalle.Add(deLaTienda == 1
                ? "1 app de la Tienda no se revisa: Windows ya comprueba su firma al instalarla."
                : $"{deLaTienda} apps de la Tienda no se revisan: Windows ya comprueba su firma al instalarlas.");
        }
        if (desactivadas > 0)
        {
            detalle.Add(desactivadas == 1
                ? "1 programa desactivado no se revisa: no se abre al encender."
                : $"{desactivadas} programas desactivados no se revisan: no se abren al encender.");
        }

        const string Consejo = "Esto solo informa: no se ha cambiado nada. Si no reconoces alguno, desactívalo en Configuración > " +
            "Aplicaciones > Inicio y analiza el equipo con tu antivirus.";
        if (rojas > 0)
        {
            return new Veredicto(Semaforo.Rojo, rojas == 1
                    ? "Un programa de inicio tiene señales de peligro."
                    : $"{rojas} programas de inicio tienen señales de peligro.", detalle,
                "Los programas normales casi nunca se abren desde una carpeta temporal ni llevan una firma alterada; es típico de " +
                "programas maliciosos. " + Consejo);
        }
        if (amarillas > 0)
        {
            return new Veredicto(Semaforo.Amarillo, amarillas == 1
                ? "Hay un programa de inicio que conviene revisar."
                : $"Hay {amarillas} programas de inicio que conviene revisar.", detalle, Consejo);
        }
        if (revisables.Count == 0)
            return new Veredicto(Semaforo.Verde, "Ningún programa se abre solo al encender, aparte de las apps de la Tienda.", detalle);
        // Si no se ha podido revisar ninguno, no se puede decir que estén bien.
        int sinRevisar = revisadas.Count(revisada => revisada.Estado == Semaforo.SinDatos);
        if (sinRevisar == revisables.Count)
        {
            return new Veredicto(Semaforo.SinDatos, sinRevisar == 1
                ? "No se ha podido revisar el programa que se abre al encender."
                : $"No se ha podido revisar ninguno de los {sinRevisar} programas que se abren al encender.", detalle);
        }
        string aparte = sinRevisar switch
        {
            0 => "",
            1 => " (1 no se ha podido revisar)",
            _ => $" ({sinRevisar} no se han podido revisar)",
        };
        return new Veredicto(Semaforo.Verde, revisables.Count == 1
            ? "El programa que se abre al encender no da señales de peligro."
            : $"Ninguno de los {revisables.Count} programas que se abren al encender da señales de peligro{aparte}.", detalle);
    }

    /// <summary>Revisa una entrada. Si algo falla, solo esa entrada queda sin revisar.</summary>
    private static (Semaforo Estado, string Texto) RevisarEntrada(AppDeInicio app, string perfil, string temporal,
        IFuentesSeguridad fuentes)
    {
        SitioDeInicio sitio = app.Sitio!;
        string nombre = $"«{app.Nombre}» ({(sitio.Run is null ? "carpeta Inicio, " : "")}" +
            $"{(sitio.DeUsuario ? "solo tu cuenta" : "todo el equipo")})";
        try
        {
            string orden = sitio.Run is string run
                ? Plataforma.Registro.Leer(sitio.DeUsuario, run, app.Entrada)?.Dato as string ?? ""
                : app.Ejecutable;
            string expandida = ExpandirDeLaPersona(orden, perfil, temporal);

            if (app.Ejecutable.Length == 0)
            {
                if (sitio.Run is null)
                    return (Semaforo.SinDatos, $"{nombre}: no se ha podido saber a qué programa lleva el acceso directo.");
                Match supuesto = RutaEnOrden.Match(expandida);
                bool enTemporalAntes = supuesto.Success
                    && EnCarpetaTemporal(Normalizar(supuesto.Groups["ruta"].Value, fuentes), temporal, fuentes);
                return (Semaforo.Amarillo, $"{nombre}: el programa al que apunta ya no existe" +
                    (enTemporalAntes ? " (estaba en una carpeta temporal)" : "") + ". Si no sabes qué era, puedes desactivarlo.");
            }

            string ruta = Normalizar(app.Ejecutable, fuentes);
            if (EsLanzador(ruta))
            {
                // Lo que de verdad se abre es lo que va detrás: «rundll32.exe C:\...\algo.dll,Funcion».
                string? objetivo = RutaEnOrden.Matches(expandida)
                    .Select(encontrado => encontrado.Groups["ruta"].Value)
                    .FirstOrDefault(candidato => !EsLanzador(candidato));
                if (objetivo is null)
                {
                    return (Semaforo.Amarillo, $"{nombre}: usa «{Path.GetFileName(ruta)}», una herramienta de Windows, para " +
                        $"abrir algo que no se ha podido revisar ({orden}).");
                }
                ruta = Normalizar(objetivo, fuentes);
                if (!File.Exists(ruta)) return (Semaforo.Amarillo, $"{nombre}: abre un archivo que ya no existe ({ruta}).");
            }

            bool enTemporal = EnCarpetaTemporal(ruta, temporal, fuentes);
            FirmaDeArchivo firma = fuentes.ComprobarFirma(ruta);
            Semaforo segunFirma = FirmaDigital.Calificar(firma.Codigo);
            Semaforo estado = (enTemporal, segunFirma) switch
            {
                (true, Semaforo.Verde or Semaforo.SinDatos) => Semaforo.Amarillo, // en Temp, aunque firmado: algo a medias
                (true, _) => Semaforo.Rojo,                                        // en Temp y sin firma, o con la firma mal
                (false, Semaforo.SinDatos) => Semaforo.SinDatos,                   // no se ha podido comprobar: no cuenta
                (false, _) => segunFirma,
            };
            var partes = new List<string>();
            if (enTemporal) partes.Add("está en una carpeta temporal");
            partes.Add(segunFirma == Semaforo.Verde && firma.Firmante.Length > 0
                ? $"tiene firma digital válida de «{firma.Firmante}»"
                : FirmaDigital.Explicar(firma.Codigo));
            return (estado, $"{nombre}: {string.Join(" y ", partes)} ({ruta}).");
        }
        catch (Exception e)
        {
            // Una entrada rara no debe dejar sin revisar las demás.
            Bitacora.Escribir($"Auditoría de seguridad, programa de inicio «{app.Nombre}»: {e.GetType().Name}: {e.Message}");
            return (Semaforo.SinDatos, $"{nombre}: no se ha podido revisar. {Motivo(e)}");
        }
    }

    private static bool EsLanzador(string ruta)
    {
        string archivo = Path.GetFileName(ruta);
        return Lanzadores.Contains(archivo)
            && (ruta.StartsWith(Rutas.Windows + @"\", StringComparison.OrdinalIgnoreCase)
                || archivo.Equals("pwsh.exe", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Ruta completa y con los nombres largos, para poder comparar carpetas.</summary>
    private static string Normalizar(string ruta, IFuentesSeguridad fuentes) => fuentes.RutaLarga(Path.GetFullPath(ruta.Trim()));

    private static bool EnCarpetaTemporal(string ruta, string temporal, IFuentesSeguridad fuentes) =>
        (temporal.Length > 0 && ruta.StartsWith(Path.TrimEndingDirectorySeparator(temporal) + @"\", StringComparison.OrdinalIgnoreCase))
        || fuentes.EstaEnCarpetaTemporalDelSistema(ruta);

    /// <summary>La carpeta personal de quien usa el equipo, aunque el permiso de administrador sea de otra cuenta.</summary>
    private static string PerfilDeLaPersona()
    {
        try
        {
            return Sesion.Actual.Perfil;
        }
        catch (Exception e) when (e is InvalidOperationException or System.Security.SecurityException or UnauthorizedAccessException
                                      or IOException)
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
    }

    /// <summary>
    /// La carpeta temporal (%TEMP%) de quien usa el equipo, de su parte del Registro. Si no está apuntada, la de siempre.
    /// </summary>
    private static string TemporalDeLaPersona(string perfil)
    {
        foreach (string nombre in new[] { "TEMP", "TMP" })
        {
            try
            {
                if (Valor(true, "Environment", nombre) is string crudo && crudo.Trim().Length > 0)
                    return ExpandirDeLaPersona(crudo.Trim(), perfil, Path.Combine(perfil, @"AppData\Local\Temp"));
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                break; // Si Windows no deja leerla, se usa la de siempre.
            }
        }
        return Path.Combine(perfil, @"AppData\Local\Temp");
    }

    /// <summary>
    /// Cambia las variables de la persona (%USERPROFILE%, %APPDATA%, %LOCALAPPDATA%, %TEMP%) por sus carpetas, y las
    /// demás (%SystemRoot%, %ProgramFiles%...) por las de Windows.
    /// </summary>
    private static string ExpandirDeLaPersona(string texto, string perfil, string temporal)
    {
        (string Variable, string Carpeta)[] personales =
        [
            ("%USERPROFILE%", perfil),
            ("%APPDATA%", Path.Combine(perfil, @"AppData\Roaming")),
            ("%LOCALAPPDATA%", Path.Combine(perfil, @"AppData\Local")),
            ("%TEMP%", temporal),
            ("%TMP%", temporal),
        ];
        foreach ((string variable, string carpeta) in personales)
            texto = texto.Replace(variable, carpeta, StringComparison.OrdinalIgnoreCase);
        return Environment.ExpandEnvironmentVariables(texto);
    }
}
