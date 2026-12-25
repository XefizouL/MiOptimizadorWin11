using System.Net;
using System.Net.Sockets;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// La red por dentro: firma SMB, servicios de acceso remoto, TLS, los nombres en la red local (LLMNR, NetBIOS, WPAD,
/// mDNS), el archivo hosts y los servidores DNS. Todo sale del Registro, de los servicios y de .NET: nada depende de
/// textos de netsh que cambian con el idioma. Solo lee.
/// </summary>
internal static partial class Auditoria
{
    private const string TituloNombresEnLaRed = "Nombres en la red local";
    private const string EnlaceRedEInternet = "ms-settings:network";
    private const string TextoRedEInternet = "Configuración > Red e Internet";

    /// <summary>Lo que se dice cuando algo solo importa según los aparatos de casa.</summary>
    private const string DependeDeTusDispositivos = "Depende de tus dispositivos: dijiste que usas carpetas compartidas, un NAS o " +
        "impresoras en red, y algunos lo necesitan.";

    // ---------- Firma SMB ----------

    private static Veredicto FirmaSmb(Contexto contexto)
    {
        ConfiguracionSmb smb = contexto.Fuentes.LeerConfiguracionSmb();
        // Si Windows no lo dice por WMI, se mira el Registro; sin valor, lo que viene de serie en cada edición.
        bool deSerie = !contexto.EsHome && contexto.Windows.Compilacion >= 26100;
        bool? cliente = smb.ClienteExigeFirma ?? DwordComoSiNo(@"SYSTEM\CurrentControlSet\Services\LanmanWorkstation\Parameters",
            "RequireSecuritySignature");
        bool? servidor = smb.ServidorExigeFirma ?? DwordComoSiNo(@"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters",
            "RequireSecuritySignature");
        bool deducido = cliente is null || servidor is null;
        cliente ??= deSerie;
        servidor ??= deSerie;
        var detalle = new List<string>
        {
            "La firma SMB comprueba que nadie cambia por el camino lo que se copia a o desde una carpeta compartida.",
            "Al conectarte a carpetas de otros equipos: " + (cliente == true ? "la exige." : "no la exige."),
            "En las carpetas que compartes tú: " + (servidor == true ? "la exige." : "no la exige."),
            contexto.EsHome
                ? "En Windows 11 Home no viene obligatoria."
                : contexto.Windows.Compilacion >= 26100
                    ? "En Windows 11 Pro y superiores viene obligatoria desde la versión 24H2."
                    : "En las versiones de Windows 11 anteriores a la 24H2 no venía obligatoria.",
        };
        if (deducido) detalle.Add("Parte de esto se ha deducido de la edición de Windows: " + (smb.Motivo.Length > 0 ? smb.Motivo : "no se ha podido leer."));
        if (Servicio("LanmanServer") is (true, { EnMarcha: false }))
            detalle.Add("El servicio que comparte tus carpetas (Servidor) está parado: la firma de tus carpetas compartidas no se usa ahora.");
        if (cliente == true && servidor == true)
            return new Veredicto(Semaforo.Verde, "La firma SMB es obligatoria en las dos direcciones.", detalle);

        const string Consejo = "Para exigirla, abre «Terminal (administrador)» y escribe: Set-SmbClientConfiguration " +
            "-RequireSecuritySignature $true y Set-SmbServerConfiguration -RequireSecuritySignature $true. Si después un NAS o " +
            "una impresora antigua deja de funcionar, vuelve a ponerlo con $false.";
        string resumen = cliente == false && servidor == false
            ? "La firma SMB no es obligatoria."
            : cliente == false
                ? "La firma SMB no es obligatoria al conectarte a carpetas de otros equipos."
                : "La firma SMB no es obligatoria en las carpetas que compartes.";
        if (contexto.Perfil.RedLocal)
            return new Veredicto(Semaforo.Info, resumen + " " + DependeDeTusDispositivos, detalle, Consejo);
        return new Veredicto(Semaforo.Amarillo, resumen, detalle, Consejo);
    }

    /// <returns>true si el DWORD vale 1, false si vale 0, null si no está.</returns>
    private static bool? DwordComoSiNo(string ruta, string nombre) => Dword(ruta, nombre) switch
    {
        null => null,
        0 => false,
        _ => true,
    };

    // ---------- Acceso remoto ----------

    private static Veredicto AccesoRemoto()
    {
        (string Servicio, string Nombre, string QueHace)[] servicios =
        [
            ("WinRM", "WinRM (PowerShell remoto)", "deja manejar este equipo por la red con PowerShell"),
            ("sshd", "Servidor OpenSSH", "deja entrar en este equipo por SSH"),
            ("RemoteRegistry", "Registro remoto", "deja leer y cambiar el Registro de este equipo desde la red"),
            ("W3SVC", "Servidor web IIS", "publica páginas web desde este equipo"),
        ];
        var detalle = new List<string>
        {
            "Estos servicios permiten manejar el equipo o pedirle cosas desde la red. En un equipo de casa no suelen hacer falta.",
        };
        var estados = new List<Semaforo>();
        int sinLeer = 0;
        foreach ((string nombre, string titulo, string queHace) in servicios)
        {
            (bool leido, EstadoServicio? estado) = Servicio(nombre);
            if (!leido)
            {
                sinLeer++;
                detalle.Add(Linea(Semaforo.SinDatos, $"{titulo}: no se ha podido mirar."));
                continue;
            }
            if (estado is null) continue; // no está instalado
            if (estado.EnMarcha || estado.Inicio == TipoInicio.Automatico)
            {
                estados.Add(Semaforo.Amarillo);
                detalle.Add(Linea(Semaforo.Amarillo, $"{titulo}: {(estado.EnMarcha ? "en marcha" : "arranca solo al encender")}; " +
                    $"{queHace}."));
            }
            else
            {
                detalle.Add(Linea(Semaforo.Info, $"{titulo}: instalado, pero " +
                    (estado.Inicio == TipoInicio.Deshabilitado ? "desactivado." : "parado (solo arranca si algo lo pide).")));
            }
        }
        if (sinLeer == servicios.Length)
            return new Veredicto(Semaforo.SinDatos, "No se han podido mirar los servicios de acceso remoto.", detalle);
        if (estados.Count > 0)
        {
            return new Veredicto(Semaforo.Amarillo, $"Hay {Cuantos(estados.Count, "servicio", "servicios")} de acceso remoto " +
                "en marcha.", detalle, "Si no los usas tú (o quien administra el equipo), páralos y ponlos en «Deshabilitado» en " +
                "la consola de servicios (services.msc). Si los usas, que tengan contraseñas fuertes y el cortafuegos los limite " +
                "a tu red.") { EsLista = true };
        }
        return new Veredicto(Semaforo.Verde, "No hay servicios de acceso remoto en marcha (WinRM, SSH, Registro remoto, IIS).",
            detalle) { EsLista = true };
    }

    // ---------- TLS ----------

    private static Veredicto CifradoTls()
    {
        const string Raiz = @"SYSTEM\CurrentControlSet\Control\SecurityProviders\SCHANNEL\Protocols";
        var detalle = new List<string>
        {
            "TLS cifra las conexiones (las páginas con candado, las actualizaciones…). Lo seguro hoy es TLS 1.2 y 1.3; SSL y " +
            "TLS 1.0 y 1.1 son antiguos y tienen fallos conocidos.",
        };
        var avisos = new List<string>();
        foreach (string protocolo in new[] { "TLS 1.2", "TLS 1.3" })
        {
            foreach (string lado in new[] { "Client", "Server" })
            {
                string ruta = $@"{Raiz}\{protocolo}\{lado}";
                if (Dword(ruta, "Enabled") == 0 || Dword(ruta, "DisabledByDefault") == 1)
                    avisos.Add($"{protocolo} está desactivado a mano ({NombreDelLado(lado)}): algunas conexiones pueden fallar.");
            }
        }
        foreach (string protocolo in new[] { "SSL 2.0", "SSL 3.0", "TLS 1.0", "TLS 1.1" })
        {
            foreach (string lado in new[] { "Client", "Server" })
            {
                string ruta = $@"{Raiz}\{protocolo}\{lado}";
                int? activado = Dword(ruta, "Enabled");
                if (activado is int numero && numero != 0 && Dword(ruta, "DisabledByDefault") != 1)
                    avisos.Add($"{protocolo} está activado a mano ({NombreDelLado(lado)}).");
            }
        }
        if (avisos.Count == 0)
        {
            detalle.Add("No hay ningún protocolo cambiado a mano: Windows usa lo que trae de serie.");
            return new Veredicto(Semaforo.Verde, "Las conexiones cifradas usan lo que Windows trae de serie (TLS 1.2 y 1.3).", detalle);
        }
        detalle.AddRange(avisos.Select(aviso => Linea(Semaforo.Amarillo, aviso)));
        return new Veredicto(Semaforo.Amarillo, "Hay protocolos de cifrado cambiados a mano.", detalle,
            "Lo hacen algunos programas para servidores o guías antiguas. Si no sabes por qué están, quien te ayude con el " +
            $"equipo puede borrar los valores de HKLM\\{Raiz}.") { EsLista = true };
    }

    private static string NombreDelLado(string lado) => lado == "Client" ? "al conectarse a otros" : "en lo que sirve este equipo";

    // ---------- Nombres en la red local: LLMNR, NetBIOS, WPAD y mDNS ----------

    private static Veredicto NombresEnLaRedLocal(Contexto contexto)
    {
        PerfilEquipo perfil = contexto.Perfil;
        var detalle = new List<string>
        {
            "Son formas de encontrar otros equipos por su nombre en la red local. En una red pública (cafetería, hotel), otro " +
            "equipo puede contestar haciéndose pasar por el que buscas y quedarse con tu contraseña.",
        };
        var estados = new List<Semaforo>();
        Semaforo SiEstaEncendido(bool redLocalLoNecesita) =>
            redLocalLoNecesita && perfil.RedLocal ? Semaforo.Info : perfil.EsPortatil ? Semaforo.Amarillo : Semaforo.Info;

        // LLMNR: solo lo apaga la directiva «Desactivar resolución de nombres de multidifusión».
        bool llmnr = Dword(@"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast") != 0;
        Anotar("LLMNR", llmnr, SiEstaEncendido(false), "pregunta a toda la red local por los nombres que el DNS no conoce");

        // NetBIOS: un ajuste por cada conexión activa (0 = lo que diga el router, 1 = encendido, 2 = apagado).
        bool? netbios = NetbiosEncendido(contexto, out string conexiones);
        if (netbios is bool encendido)
            Anotar("NetBIOS sobre TCP/IP", encendido, SiEstaEncendido(true), "el sistema antiguo de nombres de las redes de Windows" + conexiones);
        else
            detalle.Add(Linea(Semaforo.SinDatos, "NetBIOS sobre TCP/IP: no se ha podido mirar."));

        // WPAD: «Detectar la configuración automáticamente» del proxy, salvo que el servicio o el Registro lo apaguen.
        bool wpad = WpadEncendido();
        Anotar("WPAD (buscar un proxy solo)", wpad, SiEstaEncendido(false), "pregunta a la red si hay un proxy y lo usa");

        // mDNS: lo usan impresoras, Chromecast y AirPlay. Solo se informa.
        bool mdns = Dword(@"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters", "EnableMDNS") != 0;
        detalle.Add(Linea(Semaforo.Info, "mDNS: " + (mdns
            ? "encendido (lo usan impresoras, Chromecast y AirPlay para aparecer solos)."
            : "apagado.")));

        void Anotar(string nombre, bool encendidoAhora, Semaforo siEncendido, string queHace)
        {
            if (!encendidoAhora)
            {
                detalle.Add(Linea(Semaforo.Verde, nombre + ": apagado."));
                return;
            }
            estados.Add(siEncendido);
            detalle.Add(Linea(siEncendido, $"{nombre}: encendido; {queHace}."));
        }

        Semaforo estado = Peor(estados);
        string consejo = "LLMNR se apaga con la directiva «Desactivar resolución de nombres de multidifusión» (Windows Pro). " +
            "NetBIOS, en Panel de control > Conexiones de red > tu conexión > Propiedades > Protocolo de Internet versión 4 > " +
            "Opciones avanzadas > WINS > «Deshabilitar NetBIOS sobre TCP/IP». WPAD, apagando «Detectar la configuración " +
            "automáticamente» en Configuración > Red e Internet > Proxy si no usas un proxy." +
            (perfil.RedLocal ? " Con un NAS o impresoras antiguas, apaga NetBIOS solo si después siguen apareciendo." : "");
        string resumen = estado switch
        {
            Semaforo.Amarillo => "En un portátil que se conecta a redes públicas, conviene apagar estos sistemas antiguos de nombres.",
            Semaforo.Info when estados.Count > 0 => perfil.RedLocal
                ? "Hay sistemas antiguos de nombres encendidos. " + DependeDeTusDispositivos
                : "Hay sistemas antiguos de nombres encendidos, como viene Windows. En casa el riesgo es bajo.",
            _ => "Los sistemas antiguos de nombres (LLMNR, NetBIOS y WPAD) están apagados.",
        };
        return new Veredicto(estado, resumen, detalle, estados.Count > 0 ? consejo : null) { EsLista = true };
    }

    /// <returns>true si alguna conexión activa usa NetBIOS, false si ninguna, null si no se ha podido mirar.</returns>
    private static bool? NetbiosEncendido(Contexto contexto, out string conexiones)
    {
        conexiones = "";
        if (Servicio("NetBT") is (true, { Inicio: TipoInicio.Deshabilitado })) return false;
        IReadOnlyList<AdaptadorDeRed> adaptadores;
        try
        {
            adaptadores = contexto.Fuentes.LeerAdaptadores();
        }
        catch (Exception)
        {
            return null;
        }
        if (adaptadores.Count == 0) return false;
        var encendidas = new List<string>();
        foreach (AdaptadorDeRed adaptador in adaptadores)
        {
            int? opcion = Dword($@"SYSTEM\CurrentControlSet\Services\NetBT\Parameters\Interfaces\Tcpip_{adaptador.Id}",
                "NetbiosOptions");
            if (opcion != 2) encendidas.Add(adaptador.Nombre);
        }
        if (encendidas.Count > 0) conexiones = " (en " + string.Join(", ", encendidas.Select(nombre => "«" + nombre + "»")) + ")";
        return encendidas.Count > 0;
    }

    private static bool WpadEncendido()
    {
        if (Servicio("WinHttpAutoProxySvc") is (true, { Inicio: TipoInicio.Deshabilitado })) return false;
        if (Dword(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings\WinHttp", "DisableWpad") == 1) return false;
        // El byte 8 de DefaultConnectionSettings guarda las casillas del proxy; 0x08 es «Detectar la configuración automáticamente».
        object? ajustes = Valor(true, @"Software\Microsoft\Windows\CurrentVersion\Internet Settings\Connections",
            "DefaultConnectionSettings");
        return ajustes is not byte[] bytes || bytes.Length <= 8 || (bytes[8] & 0x08) != 0;
    }

    // ---------- Archivo hosts ----------

    /// <summary>Nombres que usan Windows Update, Defender y SmartScreen: bloquearlos deja el equipo sin protección al día.</summary>
    private static readonly string[] DominiosDeSeguridad =
    [
        "windowsupdate.com", "update.microsoft.com", "delivery.mp.microsoft.com", "wdcp.microsoft.com", "wdcpalt.microsoft.com",
        "definitionupdates.microsoft.com", "smartscreen.microsoft.com", "smartscreen-prod.microsoft.com",
        "checkappexec.microsoft.com", "urs.microsoft.com",
    ];

    private static Veredicto ArchivoHosts(Contexto contexto)
    {
        string deSiempre = Path.Combine(Rutas.System32, @"drivers\etc");
        string? apuntada = Texto(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", "DataBasePath");
        string carpeta = apuntada is { Length: > 0 } ? Environment.ExpandEnvironmentVariables(apuntada.Trim()) : deSiempre;
        var detalle = new List<string>
        {
            "El archivo hosts dice a qué dirección va cada nombre antes de preguntar al DNS. Se usa para bloquear publicidad, " +
            "pero un programa malicioso puede usarlo para llevarte a páginas falsas o impedir que Windows se actualice.",
        };
        var estados = new List<Semaforo>();
        if (!Path.TrimEndingDirectorySeparator(carpeta).Equals(deSiempre, StringComparison.OrdinalIgnoreCase))
        {
            estados.Add(Semaforo.Amarillo);
            detalle.Add(Linea(Semaforo.Amarillo, $"Windows busca el archivo hosts en otra carpeta: {carpeta} (lo normal es {deSiempre})."));
        }
        LecturaArchivo archivo = contexto.Fuentes.LeerLineas(Path.Combine(carpeta, "hosts"));
        if (!archivo.Existe)
        {
            detalle.Add("No hay archivo hosts: Windows funciona igual (pregunta todo al DNS).");
            return new Veredicto(estados.Count > 0 ? Semaforo.Amarillo : Semaforo.Info, "No hay archivo hosts.", detalle) { EsLista = true };
        }
        if (archivo.Lineas is not IReadOnlyList<string> lineas)
            return new Veredicto(Semaforo.SinDatos, "No se ha podido leer el archivo hosts.", [.. detalle, archivo.Motivo]);

        var bloqueos = new List<string>();
        var bloqueosDeSeguridad = new List<string>();
        var locales = new List<string>();
        var publicas = new List<string>();
        foreach (string crudo in lineas)
        {
            int almohadilla = crudo.IndexOf('#');
            string linea = (almohadilla >= 0 ? crudo[..almohadilla] : crudo).Trim();
            if (linea.Length == 0) continue;
            string[] partes = linea.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length < 2 || !IPAddress.TryParse(partes[0], out IPAddress? direccion)) continue;
            foreach (string nombre in partes.Skip(1))
            {
                if (nombre.Equals("localhost", StringComparison.OrdinalIgnoreCase) && IPAddress.IsLoopback(direccion)) continue;
                if (EsBloqueo(direccion))
                {
                    if (EsDominioDeSeguridad(nombre)) bloqueosDeSeguridad.Add(nombre);
                    else bloqueos.Add(nombre);
                }
                else if (EsNombreLocal(nombre) || EsDireccionLocal(direccion))
                {
                    locales.Add($"{nombre} → {direccion}");
                }
                else
                {
                    publicas.Add($"{nombre} → {direccion}");
                }
            }
        }
        if (bloqueosDeSeguridad.Count > 0)
        {
            estados.Add(Semaforo.Amarillo);
            detalle.Add(Linea(Semaforo.Amarillo, "Bloquea nombres que usan Windows Update, Defender o SmartScreen: " +
                Lista(bloqueosDeSeguridad) + ". Así Windows no se actualiza ni comprueba las descargas."));
        }
        if (publicas.Count > 0)
        {
            estados.Add(Semaforo.Amarillo);
            detalle.Add(Linea(Semaforo.Amarillo, "Lleva nombres de Internet a una dirección fija: " + Lista(publicas) +
                ". Si no lo pusiste tú (o un programa que conoces), puede ser un engaño."));
        }
        if (locales.Count > 0)
        {
            estados.Add(Semaforo.Info);
            detalle.Add(Linea(Semaforo.Info, "Nombres de tu red local: " + Lista(locales) + "."));
        }
        if (bloqueos.Count > 0)
        {
            estados.Add(Semaforo.Info);
            detalle.Add(Linea(Semaforo.Info, bloqueos.Count > LineasMaximas
                ? $"Bloquea {bloqueos.Count} nombres (seguramente una lista para quitar publicidad)."
                : "Bloquea: " + Lista(bloqueos) + "."));
        }
        Semaforo estado = Peor(estados);
        if (estados.Count == 0)
        {
            detalle.Add("Solo tiene las líneas de ejemplo que trae Windows (o ninguna).");
            return new Veredicto(Semaforo.Verde, "El archivo hosts no cambia ningún nombre.", detalle) { EsLista = true };
        }
        string resumen = estado == Semaforo.Amarillo
            ? "El archivo hosts cambia nombres importantes: revisa que lo pusiste tú."
            : "El archivo hosts tiene entradas puestas a mano (bloqueos o nombres de tu red).";
        return new Veredicto(estado, resumen, detalle, estado == Semaforo.Amarillo
            ? $"Ábrelo con el Bloc de notas como administrador ({Path.Combine(carpeta, "hosts")}) y borra las líneas que no " +
              "reconozcas. Después, analiza el equipo con tu antivirus."
            : null) { EsLista = true };
    }

    /// <summary>Una lista corta en una línea; si es larga, las primeras y cuántas faltan.</summary>
    private static string Lista(IReadOnlyCollection<string> elementos, int maximo = 8) =>
        string.Join(", ", elementos.Take(maximo)) + (elementos.Count > maximo ? $" y {elementos.Count - maximo} más" : "");

    private static bool EsBloqueo(IPAddress direccion) =>
        direccion.Equals(IPAddress.Any) || direccion.Equals(IPAddress.IPv6Any) || IPAddress.IsLoopback(direccion);

    private static bool EsDominioDeSeguridad(string nombre) => DominiosDeSeguridad.Any(dominio =>
        nombre.Equals(dominio, StringComparison.OrdinalIgnoreCase)
        || nombre.EndsWith("." + dominio, StringComparison.OrdinalIgnoreCase));

    private static bool EsNombreLocal(string nombre) =>
        !nombre.Contains('.')
        || new[] { ".local", ".lan", ".home", ".home.arpa", ".internal", ".localdomain", ".localhost", ".intranet", ".corp" }
            .Any(final => nombre.EndsWith(final, StringComparison.OrdinalIgnoreCase));

    /// <summary>Direcciones privadas: las de casa, las de enlace local y las de la propia máquina.</summary>
    internal static bool EsDireccionLocal(IPAddress direccion)
    {
        if (IPAddress.IsLoopback(direccion)) return true;
        if (direccion.IsIPv4MappedToIPv6) direccion = direccion.MapToIPv4();
        if (direccion.AddressFamily == AddressFamily.InterNetworkV6)
        {
            byte primero = direccion.GetAddressBytes()[0];
            return direccion.IsIPv6LinkLocal || direccion.IsIPv6SiteLocal || (primero & 0xFE) == 0xFC; // fc00::/7
        }
        byte[] b = direccion.GetAddressBytes();
        return b[0] == 10
            || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254)
            || (b[0] == 100 && b[1] >= 64 && b[1] <= 127); // la que usan algunos proveedores (CGNAT)
    }

    // ---------- Servidores DNS ----------

    private static readonly Dictionary<string, string> ServidoresConocidos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["1.1.1.1"] = "Cloudflare", ["1.0.0.1"] = "Cloudflare", ["2606:4700:4700::1111"] = "Cloudflare",
        ["2606:4700:4700::1001"] = "Cloudflare", ["1.1.1.2"] = "Cloudflare (bloquea malware)", ["1.0.0.2"] = "Cloudflare (bloquea malware)",
        ["8.8.8.8"] = "Google", ["8.8.4.4"] = "Google", ["2001:4860:4860::8888"] = "Google", ["2001:4860:4860::8844"] = "Google",
        ["9.9.9.9"] = "Quad9 (bloquea malware)", ["149.112.112.112"] = "Quad9 (bloquea malware)", ["2620:fe::fe"] = "Quad9 (bloquea malware)",
        ["208.67.222.222"] = "OpenDNS", ["208.67.220.220"] = "OpenDNS",
        ["94.140.14.14"] = "AdGuard (bloquea publicidad)", ["94.140.15.15"] = "AdGuard (bloquea publicidad)",
    };

    private static Veredicto ServidoresDns(Contexto contexto)
    {
        IReadOnlyList<AdaptadorDeRed> adaptadores = contexto.Fuentes.LeerAdaptadores();
        var detalle = new List<string>
        {
            "El servidor DNS traduce los nombres (como microsoft.com) a direcciones. Si un programa malicioso lo cambia, puede " +
            "llevarte a páginas falsas aunque escribas bien la dirección.",
        };
        if (adaptadores.Count == 0)
            return new Veredicto(Semaforo.Info, "No hay ninguna conexión de red activa.", detalle) { EsLista = true };
        bool hayDesconocidos = false;
        foreach (AdaptadorDeRed adaptador in adaptadores)
        {
            if (adaptador.Dns.Count == 0)
            {
                detalle.Add(Linea(Semaforo.Info, $"«{adaptador.Nombre}»: sin servidores DNS."));
                continue;
            }
            IEnumerable<string> descritos = adaptador.Dns.Select(servidor =>
            {
                if (ServidoresConocidos.TryGetValue(servidor, out string? quien)) return $"{servidor} ({quien})";
                if (IPAddress.TryParse(servidor, out IPAddress? direccion) && EsDireccionLocal(direccion))
                    return $"{servidor} (de tu red: normalmente el router)";
                hayDesconocidos = true;
                return $"{servidor} (otro servidor de Internet)";
            });
            detalle.Add(Linea(Semaforo.Info, $"«{adaptador.Nombre}»: {string.Join(", ", descritos)}."));
        }
        return new Veredicto(Semaforo.Info, "Estos son los servidores DNS de tus conexiones.", detalle, hayDesconocidos
            ? "«Otro servidor de Internet» suele ser el de tu proveedor. Si no lo pusiste tú ni lo reconoces, cámbialo a " +
              "«Automático (DHCP)» en " + TextoRedEInternet + " > tu conexión > Asignación de servidor DNS."
            : null) { EsLista = true };
    }
}
