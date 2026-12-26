using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// El núcleo y las credenciales: protección LSA, Credential Guard, lista de controladores vulnerables, protección DMA,
/// NTLMv1 y el tipo de disco y de arranque. Solo lee.
/// </summary>
internal static partial class Auditoria
{
    private const string TituloDma = "Protección DMA del kernel";
    private const string RutaLsa = @"SYSTEM\CurrentControlSet\Control\Lsa";

    /// <summary>Lo que se recuerda siempre antes de entrar en la configuración UEFI (la «BIOS»).</summary>
    private const string AntesDeLaBios = "Antes de cambiar nada en la configuración UEFI (la «BIOS»), guarda la clave de " +
        "recuperación de BitLocker fuera del equipo (https://aka.ms/myrecoverykey si usas una cuenta Microsoft): algunos " +
        "cambios hacen que Windows la pida al arrancar.";

    // ---------- Protección LSA ----------

    private static Veredicto ProteccionLsa(Contexto contexto)
    {
        // 1 = activada con bloqueo UEFI; 2 = activada sin bloqueo (lo que pone Seguridad de Windows). 0 o nada = apagada.
        int? valor = Dword(RutaLsa, "RunAsPPL");
        int? alArrancar = Dword(RutaLsa, "RunAsPPLBoot");
        int? pedida = valor is 1 or 2 ? valor : alArrancar is 1 or 2 ? alArrancar : valor;
        var detalle = new List<string>
        {
            "La protección LSA hace que el proceso que guarda las contraseñas de la sesión (LSASS) solo lo puedan tocar " +
            "programas firmados por Microsoft: así es más difícil robarlas.",
        };
        // Lo que confirma que funciona: el evento 12 de Wininit en el registro System, desde que se encendió el equipo.
        bool? enMarcha = LsaProtegidaDesdeElArranque(contexto, out string motivo);
        if (enMarcha == true) detalle.Add("Windows confirma que LSASS arrancó protegido en este inicio (evento 12 de Wininit).");
        else if (enMarcha is null && motivo.Length > 0) detalle.Add("No se ha podido mirar si arrancó protegido: " + motivo);

        if (pedida is 1 or 2)
        {
            detalle.Add(pedida == 1
                ? "Está puesta con bloqueo UEFI: para quitarla hay que hacerlo también en el firmware."
                : "Está puesta sin bloqueo UEFI (como la deja Seguridad de Windows).");
            return enMarcha == false
                ? new Veredicto(Semaforo.Amarillo, "La protección LSA está pedida, pero todavía no funciona.", detalle,
                    "Reinicia el equipo. Si sigue igual, Seguridad de Windows dirá qué la bloquea.")
                : new Veredicto(Semaforo.Verde, "La protección LSA está activada.", detalle);
        }
        if (enMarcha == true)
            return new Veredicto(Semaforo.Verde, "La protección LSA está en marcha (la ha puesto Windows por su cuenta).", detalle);
        const string Consejo = "Actívala en " + TextoNucleo + " > «Protección de la autoridad de seguridad local» (pide reiniciar). " +
            "Algún programa antiguo que se mete en el inicio de sesión puede dejar de funcionar: si pasa, vuelve a apagarla.";
        return new Veredicto(Semaforo.Amarillo, valor == 0
            ? "La protección LSA está apagada a propósito."
            : "La protección LSA está apagada.", detalle, Consejo);
    }

    /// <returns>true si hay evento 12 de Wininit desde el arranque, false si no lo hay, null si no se ha podido mirar.</returns>
    private static bool? LsaProtegidaDesdeElArranque(Contexto contexto, out string motivo)
    {
        TimeSpan encendido = TimeSpan.FromMilliseconds(Environment.TickCount64) + TimeSpan.FromMinutes(10);
        LecturaEventos lectura = EventosSinFallar(contexto, "System", [12], encendido, "Microsoft-Windows-Wininit");
        motivo = lectura.Motivo;
        return lectura.Eventos is null ? null : lectura.Eventos.Count > 0;
    }

    // ---------- Credential Guard ----------

    private static Veredicto CredentialGuard(Contexto contexto)
    {
        List<string> detalle =
        [
            "Credential Guard guarda las credenciales de la sesión en una zona aislada por el procesador, donde ni un programa " +
            "con permisos de administrador puede leerlas.",
        ];
        DatosDeviceGuard? guard = contexto.DeviceGuard;
        if (guard is null) return new Veredicto(Semaforo.SinDatos, "No se ha podido saber si Credential Guard funciona.", detalle);
        if (guard.EnMarcha.Contains(1u)) return new Veredicto(Semaforo.Verde, "Credential Guard está en marcha.", detalle);
        if (!TieneCredentialGuard(contexto.Windows))
        {
            return new Veredicto(Semaforo.Info, "Credential Guard solo existe en Windows Enterprise y Education: en esta " +
                "edición no se puede activar (no es un fallo).", detalle);
        }
        if (guard.Configurados.Contains(1u))
        {
            return new Veredicto(Semaforo.Amarillo, "Credential Guard está pedido, pero no funciona.", detalle,
                "Reinicia el equipo. Si sigue igual, puede que falte la virtualización en la configuración UEFI o que la bloquee " +
                "otro programa de virtualización.");
        }
        return new Veredicto(Semaforo.Amarillo, "Credential Guard está apagado.", detalle,
            "Quien administra el equipo puede activarlo con una directiva («Activar la seguridad basada en virtualización»).");
    }

    private static bool TieneCredentialGuard(DatosWindows windows) =>
        windows.EsServidor
        || windows.EdicionId.Contains("Enterprise", StringComparison.OrdinalIgnoreCase)
        || windows.EdicionId.Contains("Education", StringComparison.OrdinalIgnoreCase);

    // ---------- Lista de bloqueo de controladores vulnerables ----------

    private static Veredicto ControladoresVulnerables(Contexto contexto)
    {
        int? valor = Dword(@"SYSTEM\CurrentControlSet\Control\CI\Config", "VulnerableDriverBlocklistEnable");
        bool integridad = IntegridadEnMarcha(contexto) == true;
        bool sac = Dword(@"SYSTEM\CurrentControlSet\Control\CI\Policy", "VerifiedAndReputablePolicyState") == 1;
        var detalle = new List<string>
        {
            "Microsoft mantiene una lista de controladores (drivers) con fallos conocidos que el malware usa para meterse en " +
            "el núcleo de Windows. Con la lista encendida, Windows no los carga.",
        };
        if (integridad) detalle.Add("Con la integridad de memoria en marcha, la lista se aplica siempre.");
        else if (sac) detalle.Add("Con Smart App Control encendido, la lista se aplica siempre.");
        if (valor == 1 || integridad || sac)
            return new Veredicto(Semaforo.Verde, "La lista de bloqueo de controladores vulnerables está en marcha.", detalle);
        // Desde Windows 11 22H2 (compilación 22621) viene encendida aunque no haya valor en el Registro.
        bool porDefecto = valor is null && contexto.Windows.Compilacion >= 22621;
        if (porDefecto)
            return new Veredicto(Semaforo.Verde, "La lista de bloqueo de controladores vulnerables está encendida (como viene).", detalle);
        return new Veredicto(Semaforo.Amarillo, valor == 0
            ? "La lista de bloqueo de controladores vulnerables está apagada."
            : "La lista de bloqueo de controladores vulnerables no viene encendida en esta versión de Windows.", detalle,
            "Enciéndela en " + TextoNucleo + " > «Lista de bloqueo de controladores vulnerables de Microsoft».");
    }

    /// <summary>La integridad de memoria funcionando ahora; null si no se sabe. Nunca lanza.</summary>
    private static bool? IntegridadEnMarcha(Contexto contexto)
    {
        try
        {
            return contexto.Aislamiento.IntegridadEnMarcha;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ---------- Protección DMA del kernel ----------

    private static Veredicto ProteccionDma(Contexto contexto)
    {
        bool portatil = contexto.Perfil.EsPortatil;
        var detalle = new List<string>
        {
            "La protección DMA del kernel impide que un aparato conectado a un puerto Thunderbolt, USB4 o PCIe lea la memoria " +
            "del equipo por su cuenta (por ejemplo, con el equipo bloqueado).",
        };
        const string Consejo = "Se activa en la configuración UEFI, con nombres como «Kernel DMA Protection», «IOMMU», «VT-d», " +
            "«AMD-Vi» o «Pre-boot DMA protection». Si tu equipo no tiene puertos Thunderbolt ni USB4, importa poco. " + AntesDeLaBios;
        return contexto.Dma switch
        {
            true => new Veredicto(Semaforo.Verde, "La protección DMA del kernel está activada.", detalle),
            false when portatil => new Veredicto(Semaforo.Amarillo, "La protección DMA del kernel está apagada. En un portátil " +
                "importa más: alguien con acceso a él unos minutos podría conectar un aparato y leer la memoria.", detalle, Consejo),
            false => new Veredicto(Semaforo.Info, "La protección DMA del kernel está apagada o el equipo no la tiene.", detalle,
                Consejo),
            null => new Veredicto(Semaforo.SinDatos, "No se ha podido saber si la protección DMA del kernel está activada.",
                [.. detalle, "Se ve también en «Información del sistema» (msinfo32), en «Protección de DMA de kernel»."]),
        };
    }

    // ---------- NTLMv1 ----------

    private static Veredicto Ntlm()
    {
        int? nivel = Dword(RutaLsa, "LmCompatibilityLevel");
        int? bloqueo = Dword(RutaLsa + @"\MSV1_0", "BlockNtlmv1SSO");
        var detalle = new List<string>
        {
            "NTLMv1 y LM son formas antiguas de comprobar la contraseña en una red. Lo que envían se puede descifrar en poco " +
            "tiempo, así que Windows ya no las usa salvo que alguien lo cambie.",
            "Nivel de autenticación LAN Manager: " + nivel switch
            {
                null => "el de Windows (solo NTLMv2).",
                0 or 1 => $"{nivel} (envía LM y NTLM, los más débiles).",
                2 => "2 (envía NTLMv1).",
                3 or 4 or 5 => $"{nivel} (solo NTLMv2).",
                _ => $"{nivel} (valor desconocido).",
            },
        };
        if (bloqueo is int numero)
        {
            detalle.Add("BlockNtlmv1SSO: " + numero switch
            {
                0 => "0 (solo avisa en el registro de eventos de los inicios de sesión con credenciales NTLMv1).",
                1 => "1 (los bloquea).",
                _ => $"{numero} (valor desconocido).",
            });
        }
        if (nivel is >= 0 and <= 2)
        {
            return new Veredicto(Semaforo.Rojo, "Este equipo está configurado para usar NTLMv1 o LM: quien espíe la red puede " +
                "sacar la contraseña.", detalle, "Salvo que lo necesites para un aparato muy antiguo, sube el nivel a 5 en " +
                "«Seguridad de red: nivel de autenticación de LAN Manager» (directivas de seguridad local, en Windows Pro) o " +
                "borra el valor LmCompatibilityLevel en HKLM\\" + RutaLsa + ".");
        }
        if (bloqueo == 0)
        {
            return new Veredicto(Semaforo.Amarillo, "Windows solo avisa, sin bloquear, cuando se inicia sesión con credenciales " +
                "NTLMv1 (BlockNtlmv1SSO = 0).", detalle, "Si no lo necesitas para algo antiguo, quien administra el equipo puede " +
                "ponerlo a 1 para bloquearlos.");
        }
        return new Veredicto(Semaforo.Verde, "Este equipo no usa NTLMv1 ni LM.", detalle);
    }

    // ---------- Disco del sistema: GPT y UEFI ----------

    private static Veredicto DiscoDelSistema(Contexto contexto)
    {
        EstiloDeParticion estilo = contexto.EstiloDelDisco;
        int firmware = contexto.Firmware;
        var detalle = new List<string>
        {
            "El arranque seguro necesita que el equipo arranque en UEFI y que el disco de Windows use particiones GPT (el formato " +
            "moderno). Con el modo antiguo (BIOS) el disco usa MBR.",
            "Disco de Windows: " + estilo switch
            {
                EstiloDeParticion.Gpt => "GPT.",
                EstiloDeParticion.Mbr => "MBR (el formato antiguo).",
                EstiloDeParticion.Raw => "sin formato de particiones reconocido.",
                _ => "no se sabe.",
            },
            "Arranque: " + firmware switch
            {
                NativoSeguridad.FirmwareTypeUefi => "UEFI.",
                NativoSeguridad.FirmwareTypeBios => "BIOS antigua (modo heredado o CSM).",
                _ => "no se sabe.",
            },
        };
        bool uefi = firmware == NativoSeguridad.FirmwareTypeUefi;
        bool bios = firmware == NativoSeguridad.FirmwareTypeBios;
        if (uefi && estilo == EstiloDeParticion.Gpt)
            return new Veredicto(Semaforo.Verde, "El disco usa GPT y el equipo arranca en UEFI: puede usar el arranque seguro.", detalle);
        if (bios && estilo == EstiloDeParticion.Mbr)
        {
            return new Veredicto(Semaforo.Amarillo, "El equipo arranca en el modo antiguo (BIOS) con un disco MBR: así no puede " +
                "usar el arranque seguro.", detalle, "Primero hay que convertir el disco a GPT con la herramienta MBR2GPT de " +
                "Windows y después cambiar la configuración UEFI a «UEFI» (sin CSM). Si se cambia la configuración sin convertir " +
                "antes el disco, Windows no arranca. Es una tarea avanzada: haz antes una copia de tus archivos. " + AntesDeLaBios);
        }
        if (firmware == NativoSeguridad.FirmwareTypeUnknown && estilo == EstiloDeParticion.Desconocido)
            return new Veredicto(Semaforo.SinDatos, "No se ha podido saber cómo arranca el equipo ni qué formato usa el disco.", detalle);
        if (estilo == EstiloDeParticion.Gpt && !bios)
            return new Veredicto(Semaforo.Verde, "El disco de Windows usa GPT.", detalle);
        return new Veredicto(Semaforo.Info, "La combinación de arranque y disco es poco habitual: revísala antes de activar el " +
            "arranque seguro.", detalle, AntesDeLaBios);
    }
}
