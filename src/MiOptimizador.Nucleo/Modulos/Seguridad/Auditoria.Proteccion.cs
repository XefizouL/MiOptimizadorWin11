using System.Globalization;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Reglas del antivirus, el cortafuegos, SmartScreen, Smart App Control y el control de cuentas.</summary>
internal static partial class Auditoria
{
    // Páginas de Seguridad de Windows. Las windowsdefender: no están documentadas, pero son las que usa la propia app.
    private const string EnlaceAntivirus = "windowsdefender://threat";
    private const string TextoAntivirus = "Seguridad de Windows > Protección antivirus y contra amenazas";
    private const string EnlaceAjustesAntivirus = "windowsdefender://threatsettings";
    private const string TextoAjustesAntivirus = TextoAntivirus + " > Administrar la configuración";
    private const string EnlaceProveedores = "windowsdefender://providers";
    private const string TextoProveedores = "Seguridad de Windows > Configuración > Proveedores de seguridad";
    private const string EnlaceRed = "windowsdefender://network";
    private const string TextoRed = "Seguridad de Windows > Firewall y protección de red";
    private const string EnlaceAplicaciones = "windowsdefender://appbrowser";
    private const string TextoAplicaciones = "Seguridad de Windows > Control de aplicaciones y navegador";
    private const string EnlaceSac = "windowsdefender://smartapp";
    private const string TextoSac = TextoAplicaciones + " > Configuración de Smart App Control";
    private const string EnlaceCuentas = "windowsdefender://account";
    private const string TextoCuentas = "Seguridad de Windows > Protección de cuentas";

    private const string RutaUac = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";

    // ---------- Antivirus ----------

    private enum ModoDefender
    {
        Activo,
        Pasivo,
        Apagado,
        Desconocido,
    }

    private static Veredicto Antivirus(Contexto contexto)
    {
        LecturaDefender lectura = contexto.Defender;
        DatosDefender? defender = lectura.Datos;
        IReadOnlyList<ProteccionInstalada>? productos = Productos(contexto, TipoProteccion.Antivirus);
        ModoDefender modo = defender is null ? ModoDefender.Desconocido : Modo(defender);

        var detalle = new List<string>();
        if (defender is null) detalle.Add("No se ha podido leer Microsoft Defender. " + lectura.Motivo);
        else DescribirDefender(defender, modo, detalle);
        if (productos is not null)
            detalle.AddRange(productos.Select(producto => "Antivirus que conoce Seguridad de Windows: " + Describir(producto) + "."));
        ProteccionInstalada? activo = productos?.FirstOrDefault(producto => producto.Estado == EstadoProteccion.Activa);
        // Defender también sale en esa lista: cuando es él el que falla, solo puede tapar el hueco otro antivirus.
        ProteccionInstalada? otroActivo = productos?.FirstOrDefault(producto =>
            producto.Estado == EstadoProteccion.Activa && !EsDefender(producto.Nombre));

        if (defender is not null && modo == ModoDefender.Activo)
        {
            if (defender.TiempoReal == false)
            {
                // Sin la protección en tiempo real, Defender no vigila nada aunque Seguridad de Windows tarde en darlo por apagado.
                if (otroActivo is not null) return OtroAntivirus(otroActivo, detalle);
                return new Veredicto(Semaforo.Rojo,
                    "La protección en tiempo real está desactivada: ningún antivirus vigila lo que abres o descargas.", detalle,
                    "Enciéndela en Seguridad de Windows. Si la apagaste para instalar algo, vuelve a encenderla al terminar.")
                {
                    Enlace = EnlaceAjustesAntivirus,
                    TextoEnlace = TextoAjustesAntivirus,
                };
            }
            if (defender.FirmasNuncaActualizadas || defender.FirmasCaducadas == true || defender.DiasDeFirmas > 7)
            {
                return new Veredicto(Semaforo.Rojo,
                    "Las definiciones de virus están caducadas: Microsoft Defender no reconoce las amenazas nuevas.", detalle,
                    "Conéctate a Internet y busca actualizaciones en Windows Update, o pulsa «Buscar actualizaciones» en " +
                    "Seguridad de Windows.");
            }

            var avisos = new List<string>();
            var consejos = new List<string>();
            if (defender.TiempoReal is null) avisos.Add("no se ha podido saber si la protección en tiempo real está encendida");
            if (defender.DiasDeFirmas is uint dias && dias >= 3)
            {
                avisos.Add($"las definiciones de virus tienen {Dias((int)dias)}");
                consejos.Add("Conéctate a Internet y busca actualizaciones en Windows Update.");
            }
            bool sinProteccionContraAlteraciones = defender.ProteccionContraAlteraciones == false;
            if (sinProteccionContraAlteraciones)
            {
                avisos.Add("la protección contra alteraciones está apagada: un programa malicioso podría desactivar el antivirus");
                consejos.Add("Enciende la «Protección contra alteraciones» en la configuración del antivirus de Seguridad de Windows.");
            }
            if (avisos.Count > 0)
            {
                return new Veredicto(Semaforo.Amarillo, "Microsoft Defender te protege, pero " + string.Join("; ", avisos) + ".",
                    detalle, consejos.Count > 0 ? string.Join(" ", consejos) : null)
                {
                    Enlace = sinProteccionContraAlteraciones ? EnlaceAjustesAntivirus : null,
                    TextoEnlace = sinProteccionContraAlteraciones ? TextoAjustesAntivirus : null,
                };
            }
            return new Veredicto(Semaforo.Verde, "Microsoft Defender te protege en tiempo real y está al día.", detalle);
        }

        // Defender no es el que protege: hay otro antivirus, está apagado o no se sabe. Si Seguridad de Windows da alguno
        // por activo (también Defender, cuando no se ha podido leer lo que dice de sí mismo), ese es el que protege.
        if (activo is not null) return OtroAntivirus(activo, detalle);
        ProteccionInstalada? parado = productos?.FirstOrDefault(producto =>
            (producto.Estado is EstadoProteccion.Pausada or EstadoProteccion.Caducada) && !EsDefender(producto.Nombre));
        if (parado is not null)
        {
            string como = parado.Estado == EstadoProteccion.Pausada ? "en pausa" : "caducado";
            return new Veredicto(Semaforo.Amarillo, $"«{parado.Nombre}» está {como}: ahora mismo no te protege del todo.", detalle,
                "Ábrelo y reactívalo, o renueva su licencia. Si ya no lo usas, desinstálalo: Microsoft Defender se encenderá solo.")
            {
                Enlace = EnlaceProveedores,
                TextoEnlace = TextoProveedores,
            };
        }
        if (productos is not null)
        {
            return new Veredicto(Semaforo.Rojo, "Ningún antivirus está activo.", detalle,
                "Enciende la protección en tiempo real de Microsoft Defender en Seguridad de Windows, o activa tu antivirus.")
            {
                Enlace = EnlaceAjustesAntivirus,
                TextoEnlace = TextoAjustesAntivirus,
            };
        }

        // Sin la lista de Seguridad de Windows (Windows Server, o no ha respondido) solo queda lo que dice Defender.
        if (defender is null) return new Veredicto(Semaforo.SinDatos, "No se ha podido comprobar el antivirus.", detalle);
        return modo switch
        {
            ModoDefender.Pasivo => new Veredicto(Semaforo.Amarillo,
                "Microsoft Defender está en modo pasivo y no se ha podido saber qué otro antivirus te protege.", detalle,
                "Comprueba en Seguridad de Windows que tu antivirus está activo y al día."),
            ModoDefender.Apagado => new Veredicto(Semaforo.Rojo,
                "Microsoft Defender está apagado y no se ha podido comprobar si hay otro antivirus.", detalle,
                "Comprueba en Seguridad de Windows que tienes algún antivirus activo."),
            _ => new Veredicto(Semaforo.Amarillo, "No se ha podido saber si Microsoft Defender te está protegiendo.", detalle,
                "Mira en Seguridad de Windows que la protección antivirus esté activa."),
        };
    }

    private static ModoDefender Modo(DatosDefender defender)
    {
        string modo = defender.ModoEjecucion ?? "";
        // «Passive Mode», «SxS Passive Mode» y «EDR Block Mode»: otro antivirus hace el trabajo principal.
        if (modo.Contains("passive", StringComparison.OrdinalIgnoreCase) || modo.Contains("EDR", StringComparison.OrdinalIgnoreCase))
            return ModoDefender.Pasivo;
        if (modo.Contains("not running", StringComparison.OrdinalIgnoreCase) || defender.MotorActivo == false
            || defender.AntivirusActivo == false)
            return ModoDefender.Apagado;
        if (modo.Contains("normal", StringComparison.OrdinalIgnoreCase) || (modo.Length == 0 && defender.AntivirusActivo == true))
            return ModoDefender.Activo;
        return ModoDefender.Desconocido;
    }

    private static void DescribirDefender(DatosDefender defender, ModoDefender modo, List<string> detalle)
    {
        detalle.Add("Microsoft Defender: " + modo switch
        {
            ModoDefender.Activo => "activo",
            ModoDefender.Pasivo => "en modo pasivo (deja el trabajo a otro antivirus)",
            ModoDefender.Apagado => "apagado",
            _ => $"en un modo que no se conoce («{defender.ModoEjecucion}»)",
        } + ".");
        if (defender.TiempoReal is bool tiempoReal)
            detalle.Add("Protección en tiempo real: " + (tiempoReal ? "encendida." : "apagada."));
        if (defender.FirmasNuncaActualizadas) detalle.Add("Definiciones de virus: nunca se han actualizado.");
        else if (defender.DiasDeFirmas is uint dias) detalle.Add("Definiciones de virus: " + (dias == 0 ? "de hoy." : $"de hace {Dias((int)dias)}."));
        if (defender.ProteccionContraAlteraciones is bool alteraciones)
            detalle.Add("Protección contra alteraciones: " + (alteraciones ? "encendida." : "apagada."));
    }

    private static Veredicto OtroAntivirus(ProteccionInstalada producto, List<string> detalle) => producto.AlDia == false
        ? new Veredicto(Semaforo.Amarillo, $"«{producto.Nombre}» está activo, pero no está al día.", detalle,
            "Ábrelo y actualízalo, o comprueba que su licencia sigue en vigor.")
        {
            Enlace = EnlaceProveedores,
            TextoEnlace = TextoProveedores,
        }
        : new Veredicto(Semaforo.Verde, $"Te protege «{producto.Nombre}».", detalle)
        {
            Enlace = EnlaceProveedores,
            TextoEnlace = TextoProveedores,
        };

    /// <returns>null si no se ha podido preguntar a Seguridad de Windows (Windows Server no la tiene).</returns>
    private static IReadOnlyList<ProteccionInstalada>? Productos(Contexto contexto, TipoProteccion tipo)
    {
        if (contexto.EsServidor) return null;
        try
        {
            return contexto.Fuentes.LeerProtecciones(tipo);
        }
        catch (Exception e)
        {
            // Sin esta lista el punto sigue con lo demás.
            Bitacora.Escribir($"Auditoría de seguridad: no se ha podido leer la lista de {tipo}: {e.GetType().Name}: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// El antivirus de Windows en la lista de Seguridad de Windows. El nombre cambia con el idioma («Antivirus de Microsoft
    /// Defender») y con la versión («Windows Defender»), pero siempre lleva una de las dos marcas.
    /// </summary>
    private static bool EsDefender(string nombre) =>
        nombre.Contains("Microsoft Defender", StringComparison.OrdinalIgnoreCase)
        || nombre.Contains("Windows Defender", StringComparison.OrdinalIgnoreCase);

    private static string Describir(ProteccionInstalada producto)
    {
        string estado = producto.Estado switch
        {
            EstadoProteccion.Activa => "activo",
            EstadoProteccion.Apagada => "apagado",
            EstadoProteccion.Pausada => "en pausa",
            EstadoProteccion.Caducada => "caducado",
            _ => "estado desconocido",
        };
        string firmas = producto.AlDia switch
        {
            true => ", al día",
            false => ", sin actualizar",
            null => "",
        };
        return $"«{producto.Nombre}» ({estado}{firmas})";
    }

    // ---------- Cortafuegos ----------

    /// <param name="Directiva">Nombre de la carpeta en las directivas.</param>
    /// <param name="Local">Nombre de la carpeta en el ajuste del equipo (la red privada se llama ahí «StandardProfile»).</param>
    private sealed record PerfilDeRed(int Bit, string Redes, string Directiva, string Local);

    private static readonly PerfilDeRed[] PerfilesDeRed =
    [
        new(1, "de dominio (las de una empresa)", "DomainProfile", "DomainProfile"),
        new(2, "privadas (como la de casa)", "PrivateProfile", "StandardProfile"),
        new(4, "públicas (como la de un bar o un aeropuerto)", "PublicProfile", "PublicProfile"),
    ];

    private static Veredicto Cortafuegos(Contexto contexto)
    {
        const string Directivas = @"SOFTWARE\Policies\Microsoft\WindowsFirewall\";
        const string Locales = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\";
        var detalle = new List<string>();
        var apagados = new List<PerfilDeRed>();
        bool apagadoPorDirectiva = false;
        foreach (PerfilDeRed perfil in PerfilesDeRed)
        {
            // Primero la directiva (gana siempre), luego la directiva antigua, luego el ajuste del equipo; si no hay nada, encendido.
            int? valor = Dword(Directivas + perfil.Directiva, "EnableFirewall");
            if (valor is null && perfil.Bit != 1) valor = Dword(Directivas + "StandardProfile", "EnableFirewall");
            bool porDirectiva = valor is not null;
            if (valor is null) valor = Dword(Locales + perfil.Local, "EnableFirewall");
            string fuente = porDirectiva ? "lo impone una directiva de tu organización"
                : valor is null ? "como viene en Windows" : "ajuste de este equipo";
            bool encendido = valor != 0;
            detalle.Add($"Redes {perfil.Redes}: {(encendido ? "encendido" : "apagado")} ({fuente}).");
            if (!encendido)
            {
                apagados.Add(perfil);
                apagadoPorDirectiva |= porDirectiva;
            }
        }

        int? activos = PerfilesActivos(contexto);
        if (activos is int enUso) detalle.Add("Red que usas ahora: " + NombrarPerfiles(enUso) + ".");
        (bool leido, EstadoServicio? servicio) = Servicio("MpsSvc");
        bool parado = leido && servicio is not { EnMarcha: true };
        detalle.Add("Servicio del cortafuegos de Windows: " +
            (!leido ? "no se ha podido leer." : servicio is null ? "no existe." : parado ? "parado." : "en marcha."));

        IReadOnlyList<ProteccionInstalada> otros = Productos(contexto, TipoProteccion.Cortafuegos)?
            .Where(producto => !EsDeWindows(producto.Nombre)).ToList() ?? [];
        detalle.AddRange(otros.Select(producto => "Otro cortafuegos que conoce Seguridad de Windows: " + Describir(producto) + "."));
        ProteccionInstalada? otroActivo = otros.FirstOrDefault(producto => producto.Estado == EstadoProteccion.Activa);

        if (parado)
        {
            return otroActivo is not null
                ? CortafuegosDeOtro(otroActivo, detalle)
                : new Veredicto(Semaforo.Rojo, "El servicio del cortafuegos de Windows está parado: el cortafuegos no te protege.",
                    detalle, "Reinicia el equipo. Si sigue parado, puede que otro programa lo haya desactivado: revisa los " +
                    "programas de seguridad que tengas instalados.");
        }
        if (apagados.Count == 0) return new Veredicto(Semaforo.Verde, "El cortafuegos está encendido en todas las redes.", detalle);
        if (otroActivo is not null) return CortafuegosDeOtro(otroActivo, detalle);

        string organizacion = apagadoPorDirectiva ? " (lo impone una directiva de tu organización)" : "";
        string consejo = apagadoPorDirectiva
            ? "Lo ha decidido quien administra este equipo (tu empresa o centro de estudios): pregúntale antes de cambiarlo."
            : "Enciéndelo en Seguridad de Windows, en «Firewall y protección de red», pulsando en cada tipo de red.";
        // Grave: la red pública, la que se usa ahora o, si no se sabe cuál se usa, la privada (la de casi todas las casas).
        PerfilDeRed? grave = apagados.FirstOrDefault(perfil =>
            perfil.Bit == 4 || (activos is int bits && (bits & perfil.Bit) != 0) || (activos is null && perfil.Bit == 2));
        if (grave is not null)
        {
            string donde = activos is int bits && (bits & grave.Bit) != 0 ? "en la red que usas ahora" : $"en las redes {grave.Redes}";
            return new Veredicto(Semaforo.Rojo,
                $"El cortafuegos está apagado {donde}{organizacion}: otros equipos de la red pueden llegar a tus programas.",
                detalle, consejo);
        }
        return new Veredicto(Semaforo.Amarillo,
            $"El cortafuegos está apagado en las redes {string.Join(" y ", apagados.Select(perfil => perfil.Redes))}, que ahora " +
            $"no usas{organizacion}.", detalle, consejo);
    }

    private static Veredicto CortafuegosDeOtro(ProteccionInstalada producto, List<string> detalle) =>
        new(Semaforo.Verde, $"Te protege el cortafuegos de «{producto.Nombre}».", detalle)
        {
            Enlace = EnlaceProveedores,
            TextoEnlace = TextoProveedores,
        };

    /// <summary>El cortafuegos de Windows también puede aparecer en la lista: no cuenta como «otro».</summary>
    private static bool EsDeWindows(string nombre) =>
        nombre.Contains("Windows", StringComparison.OrdinalIgnoreCase) || nombre.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);

    private static int? PerfilesActivos(Contexto contexto)
    {
        try
        {
            return contexto.Fuentes.LeerPerfilesDeRedActivos();
        }
        catch (Exception e)
        {
            // Sin saber qué red se usa, se miran todas.
            Bitacora.Escribir($"Auditoría de seguridad: no se ha podido saber qué red se usa: {e.GetType().Name}: {e.Message}");
            return null;
        }
    }

    private static string NombrarPerfiles(int bits)
    {
        var nombres = new List<string>();
        if ((bits & 1) != 0) nombres.Add("de dominio");
        if ((bits & 2) != 0) nombres.Add("privada");
        if ((bits & 4) != 0) nombres.Add("pública");
        return nombres.Count > 0 ? string.Join(" y ", nombres) : "ninguna (sin conexión)";
    }

    // ---------- SmartScreen y Smart App Control ----------

    private static Veredicto SmartScreen()
    {
        const string RutaDirectiva = @"SOFTWARE\Policies\Microsoft\Windows\System";
        const string RutaLocal = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer";
        const string QueEs = "SmartScreen avisa antes de abrir programas descargados de Internet que no conoce o que tienen mala fama.";
        if (Dword(RutaDirectiva, "EnableSmartScreen") is int directiva)
        {
            if (directiva == 0)
            {
                return new Veredicto(Semaforo.Amarillo,
                    "SmartScreen está apagado por una directiva de tu organización: Windows no avisa antes de abrir programas desconocidos.",
                    [QueEs, "Lo ha apagado una directiva (la pone quien administra el equipo)."],
                    "Si el equipo es de tu empresa o centro de estudios, lo deciden ellos. Si es tuyo, pregunta a quien lo configuró.");
            }
            bool bloquea = string.Equals(Texto(RutaDirectiva, "ShellSmartScreenLevel")?.Trim(), "Block", StringComparison.OrdinalIgnoreCase);
            return new Veredicto(Semaforo.Verde, bloquea
                    ? "SmartScreen está encendido y no deja saltarse el aviso: los programas peligrosos no se pueden abrir."
                    : "SmartScreen está encendido: Windows avisa antes de abrir programas desconocidos.",
                [QueEs, "Lo impone una directiva de tu organización."]);
        }
        string? local = Texto(RutaLocal, "SmartScreenEnabled");
        if (string.Equals(local?.Trim(), "Off", StringComparison.OrdinalIgnoreCase))
        {
            return new Veredicto(Semaforo.Amarillo, "SmartScreen está apagado: Windows no avisa antes de abrir programas desconocidos.",
                [QueEs], "Enciende «Comprobar aplicaciones y archivos» en Seguridad de Windows, en «Protección basada en la reputación».");
        }
        return new Veredicto(Semaforo.Verde, "SmartScreen está encendido: Windows avisa antes de abrir programas desconocidos.",
            [QueEs, local is null ? "Está como viene en Windows." : "Ajuste de este equipo."]);
    }

    private static Veredicto SmartAppControl(Contexto contexto)
    {
        const string QueEs = "Smart App Control solo deja abrir programas firmados o con buena reputación. Funciona aparte del antivirus.";
        if (contexto.EsServidor)
            return new Veredicto(Semaforo.Info, "Windows Server no tiene Smart App Control.", [QueEs]) { SinEnlace = true };
        int? estado = Dword(@"SYSTEM\CurrentControlSet\Control\CI\Policy", "VerifiedAndReputablePolicyState");
        return estado switch
        {
            1 => new Veredicto(Semaforo.Verde, "Smart App Control está encendido: bloquea los programas desconocidos o sin firma.", [QueEs],
                "Si alguna vez bloquea un programa que sabes que es de fiar, búscalo en la web de su autor en una versión firmada."),
            2 => new Veredicto(Semaforo.Info,
                "Smart App Control está en evaluación: Windows está mirando cómo usas el equipo para decidir si lo enciende.", [QueEs]),
            0 => new Veredicto(Semaforo.Info,
                "Smart App Control está apagado. No se cuenta como fallo: en muchos equipos solo se puede volver a encender " +
                "reinstalando Windows.", [QueEs]),
            _ => new Veredicto(Semaforo.Info, "Smart App Control no está disponible en este equipo.", [QueEs]),
        };
    }

    // ---------- Control de cuentas ----------

    private static Veredicto ControlDeCuentas(Contexto contexto)
    {
        // Si un valor no está, vale lo que trae Windows.
        int lua = Dword(RutaUac, "EnableLUA") ?? 1;
        int consentimiento = Dword(RutaUac, "ConsentPromptBehaviorAdmin") ?? 5;
        int escritorioSeguro = Dword(RutaUac, "PromptOnSecureDesktop") ?? 1;
        int filtrarAdministrador = Dword(RutaUac, "FilterAdministratorToken") ?? 0;
        bool administradorIntegrado = contexto.Fuentes.EsAdministradorIntegrado();
        var detalle = new List<string>
        {
            "El Control de cuentas (UAC) pide permiso antes de que un programa cambie Windows.",
            "Control de cuentas: " + (lua == 0 ? "desactivado." : "activado."),
            "Cuando un programa pide permisos de administrador: " + NivelDeAviso(consentimiento) + ".",
            "Oscurece la pantalla al preguntar: " + (escritorioSeguro != 0 ? "sí." : "no."),
        };
        if (administradorIntegrado) detalle.Add("Estás usando la cuenta Administrador que trae Windows.");
        const string ComoAbrirlo = "Para cambiarlo, escribe «UAC» en el menú Inicio y abre «Cambiar configuración de Control de " +
            "cuentas de usuario».";

        if (lua == 0)
        {
            return new Veredicto(Semaforo.Rojo,
                "El Control de cuentas (UAC) está desactivado: cualquier programa puede cambiar Windows sin pedir permiso.", detalle,
                "Vuelve a activarlo y reinicia el equipo. " + ComoAbrirlo);
        }
        if (consentimiento == 0)
        {
            return new Veredicto(Semaforo.Rojo, "Los programas reciben permisos de administrador sin preguntarte.", detalle,
                "Pon el nivel recomendado (el que trae Windows). " + ComoAbrirlo);
        }
        if (administradorIntegrado && filtrarAdministrador == 0)
        {
            return new Veredicto(Semaforo.Amarillo, "Usas la cuenta Administrador que trae Windows, que no pide permiso para nada.",
                detalle, "Crea una cuenta normal para el día a día y deja esta solo para emergencias.");
        }
        // Con 4 y 5 la pantalla solo se oscurece si PromptOnSecureDesktop vale 1; con 1 y 2 se oscurece siempre.
        if (escritorioSeguro == 0 && consentimiento is 4 or 5)
        {
            return new Veredicto(Semaforo.Amarillo,
                "El aviso del Control de cuentas no oscurece la pantalla: otro programa podría pulsar «Sí» por ti.", detalle,
                "Pon el nivel recomendado (el que trae Windows). " + ComoAbrirlo);
        }
        return new Veredicto(Semaforo.Verde, "El Control de cuentas (UAC) te pide permiso antes de que un programa cambie Windows.",
            detalle);
    }

    private static string NivelDeAviso(int consentimiento) => consentimiento switch
    {
        0 => "no pregunta nada",
        1 => "pide la contraseña, con la pantalla oscurecida",
        2 => "pregunta siempre, con la pantalla oscurecida",
        3 => "pide la contraseña",
        4 => "pregunta siempre",
        5 => "pregunta si el programa no es de Windows (lo recomendado)",
        _ => "valor " + consentimiento.ToString(CultureInfo.InvariantCulture),
    };

    private static Veredicto ProteccionDeAdministrador(Contexto contexto)
    {
        const string QueEs = "Con la protección de administrador, Windows da los permisos de administrador solo para ese momento, " +
            "desde una cuenta aparte, y te pide confirmarlo con Windows Hello (PIN, huella o cara).";
        if (contexto.EsServidor)
            return new Veredicto(Semaforo.Info, "Windows Server no tiene la protección de administrador.", [QueEs]) { SinEnlace = true };
        return Dword(RutaUac, "TypeOfAdminApprovalMode") == 2
            ? new Veredicto(Semaforo.Verde, "La protección de administrador está activada.", [QueEs])
            : new Veredicto(Semaforo.Info, "La protección de administrador está desactivada, como viene en Windows.", [QueEs],
                "Es opcional. Si la activas, algún programa antiguo podría dar problemas al pedir permisos.");
    }

    // ---------- Textos que usan varios puntos ----------

    private static string Dias(int dias) => dias == 1 ? "1 día" : $"{dias} días";

    private static string Fecha(DateTime fecha) => fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
