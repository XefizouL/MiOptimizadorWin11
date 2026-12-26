using System.Text.RegularExpressions;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Microsoft Defender por dentro: exclusiones, protección en la nube, aplicaciones no deseadas (PUA), acceso controlado a
/// carpetas y reglas ASR. Solo lee: nunca añade, quita ni activa nada.
/// </summary>
internal static partial class Auditoria
{
    private const string TituloExclusiones = "Exclusiones del antivirus";
    private const string TextoExclusiones = TextoAjustesAntivirus + " > Exclusiones";
    private const string TextoReputacion = TextoAplicaciones + " > Protección basada en la reputación";
    private const string TextoRansomware = TextoAntivirus + " > Protección contra ransomware";

    private const string RutaExclusiones = @"SOFTWARE\Microsoft\Windows Defender\Exclusions";
    private const string RutaExclusionesDeDirectiva = @"SOFTWARE\Policies\Microsoft\Windows Defender\Exclusions";
    private const string RutaAsr = @"SOFTWARE\Microsoft\Windows Defender\Windows Defender Exploit Guard\ASR\Rules";
    private const string RutaAsrDeDirectiva = @"SOFTWARE\Policies\Microsoft\Windows Defender\Windows Defender Exploit Guard\ASR\Rules";

    /// <summary>Lo que se recuerda a quien juega antes de endurecer Defender.</summary>
    private const string AvisoParaJugar = "Si juegas, pon estas protecciones primero en modo «Auditoría» unos días y mira si " +
        "avisan de tus juegos, launchers o partidas guardadas; pásalas a «Bloqueo» después. En «Bloqueo» directo pueden " +
        "cerrar un juego o impedir que guarde la partida.";

    /// <summary>Cuántas líneas se enseñan como mucho en una lista; del resto solo se dice cuántas son.</summary>
    private const int LineasMaximas = 40;

    private enum TipoDeExclusion
    {
        Carpeta,
        Extension,
        Proceso,
    }

    private sealed record Exclusion(TipoDeExclusion Tipo, string Valor, bool DeDirectiva);

    /// <summary>Tipos de archivo por donde suele entrar el malware: excluirlos deja pasar casi cualquier cosa.</summary>
    private static readonly HashSet<string> ExtensionesPeligrosas = new(StringComparer.OrdinalIgnoreCase)
    {
        "exe", "dll", "sys", "scr", "com", "pif", "cpl", "msi", "msp", "bat", "cmd", "ps1", "psm1", "psd1", "vbs", "vbe", "js",
        "jse", "wsf", "wsh", "hta", "lnk", "jar", "reg", "iso", "img", "vhd", "vhdx", "zip", "rar", "7z",
    };

    /// <summary>
    /// Herramientas de Windows que el malware usa para todo: si se excluye una, Defender deja de mirar lo que abre.
    /// </summary>
    private static readonly HashSet<string> ProcesosPeligrosos = new(StringComparer.OrdinalIgnoreCase)
    {
        "powershell.exe", "pwsh.exe", "powershell_ise.exe", "cmd.exe", "wscript.exe", "cscript.exe", "mshta.exe", "rundll32.exe",
        "regsvr32.exe", "explorer.exe", "msiexec.exe", "svchost.exe", "conhost.exe", "wmic.exe", "bitsadmin.exe", "certutil.exe",
        "schtasks.exe", "msbuild.exe", "installutil.exe", "regasm.exe", "regsvcs.exe", "dllhost.exe",
    };

    // ---------- Exclusiones ----------

    private static Veredicto ExclusionesDelAntivirus(Contexto contexto)
    {
        if (OtroAntivirusEnUso(contexto) is string otro) return DefenderNoSeUsa(otro);

        var problemas = new List<string>();
        var encontradas = new List<Exclusion>();
        int clavesLeidas = 0;
        (string Subclave, TipoDeExclusion Tipo)[] listas =
            [("Paths", TipoDeExclusion.Carpeta), ("Extensions", TipoDeExclusion.Extension), ("Processes", TipoDeExclusion.Proceso)];
        foreach ((string subclave, TipoDeExclusion tipo) in listas)
        {
            foreach ((string raiz, bool deDirectiva) in new[] { (RutaExclusiones, false), (RutaExclusionesDeDirectiva, true) })
            {
                if (NombresDeValores(raiz + @"\" + subclave, problemas) is not IReadOnlyList<string> nombres) continue;
                clavesLeidas++;
                encontradas.AddRange(nombres.Select(nombre => new Exclusion(tipo, nombre, deDirectiva)));
            }
        }
        // Lo que dice Defender de sí mismo: las mismas, y alguna más si el Registro no ha dejado leer algo.
        PreferenciasDefender? preferencias = PreferenciasSinFallar(contexto, out string motivoDefender);
        bool leidasDeDefender = preferencias?.CarpetasExcluidas is not null;
        if (preferencias is not null)
        {
            Agregar(preferencias.CarpetasExcluidas, TipoDeExclusion.Carpeta);
            Agregar(preferencias.ExtensionesExcluidas, TipoDeExclusion.Extension);
            Agregar(preferencias.ProcesosExcluidos, TipoDeExclusion.Proceso);
        }
        void Agregar(IReadOnlyList<string>? valores, TipoDeExclusion tipo)
        {
            if (valores is not null) encontradas.AddRange(valores.Select(valor => new Exclusion(tipo, valor, false)));
        }

        if (clavesLeidas == 0 && !leidasDeDefender)
        {
            if (motivoDefender.Length > 0) problemas.Add(motivoDefender);
            return new Veredicto(Semaforo.SinDatos, "No se han podido leer las exclusiones del antivirus.",
                problemas.Count > 0 ? problemas : ["Windows no ha dejado leerlas."]);
        }

        // La misma exclusión puede salir en el Registro y en lo que dice Defender: una sola vez, y «de directiva» si lo es.
        List<Exclusion> todas = encontradas
            .GroupBy(exclusion => (exclusion.Tipo, Clave: ClaveDeExclusion(exclusion)))
            .Select(grupo => grupo.First() with { DeDirectiva = grupo.Any(exclusion => exclusion.DeDirectiva) })
            .ToList();
        var detalle = new List<string>
        {
            "Una exclusión le dice a Microsoft Defender que no revise una carpeta, un tipo de archivo o lo que abre un programa.",
        };
        if (todas.Count == 0)
        {
            detalle.AddRange(problemas.Select(problema => Linea(Semaforo.Info, problema)));
            return new Veredicto(Semaforo.Verde, "Microsoft Defender no tiene exclusiones: lo revisa todo.", detalle);
        }

        string perfil = PerfilDeLaPersona();
        string temporal = TemporalDeLaPersona(perfil);
        List<(Exclusion Exclusion, bool Amplia)> calificadas = todas
            .Select(exclusion => (exclusion, EsExclusionAmplia(exclusion, perfil, temporal)))
            .OrderByDescending(par => par.Item2)
            .ToList();
        int amplias = calificadas.Count(par => par.Amplia);
        foreach ((Exclusion exclusion, bool amplia) in calificadas.Take(LineasMaximas))
            detalle.Add(Linea(amplia ? Semaforo.Rojo : Semaforo.Amarillo, DescribirExclusion(exclusion)));
        if (calificadas.Count > LineasMaximas) detalle.Add($"Y {calificadas.Count - LineasMaximas} más.");
        detalle.AddRange(problemas.Select(problema => Linea(Semaforo.Info, problema)));

        const string Consejo = "Quita las que no reconozcas en " + TextoExclusiones + ". Algunos programas (juegos, copias " +
            "de seguridad, antivirus de empresa) piden una exclusión para su propia carpeta: esas suelen ser normales. Las " +
            "puestas por una directiva las quita quien administra el equipo.";
        if (amplias > 0)
        {
            return new Veredicto(Semaforo.Rojo, $"Hay {Cuantos(amplias, "exclusión muy amplia", "exclusiones muy amplias")}: " +
                "Microsoft Defender no revisa sitios por donde suele entrar el malware.", detalle, Consejo) { EsLista = true };
        }
        return new Veredicto(Semaforo.Amarillo, $"Microsoft Defender tiene {Cuantos(todas.Count, "exclusión", "exclusiones")}: " +
            "comprueba que las pusiste tú.", detalle, Consejo) { EsLista = true };
    }

    /// <summary>Para no repetir la misma exclusión escrita de dos maneras («C:\Juegos\» y «c:\juegos»).</summary>
    private static string ClaveDeExclusion(Exclusion exclusion) => exclusion.Tipo switch
    {
        TipoDeExclusion.Extension => NormalizarExtension(exclusion.Valor).ToLowerInvariant(),
        _ => exclusion.Valor.Trim().Trim('"').TrimEnd('\\').ToLowerInvariant(),
    };

    private static string NormalizarExtension(string valor) => valor.Trim().TrimStart('*').TrimStart('.').Trim();

    private static string DescribirExclusion(Exclusion exclusion)
    {
        string que = exclusion.Tipo switch
        {
            TipoDeExclusion.Carpeta => "Carpeta o archivo: " + exclusion.Valor,
            TipoDeExclusion.Extension => "Tipo de archivo: ." + NormalizarExtension(exclusion.Valor),
            _ => "Lo que abre el programa: " + exclusion.Valor,
        };
        return que + (exclusion.DeDirectiva ? " (puesta por una directiva)" : "");
    }

    private static bool EsExclusionAmplia(Exclusion exclusion, string perfil, string temporal) => exclusion.Tipo switch
    {
        TipoDeExclusion.Carpeta => EsCarpetaAmplia(exclusion.Valor, perfil, temporal),
        TipoDeExclusion.Extension => NormalizarExtension(exclusion.Valor) is "" or "*"
            || ExtensionesPeligrosas.Contains(NormalizarExtension(exclusion.Valor)),
        _ => EsProcesoPeligroso(exclusion.Valor, perfil, temporal),
    };

    /// <summary>
    /// Una carpeta que abarca demasiado: un disco entero, las carpetas de Windows o de los programas, una carpeta personal
    /// o AppData enteras, y cualquier carpeta temporal o de descargas.
    /// </summary>
    internal static bool EsCarpetaAmplia(string valor, string perfil, string temporal)
    {
        string ruta = ExpandirDeLaPersona(valor.Trim().Trim('"').Replace('/', '\\'), perfil, temporal);
        if (Regex.IsMatch(ruta, @"^[A-Za-z]:\\?\*")) return true; // comodín justo detrás de la unidad
        string limpia = ruta.TrimEnd('\\', '*', ' ');
        if (limpia.Length == 0 || Regex.IsMatch(limpia, @"^[A-Za-z]:$")) return true; // todo, o un disco entero
        if (limpia.StartsWith(@"\\", StringComparison.Ordinal) && limpia.Count(letra => letra == '\\') <= 3) return true; // \\equipo\recurso
        string[] partes = limpia.Split('\\');
        if (partes.Any(parte => parte.Equals("Temp", StringComparison.OrdinalIgnoreCase)
                                || parte.Equals("Tmp", StringComparison.OrdinalIgnoreCase)
                                || parte.Equals("Downloads", StringComparison.OrdinalIgnoreCase)))
            return true;
        if (EnCarpeta(limpia, temporal)) return true;
        string[] raices =
        [
            Rutas.Windows, Rutas.System32, Path.Combine(Rutas.Windows, "SysWOW64"),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            perfil, Path.Combine(perfil, "Desktop"), Path.Combine(perfil, "Documents"), Path.Combine(perfil, "OneDrive"),
        ];
        if (raices.Any(raiz => raiz.Length > 0 && limpia.Equals(Path.TrimEndingDirectorySeparator(raiz), StringComparison.OrdinalIgnoreCase)))
            return true;
        // La carpeta de cualquier cuenta, o su AppData entera.
        return Regex.IsMatch(limpia, @"^[A-Za-z]:\\Users(\\[^\\]+)?(\\AppData(\\(Local|Roaming|LocalLow))?)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static bool EnCarpeta(string ruta, string carpeta)
    {
        string raiz = Path.TrimEndingDirectorySeparator(carpeta);
        return raiz.Length > 3
            && (ruta.Equals(raiz, StringComparison.OrdinalIgnoreCase)
                || ruta.StartsWith(raiz + @"\", StringComparison.OrdinalIgnoreCase));
    }

    private static bool EsProcesoPeligroso(string valor, string perfil, string temporal)
    {
        string ruta = ExpandirDeLaPersona(valor.Trim().Trim('"'), perfil, temporal);
        string nombre = Path.GetFileName(ruta);
        if (nombre is "" or "*" or "*.*" or "*.exe") return true;
        if (ProcesosPeligrosos.Contains(nombre)) return true;
        string[] partes = ruta.Split('\\');
        return partes.Any(parte => parte.Equals("Temp", StringComparison.OrdinalIgnoreCase)
                                   || parte.Equals("Downloads", StringComparison.OrdinalIgnoreCase))
            || EnCarpeta(ruta, temporal);
    }

    // ---------- Protección en la nube, PUA y acceso controlado a carpetas ----------

    private static Veredicto ProteccionEnLaNube(Contexto contexto)
    {
        if (OtroAntivirusEnUso(contexto) is string otro) return DefenderNoSeUsa(otro);
        LecturaPreferenciasDefender lectura = contexto.PreferenciasDefender;
        if (lectura.Datos is not PreferenciasDefender preferencias) return SinAjustesDeDefender(lectura.Motivo);
        var detalle = new List<string>
        {
            "La protección en la nube pregunta a Microsoft por los archivos nuevos o raros: así Defender reconoce en segundos " +
            "amenazas que todavía no están en sus definiciones.",
        };
        if (preferencias.Muestras is uint muestras)
        {
            detalle.Add("Envío de muestras: " + muestras switch
            {
                0 => "pregunta antes de enviar cada una.",
                1 => "envía solo las que no llevan datos personales (lo normal).",
                2 => "no envía ninguna (la protección en la nube funciona peor).",
                3 => "las envía todas.",
                _ => $"valor {muestras}.",
            });
        }
        return preferencias.Nube switch
        {
            0 => new Veredicto(Semaforo.Amarillo, "La protección en la nube está apagada: Defender tarda más en reconocer " +
                "amenazas nuevas.", detalle, $"Enciéndela en {TextoAjustesAntivirus}."),
            1 or 2 => new Veredicto(Semaforo.Verde, "La protección en la nube está encendida.", detalle),
            _ => new Veredicto(Semaforo.SinDatos, "No se ha podido saber si la protección en la nube está encendida.", detalle),
        };
    }

    private static Veredicto AplicacionesNoDeseadas(Contexto contexto)
    {
        if (OtroAntivirusEnUso(contexto) is string otro) return DefenderNoSeUsa(otro);
        LecturaPreferenciasDefender lectura = contexto.PreferenciasDefender;
        if (lectura.Datos is not PreferenciasDefender preferencias) return SinAjustesDeDefender(lectura.Motivo);
        List<string> detalle =
        [
            "Las aplicaciones potencialmente no deseadas (PUA) no son virus, pero molestan: llenan el equipo de publicidad, " +
            "minan criptomonedas o se hacen pasar por «optimizadores».",
        ];
        const string Consejo = "Enciende «Bloqueo de aplicaciones potencialmente no deseadas» › «Bloquear aplicaciones» en " +
            TextoReputacion + ".";
        return preferencias.Pua switch
        {
            1 => new Veredicto(Semaforo.Verde, "Microsoft Defender bloquea las aplicaciones potencialmente no deseadas.", detalle),
            2 => new Veredicto(Semaforo.Amarillo, "El bloqueo de aplicaciones no deseadas solo avisa (modo auditoría): no las " +
                "para.", detalle, Consejo),
            0 => new Veredicto(Semaforo.Amarillo, "El bloqueo de aplicaciones potencialmente no deseadas está apagado.", detalle,
                Consejo),
            _ => new Veredicto(Semaforo.SinDatos, "No se ha podido saber si se bloquean las aplicaciones no deseadas.", detalle),
        };
    }

    private static Veredicto AccesoControlado(Contexto contexto)
    {
        if (OtroAntivirusEnUso(contexto) is string otro) return DefenderNoSeUsa(otro);
        LecturaPreferenciasDefender lectura = contexto.PreferenciasDefender;
        if (lectura.Datos is not PreferenciasDefender preferencias) return SinAjustesDeDefender(lectura.Motivo);
        List<string> detalle =
        [
            "El acceso controlado a carpetas protege del ransomware (programas que cifran tus archivos para pedir un rescate): " +
            "solo deja cambiar tus documentos, imágenes y escritorio a los programas de confianza.",
        ];
        bool juega = contexto.Perfil.EsGaming;
        string consejoApagado = "Es opcional. Si lo enciendes y un programa de confianza no puede guardar, permítelo desde la " +
            "misma página." + (juega ? " " + AvisoParaJugar : "");
        string? consejoEncendido = juega
            ? "Si un juego no puede guardar la partida en Documentos, añádelo a «Permitir una aplicación a través del acceso " +
              "controlado a carpetas»."
            : null;
        return preferencias.Carpetas switch
        {
            0 => new Veredicto(Semaforo.Info, "El acceso controlado a carpetas está apagado (es opcional).", detalle, consejoApagado),
            1 => new Veredicto(Semaforo.Verde, "El acceso controlado a carpetas está encendido: los programas que no son de " +
                "confianza no pueden cambiar tus carpetas.", detalle, consejoEncendido),
            2 => new Veredicto(Semaforo.Info, "El acceso controlado a carpetas está en modo auditoría: avisa, pero no bloquea.",
                detalle, consejoApagado),
            3 => new Veredicto(Semaforo.Info, "Solo bloquea los cambios del disco a bajo nivel: no protege tus carpetas.", detalle,
                consejoApagado),
            4 => new Veredicto(Semaforo.Info, "Solo vigila los cambios del disco a bajo nivel: no protege tus carpetas.", detalle,
                consejoApagado),
            _ => new Veredicto(Semaforo.SinDatos, "No se ha podido saber cómo está el acceso controlado a carpetas.", detalle),
        };
    }

    // ---------- Reglas ASR ----------

    /// <summary>Las reglas de reducción de la superficie de ataque de Microsoft (diciembre de 2026), con un nombre corto.</summary>
    private static readonly (string Id, string Nombre)[] ReglasAsrConocidas =
    [
        ("56a863a9-875e-4185-98a7-b882c64b5ce5", "Controladores firmados vulnerables"),
        ("9e6c4e1f-7d60-472f-ba1a-a39ef669e4b2", "Robo de credenciales de LSASS"),
        ("e6db77e5-3df2-4cf1-b95a-636979351e5b", "Persistencia con suscripciones de WMI"),
        ("7674ba52-37eb-4a4f-a9a1-f0f9a1619a2c", "Adobe Reader abriendo otros programas"),
        ("d4f940ab-401b-4efc-aadc-ad5f3c50688a", "Office abriendo otros programas"),
        ("26190899-1602-49e8-8b27-eb1d0a1ce869", "Outlook y apps de comunicación de Office abriendo otros programas"),
        ("be9ba2d9-53ea-4cdc-84e5-9b1eeee46550", "Programas que llegan por el correo"),
        ("01443614-cd74-433a-b99e-2ecdc07bfc25", "Programas poco conocidos o muy nuevos"),
        ("5beb7efe-fd9a-4556-801d-275e5ffc04cc", "Scripts ocultos (ofuscados)"),
        ("d3e037e1-3eb8-44c8-a917-57927947596d", "JavaScript o VBScript lanzando programas descargados"),
        ("3b576869-a4ec-4529-8536-b80a7769e899", "Office creando programas"),
        ("75668c1f-73b5-4cf0-bb93-3ecf5cb7cc84", "Office metiéndose en otros procesos"),
        ("92e97fa1-2edf-4476-bdd6-9dd0b4dddc7b", "Macros de Office llamando a Windows"),
        ("d1e49aac-8f56-4280-b9ba-993a6d77406c", "Procesos lanzados con PSExec o WMI"),
        ("33ddedf1-c6e0-47cb-833e-de6133960387", "Reinicio en modo seguro"),
        ("b2b3f03d-6a65-4f7b-a9c7-1c7ef74a9ba4", "Programas sin firma desde memorias USB"),
        ("c0033c00-d16d-4114-a5a0-dc9b3a7d2ceb", "Copias de herramientas del sistema"),
        ("a8f5898e-1dc8-49a9-9878-85004b8a61e6", "Webshells en servidores"),
        ("c1db55ab-c21a-4637-bb3f-a12568109d35", "Protección avanzada contra ransomware"),
    ];

    /// <summary>Las tres que Microsoft llama «de protección estándar»: casi nunca molestan.</summary>
    private static readonly HashSet<string> ReglasEstandar = new(StringComparer.OrdinalIgnoreCase)
    {
        "56a863a9-875e-4185-98a7-b882c64b5ce5", "9e6c4e1f-7d60-472f-ba1a-a39ef669e4b2", "e6db77e5-3df2-4cf1-b95a-636979351e5b",
    };

    private const uint AsrDesactivada = 0;
    private const uint AsrBloqueo = 1;
    private const uint AsrAuditoria = 2;
    private const uint AsrSinConfigurar = 5;
    private const uint AsrAdvertencia = 6;

    private static Veredicto ReglasAsr(Contexto contexto)
    {
        if (OtroAntivirusEnUso(contexto) is string otro) return DefenderNoSeUsa(otro);

        // De menos a más fuerza: lo que dice Defender, lo puesto en este equipo y, encima de todo, las directivas.
        var acciones = new Dictionary<string, (uint Accion, bool DeDirectiva)>(StringComparer.OrdinalIgnoreCase);
        PreferenciasDefender? preferencias = PreferenciasSinFallar(contexto, out string motivoDefender);
        if (preferencias?.ReglasAsr is { } ids && preferencias.AccionesAsr is { } numeros)
        {
            for (int i = 0; i < Math.Min(ids.Count, numeros.Count); i++) acciones[NormalizarGuid(ids[i])] = (numeros[i], false);
        }
        var problemas = new List<string>();
        int clavesLeidas = 0;
        foreach ((string ruta, bool deDirectiva) in new[] { (RutaAsr, false), (RutaAsrDeDirectiva, true) })
        {
            if (NombresDeValores(ruta, problemas) is not IReadOnlyList<string> nombres) continue;
            clavesLeidas++;
            foreach (string id in nombres)
            {
                if (AccionAsr(Valor(false, ruta, id)) is uint accion) acciones[NormalizarGuid(id)] = (accion, deDirectiva);
            }
        }
        if (preferencias is null && clavesLeidas == 0)
        {
            if (motivoDefender.Length > 0) problemas.Add(motivoDefender);
            return new Veredicto(Semaforo.SinDatos, "No se han podido leer las reglas ASR.",
                problemas.Count > 0 ? problemas : ["Windows no ha dejado leerlas."]);
        }

        var detalle = new List<string>
        {
            "Las reglas ASR (reducción de la superficie de ataque) cortan trucos que usa el malware, como que Office abra " +
            "otros programas. Son opcionales y avanzadas.",
        };
        int bloqueo = 0, advertencia = 0, auditoria = 0;
        bool estandarSinBloquear = false;
        foreach ((string id, string nombre) in ReglasAsrConocidas)
        {
            (uint accion, bool deDirectiva) = acciones.TryGetValue(id, out var leida) ? leida : (AsrSinConfigurar, false);
            if (accion == AsrBloqueo) bloqueo++;
            else if (accion == AsrAdvertencia) advertencia++;
            else if (accion == AsrAuditoria) auditoria++;
            if (ReglasEstandar.Contains(id) && accion != AsrBloqueo) estandarSinBloquear = true;
            Semaforo color = accion is AsrBloqueo or AsrAdvertencia ? Semaforo.Verde : Semaforo.Info;
            detalle.Add(Linea(color, $"{nombre}: {NombreDeAccionAsr(accion)}{(deDirectiva ? " (por una directiva)" : "")}."));
        }
        foreach (KeyValuePair<string, (uint Accion, bool DeDirectiva)> otra in
                 acciones.Where(par => ReglasAsrConocidas.All(regla => regla.Id != par.Key)))
            detalle.Add(Linea(Semaforo.Info, $"Regla {otra.Key}: {NombreDeAccionAsr(otra.Value.Accion)}."));
        detalle.AddRange(problemas.Select(problema => Linea(Semaforo.Info, problema)));

        int configuradas = bloqueo + advertencia + auditoria;
        string resumen = configuradas == 0
            ? "Ninguna regla ASR está puesta: es lo normal en un equipo de casa."
            : $"{bloqueo} en bloqueo, {advertencia} en advertencia y {auditoria} en auditoría, de " +
              $"{ReglasAsrConocidas.Length} reglas.";
        string consejo = (estandarSinBloquear
                ? "Si quieres más protección, Microsoft recomienda empezar por las tres de «protección estándar»: " +
                  "controladores firmados vulnerables, robo de credenciales de LSASS y persistencia con WMI. Se ponen con una " +
                  "directiva de grupo o con PowerShell (Add-MpPreference). "
                : "")
            + (contexto.Perfil.EsGaming ? AvisoParaJugar : "Antes de bloquear una regla, pruébala unos días en modo «Auditoría».");
        return new Veredicto(Semaforo.Info, resumen, detalle, consejo) { EsLista = true };
    }

    private static string NormalizarGuid(string id) => id.Trim().Trim('{', '}').ToLowerInvariant();

    /// <summary>La acción de una regla en el Registro: un número escrito como texto («1») o un DWORD.</summary>
    private static uint? AccionAsr(object? dato) => dato switch
    {
        int numero when numero >= 0 => (uint)numero,
        string texto when uint.TryParse(texto.Trim(), out uint numero) => numero,
        _ => null,
    };

    private static string NombreDeAccionAsr(uint accion) => accion switch
    {
        AsrDesactivada => "desactivada",
        AsrBloqueo => "bloqueo",
        AsrAuditoria => "auditoría (solo avisa)",
        AsrSinConfigurar => "sin configurar",
        AsrAdvertencia => "advertencia (avisa y deja seguir)",
        _ => $"valor {accion}",
    };

    // ---------- Comunes ----------

    /// <returns>
    /// El antivirus que protege ahora si no es Microsoft Defender; null si es Defender o no se sabe (entonces se revisa
    /// Defender igual). Nunca lanza.
    /// </returns>
    private static string? OtroAntivirusEnUso(Contexto contexto)
    {
        try
        {
            DatosDefender? defender = contexto.Defender.Datos;
            if (defender is not null && Modo(defender) == ModoDefender.Activo) return null;
            return Productos(contexto, TipoProteccion.Antivirus)?
                .FirstOrDefault(producto => producto.Estado == EstadoProteccion.Activa && !EsDefender(producto.Nombre))?.Nombre;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Veredicto DefenderNoSeUsa(string otro) => new(Semaforo.Info,
        $"Ahora te protege «{otro}»: este ajuste es de Microsoft Defender y no se usa mientras tanto.", []);

    private static Veredicto SinAjustesDeDefender(string motivo) => new(Semaforo.SinDatos,
        "No se han podido leer los ajustes de Microsoft Defender.",
        [motivo.Length > 0 ? motivo : "Microsoft Defender no ha contestado."]);

    /// <summary>Los ajustes de Defender, o null con el motivo si no se han podido leer. Nunca lanza.</summary>
    private static PreferenciasDefender? PreferenciasSinFallar(Contexto contexto, out string motivo)
    {
        try
        {
            LecturaPreferenciasDefender lectura = contexto.PreferenciasDefender;
            motivo = lectura.Motivo;
            return lectura.Datos;
        }
        catch (Exception e)
        {
            motivo = Motivo(e);
            return null;
        }
    }
}
