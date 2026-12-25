using System.Globalization;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Rastros que suele dejar el malware para quedarse en el equipo o borrar sus huellas: suscripciones de WMI, programas
/// desviados (IFEO), servicios con la ruta sin comillas, tareas programadas raras, trabajos de BITS y eventos de los
/// últimos 30 días. Solo lee: no borra, no para y no cambia nada de lo que encuentra.
/// </summary>
internal static partial class Auditoria
{
    private static readonly TimeSpan UltimosTreintaDias = TimeSpan.FromDays(30);

    private const string Analizar = "analiza el equipo con tu antivirus (en Seguridad de Windows, «Examen sin conexión de " +
        "Microsoft Defender») o pide ayuda a alguien de confianza.";

    private const string ConsejoDeRastros = "Esto solo informa: no se ha cambiado nada. Si no reconoces algo, no lo borres a " +
        "ciegas: " + Analizar;

    // ---------- Suscripciones permanentes de WMI ----------

    private static Veredicto SuscripcionesWmi(Contexto contexto)
    {
        LecturaWmiPermanente lectura = contexto.Fuentes.LeerSuscripcionesWmi();
        if (lectura.Filtros is null && lectura.Consumidores is null && lectura.Enlaces is null)
        {
            return new Veredicto(Semaforo.SinDatos, "No se han podido leer las suscripciones de WMI.",
                [lectura.Motivo.Length > 0 ? lectura.Motivo : "Windows no ha contestado."]);
        }
        var detalle = new List<string>
        {
            "Una suscripción de WMI hace que Windows ejecute algo solo cuando pasa un suceso (al encender, cada cierto tiempo…). " +
            "Casi ningún programa normal la usa; el malware sí, para volver a arrancar aunque lo borres.",
        };
        if (lectura.Motivo.Length > 0) detalle.Add(Linea(Semaforo.Info, "Parte no se ha podido leer: " + lectura.Motivo));

        // La de fábrica: «SCM Event Log Filter» → «SCM Event Log Consumer» (apunta en el registro los fallos de servicios).
        static bool DeFabrica(string nombre) =>
            nombre.Equals("SCM Event Log Filter", StringComparison.OrdinalIgnoreCase)
            || nombre.Equals("SCM Event Log Consumer", StringComparison.OrdinalIgnoreCase);

        List<(string Filtro, string Consumidor)> enlaces = (lectura.Enlaces ?? [])
            .Select(enlace => (Filtro: NombreEnReferencia(enlace.Filtro), Consumidor: NombreEnReferencia(enlace.Consumidor)))
            .Where(enlace => !(DeFabrica(enlace.Filtro) && DeFabrica(enlace.Consumidor)))
            .ToList();
        var estados = new List<Semaforo>();
        foreach (ConsumidorWmi consumidor in (lectura.Consumidores ?? []).Where(consumidor => !DeFabrica(consumidor.Nombre)))
        {
            List<string> filtros = enlaces
                .Where(enlace => enlace.Consumidor.Equals(consumidor.Nombre, StringComparison.OrdinalIgnoreCase))
                .Select(enlace => enlace.Filtro)
                .ToList();
            bool enlazado = filtros.Count > 0;
            string que = consumidor.Orden is string orden && orden.Length > 0 ? $": {orden}" : "";
            string cuando = enlazado ? $" (se lanza con «{string.Join("», «", filtros)}»)" : " (no está enlazado a ningún suceso)";
            (Semaforo estado, string texto) = consumidor.Clase switch
            {
                "ActiveScriptEventConsumer" => (Semaforo.Rojo, $"«{consumidor.Nombre}» ejecuta un script{que}{cuando}."),
                "CommandLineEventConsumer" => (enlazado ? Semaforo.Rojo : Semaforo.Amarillo,
                    $"«{consumidor.Nombre}» ejecuta un programa{que}{cuando}."),
                _ => (Semaforo.Info, $"«{consumidor.Nombre}» ({consumidor.Clase}){cuando}."),
            };
            estados.Add(estado);
            detalle.Add(Linea(estado, texto));
        }
        IEnumerable<FiltroWmi> sueltos = (lectura.Filtros ?? [])
            .Where(filtro => !DeFabrica(filtro.Nombre)
                             && !enlaces.Any(enlace => enlace.Filtro.Equals(filtro.Nombre, StringComparison.OrdinalIgnoreCase)));
        foreach (FiltroWmi filtro in sueltos)
        {
            estados.Add(Semaforo.Info);
            detalle.Add(Linea(Semaforo.Info, $"Suceso «{filtro.Nombre}» sin nada que lanzar: {filtro.Consulta}"));
        }

        Semaforo peor = Peor(estados);
        if (estados.Count == 0)
            return new Veredicto(Semaforo.Verde, "Solo está la suscripción de WMI que trae Windows.", detalle) { EsLista = true };
        string resumen = peor switch
        {
            Semaforo.Rojo => "Hay suscripciones de WMI que ejecutan programas o scripts: es una forma típica de esconder malware.",
            Semaforo.Amarillo => "Hay una orden de WMI preparada para ejecutar un programa.",
            _ => "Hay suscripciones de WMI que no ejecutan nada (suelen ser de programas de empresa o de diagnóstico).",
        };
        return new Veredicto(peor, resumen, detalle, peor == Semaforo.Info ? null : ConsejoDeRastros) { EsLista = true };
    }

    /// <summary>
    /// El nombre de una referencia de WMI: de «\\EQUIPO\root\subscription:__EventFilter.Name="Algo"» saca «Algo».
    /// </summary>
    internal static string NombreEnReferencia(string referencia)
    {
        int inicio = referencia.IndexOf("Name=\"", StringComparison.OrdinalIgnoreCase);
        if (inicio < 0) return referencia;
        inicio += "Name=\"".Length;
        int fin = referencia.IndexOf('"', inicio);
        return (fin < 0 ? referencia[inicio..] : referencia[inicio..fin]).Replace("\\\\", "\\");
    }

    // ---------- Programas desviados (IFEO) ----------

    /// <summary>Programas que se pueden abrir desde la pantalla de bloqueo: desviarlos da una puerta trasera sin contraseña.</summary>
    private static readonly HashSet<string> ProgramasDeAccesibilidad = new(StringComparer.OrdinalIgnoreCase)
    {
        "sethc.exe", "utilman.exe", "osk.exe", "magnify.exe", "narrator.exe", "displayswitch.exe", "atbroker.exe",
    };

    private static Veredicto ProgramasDesviados()
    {
        const string Ifeo = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";
        const string Ifeo32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";
        const string SalidaSilenciosa = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SilentProcessExit";
        var detalle = new List<string>
        {
            "Windows permite decir «cuando se abra este programa, abre este otro en su lugar» (Image File Execution Options). " +
            "Lo usan herramientas como Process Explorer, pero también el malware para esconderse o para dejar una puerta trasera.",
        };
        var estados = new List<Semaforo>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raiz in new[] { Ifeo, Ifeo32 })
        {
            foreach (string programa in Plataforma.Registro.Subclaves(false, raiz))
            {
                if (programa.Equals("Your Image File Name Here without a path", StringComparison.OrdinalIgnoreCase)) continue;
                string ruta = $@"{raiz}\{programa}";
                if (Texto(ruta, "Debugger") is string desvio && desvio.Trim().Length > 0 && vistos.Add(programa + "|" + desvio))
                {
                    Semaforo estado = ProgramasDeAccesibilidad.Contains(programa) ? Semaforo.Rojo : Semaforo.Amarillo;
                    estados.Add(estado);
                    detalle.Add(Linea(estado, $"Al abrir «{programa}» se abre en su lugar: {desvio.Trim()}" + (estado == Semaforo.Rojo
                        ? " (se puede abrir desde la pantalla de bloqueo, sin contraseña)."
                        : ".")));
                }
                // FLG_MONITOR_SILENT_PROCESS_EXIT (0x200): al cerrarse el programa, Windows lanza otro.
                if (Dword(ruta, "GlobalFlag") is int bandera && (bandera & 0x200) != 0
                    && Texto($@"{SalidaSilenciosa}\{programa}", "MonitorProcess") is string monitor && monitor.Trim().Length > 0)
                {
                    estados.Add(Semaforo.Amarillo);
                    detalle.Add(Linea(Semaforo.Amarillo, $"Cuando se cierra «{programa}», Windows lanza: {monitor.Trim()}."));
                }
            }
        }
        Semaforo peor = Peor(estados);
        if (estados.Count == 0)
            return new Veredicto(Semaforo.Verde, "Ningún programa está desviado a otro.", detalle) { EsLista = true };
        return new Veredicto(peor, peor == Semaforo.Rojo
            ? "Hay programas de la pantalla de bloqueo desviados a otro: es una puerta trasera conocida."
            : $"Hay {Cuantos(estados.Count, "programa desviado", "programas desviados")} a otro.", detalle,
            "Si es Process Explorer (sustituye al Administrador de tareas) o una herramienta que instalaste, es normal. " +
            ConsejoDeRastros) { EsLista = true };
    }

    // ---------- Servicios con la ruta sin comillas ----------

    private static Veredicto ServiciosSinComillas()
    {
        const string Servicios = @"SYSTEM\CurrentControlSet\Services";
        var detalle = new List<string>
        {
            "Si la ruta de un servicio tiene espacios y no va entre comillas, Windows prueba antes otras rutas más cortas: con " +
            "«C:\\Program Files\\Mi App\\servicio.exe» busca primero «C:\\Program.exe». Quien pueda dejar un archivo ahí lo " +
            "haría arrancar con todos los permisos.",
        };
        var encontrados = new List<string>();
        foreach (string servicio in Plataforma.Registro.Subclaves(false, Servicios))
        {
            string ruta = $@"{Servicios}\{servicio}";
            // Solo los servicios con programa propio (0x10) o compartido (0x20): los controladores van aparte.
            if (Dword(ruta, "Type") is not int tipo || (tipo & 0x30) == 0) continue;
            if (Texto(ruta, "ImagePath") is not string imagen || RutaSinComillas(imagen) is null) continue;
            encontrados.Add($"{servicio}: {imagen.Trim()}");
        }
        if (encontrados.Count == 0)
            return new Veredicto(Semaforo.Verde, "Todos los servicios con espacios en la ruta la tienen entre comillas.", detalle);
        detalle.AddRange(encontrados.Take(LineasMaximas).Select(texto => Linea(Semaforo.Amarillo, texto)));
        if (encontrados.Count > LineasMaximas) detalle.Add($"Y {encontrados.Count - LineasMaximas} más.");
        return new Veredicto(Semaforo.Amarillo, $"Hay {Cuantos(encontrados.Count, "servicio", "servicios")} con la ruta sin " +
            "comillas.", detalle, "Normalmente solo los administradores pueden escribir en esas carpetas, así que el riesgo es " +
            "bajo. Avisa al fabricante del programa, o pon la ruta entre comillas en el valor ImagePath del servicio (con ayuda: " +
            "es el Registro).") { EsLista = true };
    }

    /// <returns>
    /// El programa si la ruta está sin comillas, tiene un espacio antes de «.exe», es completa y está fuera de la carpeta de
    /// Windows; si no, null.
    /// </returns>
    internal static string? RutaSinComillas(string imagen)
    {
        string orden = imagen.Trim();
        if (orden.Length == 0 || orden.StartsWith('"')) return null;
        int exe = orden.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe < 0) return null;
        string programa = orden[..(exe + 4)];
        if (!programa.Contains(' ')) return null;
        string expandido = Environment.ExpandEnvironmentVariables(programa);
        if (expandido.StartsWith(@"\??\", StringComparison.Ordinal)) expandido = expandido[4..];
        if (!Path.IsPathFullyQualified(expandido)) return null;
        string windows = Path.TrimEndingDirectorySeparator(Rutas.Windows);
        if (expandido.StartsWith(windows + @"\", StringComparison.OrdinalIgnoreCase)) return null;
        return expandido;
    }

    // ---------- Tareas programadas ----------

    private static Veredicto TareasProgramadas(Contexto contexto)
    {
        LecturaTareas lectura = contexto.Fuentes.LeerTareas();
        if (lectura.Tareas is not IReadOnlyList<TareaProgramada> tareas)
        {
            return new Veredicto(Semaforo.SinDatos, "No se han podido leer las tareas programadas.",
                [lectura.Motivo.Length > 0 ? lectura.Motivo : "Windows no ha dejado leerlas."]);
        }
        string perfil = PerfilDeLaPersona();
        string temporal = TemporalDeLaPersona(perfil);
        string roaming = Path.Combine(perfil, @"AppData\Roaming");
        var detalle = new List<string>
        {
            "Una tarea programada abre un programa a ciertas horas o al encender. Se miran las señales típicas del malware: " +
            "programas en carpetas temporales o sin firma en AppData, PowerShell con órdenes escondidas (-EncodedCommand) y " +
            "mshta o rundll32 abriendo cosas de fuera de Windows.",
        };
        var hallazgos = new List<(Semaforo Estado, string Texto)>();
        int activas = 0;
        foreach (TareaProgramada tarea in tareas.Where(tarea => tarea.Habilitada))
        {
            activas++;
            foreach (AccionDeTarea accion in tarea.Acciones)
            {
                if (RevisarAccion(tarea.Ruta, accion, perfil, temporal, roaming, contexto.Fuentes) is { } hallazgo)
                    hallazgos.Add(hallazgo);
            }
        }
        if (lectura.SinLeer > 0)
            detalle.Add(Linea(Semaforo.Info, $"{Cuantos(lectura.SinLeer, "tarea no se ha podido leer", "tareas no se han podido leer")}."));
        if (lectura.Motivo.Length > 0) detalle.Add(Linea(Semaforo.Info, lectura.Motivo));
        if (hallazgos.Count == 0)
        {
            string resumenSinPeligro = activas switch
            {
                0 => "No hay tareas programadas activas.",
                1 => "La única tarea programada activa no da señales de peligro.",
                _ => $"Ninguna de las {activas} tareas programadas activas da señales de peligro.",
            };
            return new Veredicto(Semaforo.Verde, resumenSinPeligro, detalle) { EsLista = true };
        }
        List<(Semaforo Estado, string Texto)> ordenados = hallazgos
            .OrderByDescending(hallazgo => hallazgo.Estado == Semaforo.Rojo)
            .ThenByDescending(hallazgo => hallazgo.Estado == Semaforo.Amarillo)
            .ToList();
        detalle.AddRange(ordenados.Take(LineasMaximas).Select(hallazgo => Linea(hallazgo.Estado, hallazgo.Texto)));
        if (ordenados.Count > LineasMaximas) detalle.Add($"Y {ordenados.Count - LineasMaximas} más.");
        Semaforo peor = Peor(ordenados.Select(hallazgo => hallazgo.Estado));
        string resumen = peor switch
        {
            Semaforo.Rojo => "Hay tareas programadas con señales de peligro.",
            Semaforo.Amarillo => "Hay tareas programadas que conviene revisar.",
            _ => "Hay tareas programadas que abren programas desde AppData (suelen ser actualizadores).",
        };
        return new Veredicto(peor, resumen, detalle, peor == Semaforo.Info ? null : "Se ven en el «Programador de tareas» " +
            "(taskschd.msc). " + ConsejoDeRastros) { EsLista = true };
    }

    /// <returns>El color y la explicación si la acción da alguna señal; null si parece normal. Nunca lanza.</returns>
    private static (Semaforo Estado, string Texto)? RevisarAccion(string tarea, AccionDeTarea accion, string perfil,
        string temporal, string roaming, IFuentesSeguridad fuentes)
    {
        try
        {
            string programa = ExpandirDeLaPersona(accion.Programa.Trim().Trim('"'), perfil, temporal);
            string argumentos = ExpandirDeLaPersona(accion.Argumentos, perfil, temporal);
            string archivo = Path.GetFileName(programa);
            string quien = $"«{tarea}»";
            if (archivo.Equals("mshta.exe", StringComparison.OrdinalIgnoreCase)
                && new[] { "http:", "https:", "javascript:", "vbscript:" }.Any(marca => argumentos.Contains(marca, StringComparison.OrdinalIgnoreCase)))
            {
                return (Semaforo.Rojo, $"{quien}: mshta abre código de Internet o un script ({Recortar(argumentos)}).");
            }
            if ((archivo.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase) || archivo.Equals("pwsh.exe", StringComparison.OrdinalIgnoreCase)
                 || archivo.Equals("powershell", StringComparison.OrdinalIgnoreCase) || archivo.Equals("pwsh", StringComparison.OrdinalIgnoreCase))
                && TieneOrdenCodificada(argumentos))
            {
                return (Semaforo.Rojo, $"{quien}: PowerShell con una orden escondida (-EncodedCommand).");
            }
            bool enTemporal = programa.Length > 0 && Path.IsPathFullyQualified(programa)
                              && (EnCarpeta(programa, temporal) || fuentes.EstaEnCarpetaTemporalDelSistema(programa));
            if (archivo.Equals("rundll32.exe", StringComparison.OrdinalIgnoreCase)
                && RutaEnOrden.Match(argumentos) is { Success: true } dll)
            {
                string biblioteca = dll.Groups["ruta"].Value;
                bool dllEnTemporal = EnCarpeta(biblioteca, temporal) || fuentes.EstaEnCarpetaTemporalDelSistema(biblioteca);
                if (dllEnTemporal) return (Semaforo.Rojo, $"{quien}: rundll32 abre una biblioteca de una carpeta temporal ({biblioteca}).");
                if (!EsDeWindowsOProgramas(biblioteca))
                    return (Semaforo.Amarillo, $"{quien}: rundll32 abre una biblioteca de fuera de Windows ({biblioteca}).");
            }
            bool enRoaming = programa.Length > 0 && EnCarpeta(programa, roaming);
            if (!enTemporal && !enRoaming) return null;
            Semaforo firma = File.Exists(programa) ? FirmaDigital.Calificar(fuentes.ComprobarFirma(programa).Codigo) : Semaforo.SinDatos;
            bool firmado = firma == Semaforo.Verde;
            if (enTemporal)
            {
                return firmado
                    ? (Semaforo.Amarillo, $"{quien}: abre un programa de una carpeta temporal, aunque firmado ({programa}).")
                    : (Semaforo.Rojo, $"{quien}: abre un programa de una carpeta temporal y sin firma válida ({programa}).");
            }
            return firmado
                ? (Semaforo.Info, $"{quien}: abre un programa firmado de AppData\\Roaming ({programa}).")
                : (Semaforo.Amarillo, $"{quien}: abre un programa sin firma válida de AppData\\Roaming ({programa}).");
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>-e, -ec, -en, -enc… -EncodedCommand (PowerShell acepta cualquier principio del nombre), con - o /.</summary>
    internal static bool TieneOrdenCodificada(string argumentos)
    {
        foreach (string parte in argumentos.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (parte.Length < 2 || (parte[0] != '-' && parte[0] != '/' && parte[0] != '–')) continue;
            string nombre = parte.TrimStart('-', '/', '–').ToLowerInvariant();
            int dosPuntos = nombre.IndexOf(':');
            if (dosPuntos >= 0) nombre = nombre[..dosPuntos];
            if (nombre == "ec" || (nombre.Length > 0 && "encodedcommand".StartsWith(nombre, StringComparison.Ordinal))) return true;
        }
        return false;
    }

    private static bool EsDeWindowsOProgramas(string ruta)
    {
        string[] raices =
        [
            Rutas.Windows,
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        ];
        return raices.Any(raiz => raiz.Length > 0 && EnCarpeta(ruta, raiz));
    }

    private static string Recortar(string texto, int maximo = 160) =>
        texto.Length <= maximo ? texto : texto[..maximo] + "…";

    // ---------- Trabajos de BITS ----------

    private static Veredicto TrabajosBits(Contexto contexto)
    {
        List<string> detalle =
        [
            "BITS es el servicio que descarga actualizaciones en segundo plano. El malware lo usa a veces para bajarse cosas o " +
            "para volver a arrancar cuando termina una descarga.",
        ];
        (bool leido, EstadoServicio? servicio) = Servicio("BITS");
        if (!leido) return new Veredicto(Semaforo.SinDatos, "No se ha podido mirar el servicio BITS.", detalle);
        // Preguntar a BITS con el servicio parado lo arrancaría: eso ya sería cambiar algo.
        if (servicio is not { EnMarcha: true })
        {
            return new Veredicto(Semaforo.Info, "El servicio BITS está parado: no se ha mirado para no arrancarlo.", detalle);
        }
        LecturaBits lectura = contexto.Fuentes.LeerTrabajosBits();
        if (lectura.Trabajos is not IReadOnlyList<TrabajoBits> trabajos)
        {
            return new Veredicto(Semaforo.SinDatos, "No se han podido leer los trabajos de BITS.",
                [.. detalle, lectura.Motivo.Length > 0 ? lectura.Motivo : "Windows no ha contestado."]);
        }
        if (trabajos.Count == 0) return new Veredicto(Semaforo.Verde, "No hay trabajos de BITS pendientes.", detalle);
        string perfil = PerfilDeLaPersona();
        string temporal = TemporalDeLaPersona(perfil);
        var estados = new List<Semaforo>();
        foreach (TrabajoBits trabajo in trabajos)
        {
            AnotarCuenta(contexto, trabajo.Dueno);
            string archivos = trabajo.Archivos.Count > 0 ? "; descarga " + string.Join(", ", trabajo.Archivos) : "";
            if (trabajo.Orden.Length > 0)
            {
                string orden = ExpandirDeLaPersona(trabajo.Orden, perfil, temporal);
                bool sospechosa = orden.Contains(@"\Temp\", StringComparison.OrdinalIgnoreCase)
                    || orden.Contains(@"\AppData\", StringComparison.OrdinalIgnoreCase)
                    || EnCarpeta(orden.Trim('"'), temporal)
                    || new[] { "powershell", "pwsh", "cmd.exe", "mshta", "rundll32", "regsvr32", "wscript", "cscript" }
                        .Any(lanzador => orden.Contains(lanzador, StringComparison.OrdinalIgnoreCase));
                Semaforo estado = sospechosa ? Semaforo.Rojo : Semaforo.Amarillo;
                estados.Add(estado);
                detalle.Add(Linea(estado, $"«{trabajo.Nombre}» ({trabajo.Estado}) ejecuta al terminar: {Recortar(trabajo.Orden)}{archivos}."));
            }
            else
            {
                estados.Add(Semaforo.Info);
                detalle.Add(Linea(Semaforo.Info, $"«{trabajo.Nombre}» ({trabajo.Estado}){Recortar(archivos)}."));
            }
        }
        Semaforo peor = Peor(estados);
        string resumen = peor switch
        {
            Semaforo.Rojo => "Un trabajo de BITS ejecuta una herramienta o un programa de una carpeta temporal al terminar.",
            Semaforo.Amarillo => "Hay trabajos de BITS que ejecutan un programa al terminar.",
            _ => $"Hay {Cuantos(trabajos.Count, "trabajo", "trabajos")} de BITS (descargas en segundo plano, normalmente de " +
                 "actualizaciones).",
        };
        return new Veredicto(peor, resumen, detalle, peor == Semaforo.Info ? null : ConsejoDeRastros) { EsLista = true };
    }

    /// <summary>Apunta una cuenta «DOMINIO\nombre» que no sea de Windows para quitarla del informe al compartirlo.</summary>
    private static void AnotarCuenta(Contexto contexto, string cuenta)
    {
        int barra = cuenta.IndexOf('\\');
        string dominio = barra > 0 ? cuenta[..barra] : "";
        string nombre = cuenta[(barra + 1)..];
        if (dominio.Length == 0 || DominiosDeWindows.Contains(dominio) || nombre.Length == 0) return;
        try
        {
            if (Sesion.Actual.Nombre.Equals(cuenta, StringComparison.OrdinalIgnoreCase)) return;
        }
        catch (Exception)
        {
            // Sin saber quién usa el equipo, se tapa igual.
        }
        if (!dominio.Equals(NombreDelEquipo(), StringComparison.OrdinalIgnoreCase)) contexto.Privados.TryAdd(dominio, MarcaDominio);
        contexto.Privados.TryAdd(nombre, MarcaOtraCuenta);
    }

    // ---------- Eventos de los últimos 30 días ----------

    private static LecturaEventos EventosSinFallar(Contexto contexto, string registro, IReadOnlyList<int> ids, TimeSpan antiguedad,
        string? proveedor)
    {
        try
        {
            return contexto.Fuentes.LeerEventos(registro, ids, antiguedad, proveedor);
        }
        catch (Exception e)
        {
            return new LecturaEventos(null, Motivo(e));
        }
    }

    private static string FechaDe(EventoLeido evento) =>
        evento.Fecha is DateTime fecha ? fecha.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : "fecha desconocida";

    private static Veredicto RegistrosBorrados(Contexto contexto)
    {
        List<string> detalle =
        [
            "Windows apunta en sus registros de eventos lo que pasa en el equipo. Borrarlos es lo que hace quien quiere esconder " +
            "lo que ha hecho, aunque también lo hacen algunos programas de limpieza.",
        ];
        LecturaEventos seguridad = EventosSinFallar(contexto, "Security", [1102], UltimosTreintaDias, "Microsoft-Windows-Eventlog");
        LecturaEventos sistema = EventosSinFallar(contexto, "System", [104], UltimosTreintaDias, "Microsoft-Windows-Eventlog");
        if (seguridad.Eventos is null && sistema.Eventos is null)
            return new Veredicto(Semaforo.SinDatos, "No se han podido leer los registros de eventos.", [.. detalle, seguridad.Motivo]);
        var borrados = new List<(DateTime? Fecha, string Texto)>();
        foreach (EventoLeido evento in seguridad.Eventos ?? [])
            borrados.Add((evento.Fecha, $"{FechaDe(evento)}: se borró el registro de seguridad."));
        foreach (EventoLeido evento in sistema.Eventos ?? [])
        {
            string registro = evento.Datos.TryGetValue("Channel", out string? canal) && canal.Length > 0 ? $"«{canal}»" : "de eventos";
            borrados.Add((evento.Fecha, $"{FechaDe(evento)}: se borró el registro {registro}."));
        }
        if (seguridad.Eventos is null) detalle.Add(Linea(Semaforo.SinDatos, "El registro de seguridad no se ha podido leer: " + seguridad.Motivo));
        if (sistema.Eventos is null) detalle.Add(Linea(Semaforo.SinDatos, "El registro System no se ha podido leer: " + sistema.Motivo));
        if (borrados.Count == 0)
        {
            return new Veredicto(Semaforo.Verde, "No se ha borrado ningún registro de eventos en los últimos 30 días.", detalle)
            {
                EsLista = true,
            };
        }
        detalle.AddRange(borrados.OrderByDescending(borrado => borrado.Fecha).Take(LineasMaximas)
            .Select(borrado => Linea(Semaforo.Amarillo, borrado.Texto)));
        return new Veredicto(Semaforo.Amarillo, $"Se han borrado registros de eventos {Veces(borrados.Count)} en los últimos 30 días.",
            detalle, "Si lo hiciste tú o un programa de limpieza que usas, no pasa nada. Si no, " + Analizar) { EsLista = true };
    }

    private static string Veces(int numero) => numero == 1 ? "1 vez" : $"{numero} veces";

    private static Veredicto CambiosEnDefender(Contexto contexto)
    {
        List<string> detalle =
        [
            "Se miran, de los últimos 30 días, las veces que se apagó la protección en tiempo real, los cambios de exclusiones " +
            "y los cambios que bloqueó la protección contra alteraciones.",
        ];
        LecturaEventos lectura = EventosSinFallar(contexto, "Microsoft-Windows-Windows Defender/Operational", [5001, 5007, 5013],
            UltimosTreintaDias, "Microsoft-Windows-Windows Defender");
        if (lectura.Eventos is not IReadOnlyList<EventoLeido> eventos)
            return new Veredicto(Semaforo.SinDatos, "No se han podido leer los eventos de Microsoft Defender.", [.. detalle, lectura.Motivo]);
        var avisos = new List<(DateTime? Fecha, string Texto)>();
        int otrosCambios = 0;
        foreach (EventoLeido evento in eventos)
        {
            switch (evento.Id)
            {
                case 5001:
                    avisos.Add((evento.Fecha, $"{FechaDe(evento)}: se apagó la protección en tiempo real."));
                    break;
                case 5013:
                    string ajuste = DatoDe(evento, "Value", "Valor");
                    avisos.Add((evento.Fecha, $"{FechaDe(evento)}: la protección contra alteraciones impidió un cambio" +
                        (ajuste.Length > 0 ? $" ({Recortar(ajuste, 120)})." : ".")));
                    break;
                case 5007:
                    string nuevo = DatoDe(evento, "New Value", "NewValue");
                    string viejo = DatoDe(evento, "Old Value", "OldValue");
                    string cambiado = nuevo.Contains(@"\Exclusions\", StringComparison.OrdinalIgnoreCase) ? nuevo
                        : viejo.Contains(@"\Exclusions\", StringComparison.OrdinalIgnoreCase) ? viejo : "";
                    if (cambiado.Length == 0)
                    {
                        otrosCambios++;
                        break;
                    }
                    string que = cambiado[(cambiado.IndexOf(@"\Exclusions\", StringComparison.OrdinalIgnoreCase) + @"\Exclusions\".Length)..];
                    avisos.Add((evento.Fecha, $"{FechaDe(evento)}: {(nuevo.Length > 0 && viejo.Length == 0 ? "se añadió" : "cambió")} " +
                        $"una exclusión ({Recortar(que, 140)})."));
                    break;
            }
        }
        if (otrosCambios > 0)
        {
            detalle.Add(Linea(Semaforo.Info, $"Además, {Cuantos(otrosCambios, "cambio normal de configuración", "cambios normales de configuración")} " +
                "(Defender los hace solo al actualizarse)."));
        }
        if (avisos.Count == 0)
        {
            return new Veredicto(Semaforo.Verde, "En los últimos 30 días nadie ha apagado Defender ni le ha cambiado las exclusiones.",
                detalle) { EsLista = true };
        }
        detalle.AddRange(avisos.OrderByDescending(aviso => aviso.Fecha).Take(LineasMaximas).Select(aviso => Linea(Semaforo.Amarillo, aviso.Texto)));
        return new Veredicto(Semaforo.Amarillo, $"Microsoft Defender ha tenido {Cuantos(avisos.Count, "cambio importante", "cambios importantes")} " +
            "en los últimos 30 días.", detalle, "Si los hiciste tú (o tu otro antivirus al instalarse), no pasa nada. Si no, " +
            "revisa las exclusiones en " + TextoExclusiones + " y analiza el equipo.") { EsLista = true };
    }

    /// <summary>El primer dato del evento que exista con alguno de esos nombres, o "".</summary>
    private static string DatoDe(EventoLeido evento, params string[] nombres)
    {
        foreach (string nombre in nombres)
        {
            if (evento.Datos.TryGetValue(nombre, out string? valor) && valor.Trim().Length > 0) return valor.Trim();
        }
        return "";
    }

    private static Veredicto CortafuegosApagado(Contexto contexto)
    {
        List<string> detalle =
        [
            "Se miran, de los últimos 30 días, las veces que se apagó el cortafuegos de Windows en alguna red. Solo cuenta el " +
            "ajuste «Activar el cortafuegos» puesto en «No»: los demás cambios del perfil no se cuentan.",
        ];
        LecturaEventos lectura = EventosSinFallar(contexto,
            "Microsoft-Windows-Windows Firewall With Advanced Security/Firewall", [2003, 2082], UltimosTreintaDias,
            "Microsoft-Windows-Windows Firewall With Advanced Security");
        if (lectura.Eventos is not IReadOnlyList<EventoLeido> eventos)
            return new Veredicto(Semaforo.SinDatos, "No se han podido leer los eventos del cortafuegos.", [.. detalle, lectura.Motivo]);
        var apagados = new List<(DateTime? Fecha, string Texto)>();
        foreach (EventoLeido evento in eventos.Where(EsCortafuegosApagado))
        {
            int perfiles = NumeroDeEvento(DatoDe(evento, "Profiles")) ?? 0;
            string programa = DatoDe(evento, "ModifyingApplication");
            apagados.Add((evento.Fecha, $"{FechaDe(evento)}: se apagó en la red {NombrarPerfiles(perfiles)}" +
                (programa.Length > 0 ? $" (lo hizo {programa})." : ".")));
        }
        if (apagados.Count == 0)
            return new Veredicto(Semaforo.Verde, "Nadie ha apagado el cortafuegos en los últimos 30 días.", detalle) { EsLista = true };
        detalle.AddRange(apagados.OrderByDescending(apagado => apagado.Fecha).Take(LineasMaximas)
            .Select(apagado => Linea(Semaforo.Amarillo, apagado.Texto)));
        return new Veredicto(Semaforo.Amarillo, $"El cortafuegos se ha apagado {Veces(apagados.Count)} en los últimos 30 días.",
            detalle, "Si lo hiciste tú para probar algo, comprueba que lo volviste a encender (el punto «Cortafuegos» de arriba " +
            "dice cómo está ahora). Si no, " + Analizar) { EsLista = true };
    }

    /// <summary>
    /// true si el evento 2003/2082 dice que se puso «Activar el cortafuegos» (SettingType 1) en «No» (SettingValue a cero).
    /// El mismo evento sale al encenderlo o al cambiar otros ajustes del perfil: esos no cuentan.
    /// </summary>
    internal static bool EsCortafuegosApagado(EventoLeido evento)
    {
        if (NumeroDeEvento(DatoDe(evento, "SettingType")) != 1) return false;
        string valor = DatoDe(evento, "SettingValue");
        if (valor.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) valor = valor[2..];
        return valor.Length > 0 && valor.All(letra => letra == '0');
    }

    /// <summary>Un número de un evento: «1», «0x1» o «0x00000001».</summary>
    private static int? NumeroDeEvento(string texto)
    {
        string limpio = texto.Trim();
        if (limpio.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(limpio[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int hexa) ? hexa : null;
        return int.TryParse(limpio, NumberStyles.Integer, CultureInfo.InvariantCulture, out int numero) ? numero : null;
    }
}
