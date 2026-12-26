namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Solo con el uso «Gaming»: lo que piden los antitrampas de los juegos competitivos más conocidos, comparado con lo que
/// tiene el equipo. Es informativo y solo lee: no cambia nada de la configuración UEFI ni de Windows.
/// </summary>
internal static partial class Auditoria
{
    private const string TituloAntitrampas = "Requisitos de los antitrampas";

    private static Veredicto RequisitosDeLosAntitrampas(Contexto contexto)
    {
        // Cada dato por separado: si uno no se puede leer, los demás se enseñan igual.
        bool? tpm = Leer(() => contexto.Tpm.Chip switch
        {
            ChipTpm.Version20 => true,
            ChipTpm.NoSeSabe => (bool?)null,
            _ => false,
        });
        int firmware = Leer(() => (int?)contexto.Firmware) ?? NativoSeguridad.FirmwareTypeUnknown;
        bool? arranqueSeguro = Dword(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") switch
        {
            1 => true,
            0 => false,
            _ => firmware == NativoSeguridad.FirmwareTypeBios ? false : null,
        };
        EstiloDeParticion estilo = Leer(() => (EstiloDeParticion?)contexto.EstiloDelDisco) ?? EstiloDeParticion.Desconocido;
        bool? uefiYGpt = firmware == NativoSeguridad.FirmwareTypeUnknown && estilo == EstiloDeParticion.Desconocido
            ? null
            : firmware == NativoSeguridad.FirmwareTypeUefi && estilo == EstiloDeParticion.Gpt;
        bool? iommu = Leer(() => contexto.Dma);
        bool? integridad = IntegridadEnMarcha(contexto);

        string Estado(bool? cumple, bool imprescindible) => cumple switch
        {
            true => InformeSeguridad.Etiqueta(Semaforo.Verde),
            false => InformeSeguridad.Etiqueta(imprescindible ? Semaforo.Amarillo : Semaforo.Info),
            null => InformeSeguridad.Etiqueta(Semaforo.SinDatos),
        };
        string SiNo(bool? cumple, string si, string no) => cumple switch
        {
            true => si,
            false => no,
            null => "no se ha podido saber",
        };
        var detalle = new List<string>
        {
            "Los antitrampas de los juegos competitivos comprueban que Windows arranca sin trucos. Esto es lo que tiene tu equipo:",
            $"{Estado(tpm, true)}: chip TPM 2.0 — {SiNo(tpm, "lo tiene", "no lo tiene o está apagado")}.",
            $"{Estado(arranqueSeguro, true)}: arranque seguro — {SiNo(arranqueSeguro, "activado", "desactivado")}.",
            $"{Estado(uefiYGpt, true)}: arranque UEFI con disco GPT (hace falta para el arranque seguro) — " +
            $"{SiNo(uefiYGpt, "sí", "no")}.",
            $"{Estado(iommu, false)}: IOMMU y protección DMA (VT-d o AMD-Vi) — {SiNo(iommu, "activada", "apagada o no disponible")}.",
            $"{Estado(integridad, false)}: integridad de memoria (VBS/HVCI) — {SiNo(integridad, "activada", "desactivada")}.",
            "Lo que pide cada uno, según sus páginas oficiales (diciembre de 2026; pueden cambiar):",
            "Valorant y League of Legends (Riot Vanguard): TPM 2.0 y arranque seguro en Windows 11; en algunos equipos, también " +
            "la integridad de memoria o la IOMMU.",
            "Counter-Strike 2 en FACEIT: TPM 2.0 y arranque seguro en Windows 11 (obligatorio desde el 14/10/2026).",
            "Battlefield 6 (EA Javelin): arranque seguro.",
            "Call of Duty (Ricochet): TPM 2.0 y arranque seguro.",
            "Fortnite, para torneos y partidas competitivas: TPM 2.0, arranque seguro e IOMMU (desde el 19/02/2026).",
        };
        var faltan = new List<string>();
        if (tpm == false) faltan.Add("el chip TPM 2.0");
        if (arranqueSeguro == false) faltan.Add("el arranque seguro");
        string resumen = faltan.Count == 0
            ? tpm == true && arranqueSeguro == true
                ? "Tu equipo tiene lo que piden casi todos los antitrampas (TPM 2.0 y arranque seguro)."
                : "No se ha podido comprobar todo lo que piden los antitrampas."
            : $"A tu equipo le falta {string.Join(" y ", faltan)}: algunos juegos competitivos no arrancarán.";
        string consejo = (uefiYGpt == false
                ? "Para activar el arranque seguro, primero el disco tiene que ser GPT y el equipo arrancar en UEFI (mira el " +
                  "punto «Disco del sistema»). "
                : "")
            + "El TPM, el arranque seguro y la IOMMU se activan en la configuración UEFI del equipo. " + AntesDeLaBios + " "
            + AvisoParaJugar;
        return new Veredicto(Semaforo.Info, resumen, detalle, consejo) { EsLista = true };
    }

    /// <summary>Lee un dato del contexto; si falla, null (cada dato de la tabla se enseña por separado).</summary>
    private static T? Leer<T>(Func<T?> leer) where T : struct
    {
        try
        {
            return leer();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
