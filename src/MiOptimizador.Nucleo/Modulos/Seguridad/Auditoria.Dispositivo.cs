using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Reglas del arranque y el disco: integridad de memoria, arranque seguro, chip TPM y cifrado.</summary>
internal static partial class Auditoria
{
    private const string EnlaceNucleo = "windowsdefender://coreisolation";
    private const string TextoNucleo = "Seguridad de Windows > Seguridad del dispositivo > Detalles de aislamiento del núcleo";
    private const string EnlaceDispositivo = "windowsdefender://devicesecurity";
    private const string TextoDispositivo = "Seguridad de Windows > Seguridad del dispositivo";
    private const string EnlaceTpm = "windowsdefender://securityprocessor";
    private const string TextoTpm = TextoDispositivo + " > Detalles del procesador de seguridad";
    private const string EnlaceCifrado = "ms-settings:deviceencryption";
    private const string TextoCifrado = "Configuración > Privacidad y seguridad > Cifrado de dispositivo";

    private const string NombresDelTpm = "suele aparecer como TPM, fTPM o «Security Device»";

    private static Veredicto IntegridadDeMemoria(Contexto contexto)
    {
        AislamientoDelNucleo nucleo = contexto.Aislamiento;
        int? pedida = Dword(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
        var detalle = new List<string>
        {
            "La integridad de memoria impide que un controlador (driver) malicioso o con fallos se meta en el corazón de Windows.",
            "Seguridad basada en virtualización (VBS): " + nucleo.Vbs switch
            {
                2 => "en marcha.",
                1 => "activada, pero sin arrancar.",
                0 => "desactivada.",
                _ => "no se sabe.",
            },
        };
        return nucleo.IntegridadEnMarcha switch
        {
            true => new Veredicto(Semaforo.Verde, "La integridad de memoria está activada.", detalle),
            false when pedida == 1 => new Veredicto(Semaforo.Amarillo,
                "La integridad de memoria está pedida, pero todavía no funciona.", detalle,
                "Reinicia el equipo. Si sigue igual, Seguridad de Windows te dirá qué controlador la bloquea (en «Aislamiento del núcleo»)."),
            false => new Veredicto(Semaforo.Amarillo, "La integridad de memoria está desactivada.", detalle,
                "Puedes activarla en «Aislamiento del núcleo» (pide reiniciar). Hay quien la deja apagada para ganar algo de " +
                "rendimiento en juegos: es tu decisión."),
            null => new Veredicto(Semaforo.SinDatos, "No se ha podido saber si la integridad de memoria está activada.", detalle),
        };
    }

    private static Veredicto ArranqueSeguro(Contexto contexto)
    {
        int firmware = contexto.Firmware;
        int? activado = Dword(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
        var detalle = new List<string>
        {
            "El arranque seguro impide que un programa malicioso se cargue antes que Windows al encender el equipo.",
            "Tipo de arranque: " + firmware switch
            {
                NativoSeguridad.FirmwareTypeUefi => "UEFI (el moderno).",
                NativoSeguridad.FirmwareTypeBios => "BIOS antigua (modo heredado).",
                _ => "no se sabe.",
            },
        };
        if (firmware == NativoSeguridad.FirmwareTypeBios)
        {
            return new Veredicto(Semaforo.Amarillo, "Tu equipo arranca en el modo antiguo (BIOS), así que no puede usar el arranque seguro.",
                detalle, "Pasar a UEFI es una tarea avanzada: hay que convertir el disco con la herramienta MBR2GPT de Windows. " +
                "Hazlo solo con ayuda y con una copia de tus archivos.");
        }
        switch (activado)
        {
            case 1:
                // Los certificados del arranque seguro de 2011 caducan en 2026: Windows Update los cambia por los de 2023.
                string? certificados = Texto(@"SYSTEM\CurrentControlSet\Control\SecureBoot\Servicing", "UEFICA2023Status")?.Trim();
                if (certificados == "Updated") detalle.Add("Los certificados del arranque seguro ya están renovados (los de 2023).");
                else if (certificados == "InProgress")
                    detalle.Add("Windows está renovando los certificados del arranque seguro: terminará en los próximos reinicios.");
                else if (certificados == "NotStarted")
                    detalle.Add("Windows todavía no ha renovado los certificados del arranque seguro (los de 2011 caducan en 2026). " +
                        "Lo hace solo, con Windows Update.");
                return new Veredicto(Semaforo.Verde, "El arranque seguro está activado.", detalle);
            case 0:
                return new Veredicto(Semaforo.Amarillo, "El arranque seguro está desactivado.", detalle,
                    "Se activa en la configuración UEFI del equipo (la que se abre al encenderlo pulsando una tecla, como Supr o F2). " +
                    "Si usas otros sistemas operativos o tarjetas gráficas muy antiguas, infórmate antes.");
            default:
                return new Veredicto(Semaforo.SinDatos, "No se ha podido saber si el arranque seguro está activado.", detalle);
        }
    }

    private static Veredicto ChipDeSeguridad(Contexto contexto)
    {
        LecturaTpm tpm = contexto.Tpm;
        const string QueEs = "El chip de seguridad (TPM) guarda las claves del cifrado del disco y de Windows Hello. " +
            "Windows 11 pide la versión 2.0.";
        string motivo = tpm.Codigo switch
        {
            NativoSeguridad.TBS_E_SERVICE_NOT_RUNNING or NativoSeguridad.TBS_E_SERVICE_DISABLED =>
                "El servicio de Windows que habla con el chip está parado o desactivado.",
            _ => $"Windows ha respondido con el código 0x{tpm.Codigo:X8}.",
        };
        return tpm.Chip switch
        {
            ChipTpm.Version20 => new Veredicto(Semaforo.Verde, "Tienes un chip de seguridad TPM 2.0.", [QueEs]),
            ChipTpm.Version12 => new Veredicto(Semaforo.Amarillo, "Tu chip de seguridad es TPM 1.2, una versión antigua.", [QueEs],
                $"Mira en la configuración UEFI del equipo si puede usar el TPM 2.0 del procesador ({NombresDelTpm})."),
            ChipTpm.NoHay when contexto.EsServidor => new Veredicto(Semaforo.Info,
                "Este servidor no tiene chip de seguridad (TPM), o está desactivado.", [QueEs]),
            ChipTpm.NoHay => new Veredicto(Semaforo.Amarillo, "No se ha encontrado el chip de seguridad (TPM), o está desactivado.",
                [QueEs], $"Actívalo en la configuración UEFI del equipo ({NombresDelTpm})."),
            _ => new Veredicto(Semaforo.SinDatos, "No se ha podido comprobar el chip de seguridad.", [QueEs, motivo]),
        };
    }

    private static Veredicto CifradoDelDisco(Contexto contexto)
    {
        string unidad = Rutas.DiscoWindows + @":\";
        CifradoBitLocker cifrado = contexto.Fuentes.LeerCifrado(unidad);
        var detalle = new List<string>
        {
            "Cifrar el disco (BitLocker) hace que, si te roban el equipo o el disco, no puedan leer tus archivos.",
            $"Disco de Windows: {unidad}",
        };
        const string Clave = "Asegúrate de tener la «clave de recuperación» guardada fuera de este equipo: si algún día Windows " +
            "te la pide y no la tienes, perderás tus archivos. Si usas una cuenta Microsoft, está en https://aka.ms/myrecoverykey; " +
            "si no, imprímela o guárdala en otro dispositivo.";
        return cifrado switch
        {
            CifradoBitLocker.Activado => new Veredicto(Semaforo.Verde, "El disco de Windows está cifrado.", detalle, Clave),
            CifradoBitLocker.Desactivado when contexto.Perfil.EsPortatil => new Veredicto(Semaforo.Rojo,
                "El disco de este portátil no está cifrado: si lo pierdes o te lo roban, pueden leer todos tus archivos.", detalle,
                "Es lo más importante en un portátil. Activa el cifrado en Configuración (en Windows Pro también desde «Administrar " +
                "BitLocker» en el Panel de control). Antes, piensa dónde guardarás la «clave de recuperación»: fuera de este equipo."),
            CifradoBitLocker.Desactivado => new Veredicto(Semaforo.Amarillo,
                "El disco de Windows no está cifrado: si te roban el equipo, pueden leer tus archivos.", detalle,
                "Si tu equipo lo permite, activa el cifrado en Configuración (en Windows Pro también desde «Administrar BitLocker» " +
                "en el Panel de control). Antes, piensa dónde guardarás la «clave de recuperación»: fuera de este equipo."),
            CifradoBitLocker.Suspendido => new Veredicto(Semaforo.Amarillo,
                "El cifrado del disco está en pausa: ahora mismo no protege tus archivos.", detalle,
                "Reanuda la protección de BitLocker. Windows la pausa a veces para actualizar y la reanuda al reiniciar. " + Clave),
            CifradoBitLocker.EsperandoActivacion => new Veredicto(Semaforo.Amarillo,
                "El disco está preparado para cifrarse, pero falta terminar de activarlo.", detalle,
                "Inicia sesión con una cuenta Microsoft para terminar, o actívalo en Configuración > Privacidad y seguridad > " +
                "Cifrado de dispositivo."),
            CifradoBitLocker.Cifrando => new Veredicto(Semaforo.Info, "El disco se está cifrando ahora mismo.", detalle, Clave),
            CifradoBitLocker.Descifrando => new Veredicto(Semaforo.Info, "El disco se está descifrando ahora mismo.", detalle),
            CifradoBitLocker.NoCifrable => new Veredicto(Semaforo.Info, "Este disco no se puede cifrar con BitLocker.", detalle),
            _ => new Veredicto(Semaforo.SinDatos, "No se ha podido saber si el disco está cifrado.", detalle),
        };
    }
}
