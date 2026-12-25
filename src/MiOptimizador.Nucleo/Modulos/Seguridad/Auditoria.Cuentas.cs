using System.Globalization;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>
/// Las cuentas del equipo: quién es administrador, la cuenta de invitado y el inicio de sesión automático. Los grupos
/// y las cuentas se buscan por su número (SID y RID), que no cambia con el idioma. Solo lee: de la contraseña que pueda
/// haber guardada solo se mira si existe, nunca qué dice.
/// </summary>
internal static partial class Auditoria
{
    private const string EnlaceOtrosUsuarios = "ms-settings:otherusers";
    private const string TextoOtrosUsuarios = "Configuración > Cuentas > Otros usuarios";
    private const string EnlaceInicioDeSesion = "ms-settings:signinoptions";
    private const string TextoInicioDeSesion = "Configuración > Cuentas > Opciones de inicio de sesión";
    private const string RutaWinlogon = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";

    private const uint RidAdministrador = 500;
    private const uint RidInvitado = 501;

    /// <summary>Las marcas con las que se cambian los nombres en un informe para compartir.</summary>
    internal const string MarcaOtraCuenta = InformeSeguridad.MarcaOtraCuenta;
    internal const string MarcaDominio = "[DOMINIO]";

    /// <summary>Grupos que nunca deberían ser administradores: cualquiera que use el equipo lo sería.</summary>
    private static readonly Dictionary<string, string> GruposDeTodos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["S-1-1-0"] = "Todos",
        ["S-1-5-7"] = "Anónimo",
        ["S-1-5-4"] = "Interactivo",
        ["S-1-5-11"] = "Usuarios autenticados",
        ["S-1-5-32-545"] = "Usuarios",
        ["S-1-5-32-546"] = "Invitados",
    };

    /// <summary>Partes de un nombre «DOMINIO\cuenta» que son de Windows y no dicen nada de nadie.</summary>
    private static readonly HashSet<string> DominiosDeWindows = new(StringComparer.OrdinalIgnoreCase)
    {
        "BUILTIN", "NT AUTHORITY", "NT SERVICE", "AzureAD", "MicrosoftAccount", "Window Manager", "Font Driver Host",
        "NT VIRTUAL MACHINE", "IIS APPPOOL",
    };

    private static Veredicto AdministradoresDelEquipo(Contexto contexto)
    {
        IReadOnlyList<MiembroDeGrupo>? miembros = contexto.Fuentes.LeerAdministradores();
        if (miembros is null)
            return new Veredicto(Semaforo.SinDatos, "No se ha podido leer quién es administrador.", ["Windows no ha dejado leerlo."]);
        IReadOnlyList<CuentaLocal>? cuentas = CuentasSinFallar(contexto);
        string? mia = SidDeLaPersona();
        string equipo = NombreDelEquipo();

        var detalle = new List<string>
        {
            "Un administrador puede instalar programas y cambiar cualquier cosa de Windows. Cuantas menos cuentas lo sean, mejor.",
        };
        var estados = new List<Semaforo>();
        int personas = 0;
        foreach (MiembroDeGrupo miembro in miembros)
        {
            AnotarPrivados(contexto, miembro.Nombre, miembro.Sid, mia, equipo);
            if (GruposDeTodos.TryGetValue(miembro.Sid, out string? grupo))
            {
                estados.Add(Semaforo.Rojo);
                detalle.Add(Linea(Semaforo.Rojo, $"El grupo «{grupo}» ({miembro.Nombre}) es administrador: cualquiera que use el " +
                    "equipo puede cambiarlo todo."));
                continue;
            }
            uint? rid = EsDeEsteEquipo(miembro.Nombre, equipo) ? Rid(miembro.Sid) : null;
            if (rid == RidInvitado)
            {
                estados.Add(Semaforo.Rojo);
                detalle.Add(Linea(Semaforo.Rojo, $"La cuenta de invitado ({miembro.Nombre}) es administradora."));
                continue;
            }
            if (rid == RidAdministrador)
            {
                bool activa = cuentas?.FirstOrDefault(cuenta => cuenta.Rid == RidAdministrador) is { Desactivada: false };
                if (activa)
                {
                    estados.Add(Semaforo.Amarillo);
                    detalle.Add(Linea(Semaforo.Amarillo, $"La cuenta «{miembro.Nombre}» que trae Windows está activada: con ella " +
                        "nada pide confirmación (UAC)."));
                }
                else
                {
                    detalle.Add(Linea(Semaforo.Info, $"{miembro.Nombre}: la cuenta que trae Windows, desactivada (como viene)."));
                }
                continue;
            }
            if (miembro.Tipo == 6)
            {
                detalle.Add(Linea(Semaforo.Info, "Una cuenta que ya se borró (solo queda su número). Se puede quitar del grupo."));
                continue;
            }
            bool esMia = mia is not null && miembro.Sid.Equals(mia, StringComparison.OrdinalIgnoreCase);
            if (miembro.Tipo == 1) personas++;
            detalle.Add(Linea(Semaforo.Info, miembro.Nombre + (esMia ? " (tu cuenta)" : "") + (miembro.Tipo switch
            {
                2 or 4 or 5 => " (un grupo: todos sus miembros son administradores)",
                _ => "",
            })));
        }
        Semaforo estado = Peor(estados.DefaultIfEmpty(Semaforo.Info));
        string resumen = estado switch
        {
            Semaforo.Rojo => "Hay grupos o cuentas que no deberían ser administradores.",
            Semaforo.Amarillo => "La cuenta Administrador que trae Windows está activada.",
            _ => $"{Cuantos(personas, "cuenta es administradora", "cuentas son administradoras")} de este equipo.",
        };
        string? consejo = estado switch
        {
            Semaforo.Rojo => "Quita esos grupos de «Administradores» (Administración de equipos › Usuarios y grupos locales, en " +
                "Windows Pro) o pide ayuda a quien administre el equipo.",
            Semaforo.Amarillo => "Si no la usas, desactívala: abre «Terminal (administrador)» y escribe: net user \"" +
                (cuentas?.FirstOrDefault(cuenta => cuenta.Rid == RidAdministrador)?.Nombre ?? "Administrador") + "\" /active:no",
            _ when personas > 1 => "Para el día a día, mejor una cuenta estándar, y la de administrador solo para instalar: " +
                "así un programa malicioso no puede cambiar Windows sin pedirte permiso.",
            _ => null,
        };
        return new Veredicto(estado, resumen, detalle, consejo) { EsLista = true };
    }

    private static Veredicto CuentaDeInvitado(Contexto contexto)
    {
        IReadOnlyList<CuentaLocal>? cuentas = contexto.Cuentas;
        if (cuentas is null)
            return new Veredicto(Semaforo.SinDatos, "No se han podido leer las cuentas del equipo.", ["Windows no ha dejado leerlas."]);
        List<string> detalle = ["La cuenta de invitado deja entrar en el equipo sin contraseña. Windows la trae desactivada."];
        CuentaLocal? invitado = cuentas.FirstOrDefault(cuenta => cuenta.Rid == RidInvitado);
        if (invitado is null) return new Veredicto(Semaforo.Verde, "Este equipo no tiene cuenta de invitado.", detalle);
        if (invitado.Desactivada)
            return new Veredicto(Semaforo.Verde, $"La cuenta de invitado («{invitado.Nombre}») está desactivada, como viene.", detalle);
        return new Veredicto(Semaforo.Rojo, $"La cuenta de invitado («{invitado.Nombre}») está activada: cualquiera puede entrar " +
            "sin contraseña.", detalle, $"Desactívala: abre «Terminal (administrador)» y escribe: net user \"{invitado.Nombre}\" " +
            "/active:no");
    }

    private static Veredicto InicioDeSesionAutomatico(Contexto contexto)
    {
        object? automatico = Valor(false, RutaWinlogon, "AutoAdminLogon");
        bool activo = automatico switch
        {
            string texto => texto.Trim() == "1",
            int numero => numero == 1,
            _ => false,
        };
        // Solo se mira si existe el valor DefaultPassword: lo que guarda (una contraseña) no se lee nunca.
        bool hayContrasena = Plataforma.Registro.Nombres(false, RutaWinlogon)
            .Contains("DefaultPassword", StringComparer.OrdinalIgnoreCase);
        List<string> detalle =
        [
            "Con el inicio de sesión automático, Windows entra solo en una cuenta al encender, sin pedir contraseña ni PIN.",
        ];
        if (!activo)
        {
            if (!hayContrasena) return new Veredicto(Semaforo.Verde, "Windows pide iniciar sesión al encender.", detalle);
            detalle.Add("Queda un valor «DefaultPassword» en el Registro: si guarda una contraseña, está sin cifrar (puede estar " +
                "vacío; este programa no lo lee).");
            return new Veredicto(Semaforo.Info, "Windows pide iniciar sesión al encender, pero queda un valor de contraseña " +
                "guardado de antes.", detalle, "Si alguna vez usaste el inicio automático, bórralo con el programa que lo puso " +
                "(por ejemplo, Autologon de Microsoft, con «Disable»).");
        }
        if (hayContrasena)
        {
            return new Veredicto(Semaforo.Rojo, "Windows entra solo y la contraseña está guardada sin cifrar en el Registro: " +
                "cualquier programa con permisos puede leerla.", detalle, "Si necesitas el inicio automático, ponlo con la " +
                "herramienta Autologon de Microsoft, que la guarda cifrada. Si no, desactívalo.");
        }
        Semaforo estado = contexto.Perfil.EsPortatil ? Semaforo.Rojo : Semaforo.Amarillo;
        if (contexto.Perfil.EsPortatil)
            detalle.Add("En un portátil es más grave: si te lo roban, entran en tu cuenta y en todo lo que tengas abierto.");
        return new Veredicto(estado, "Windows entra solo en una cuenta al encender: quien encienda el equipo entra sin " +
            "contraseña.", detalle, "Si no lo necesitas, desactívalo con la misma herramienta con la que lo pusiste.");
    }

    // ---------- Comunes ----------

    /// <summary>Las cuentas locales, o null si no se han podido leer. Nunca lanza.</summary>
    private static IReadOnlyList<CuentaLocal>? CuentasSinFallar(Contexto contexto)
    {
        try
        {
            return contexto.Cuentas;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? SidDeLaPersona()
    {
        try
        {
            return Sesion.Actual.Sid;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string NombreDelEquipo()
    {
        try
        {
            return Environment.MachineName;
        }
        catch (InvalidOperationException)
        {
            return "";
        }
    }

    /// <summary>true si «EQUIPO\cuenta» es una cuenta de este mismo equipo (no del dominio ni de Windows).</summary>
    private static bool EsDeEsteEquipo(string nombre, string equipo)
    {
        int barra = nombre.IndexOf('\\');
        return barra > 0 && equipo.Length > 0 && nombre[..barra].Equals(equipo, StringComparison.OrdinalIgnoreCase);
    }

    /// <returns>El RID (el último número) de un SID de cuenta (S-1-5-21-…), o null si no lo es.</returns>
    internal static uint? Rid(string sid)
    {
        if (!sid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase)) return null;
        return uint.TryParse(sid[(sid.LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out uint rid)
            ? rid
            : null;
    }

    /// <summary>
    /// Apunta los nombres de otras personas y de dominios que salen en el informe, para cambiarlos por una marca al
    /// compartirlo. La cuenta de la persona y el nombre del equipo ya los cambia el informe por su cuenta.
    /// </summary>
    private static void AnotarPrivados(Contexto contexto, string nombre, string sid, string? mia, string equipo)
    {
        if (GruposDeTodos.ContainsKey(sid) || (mia is not null && sid.Equals(mia, StringComparison.OrdinalIgnoreCase))) return;
        int barra = nombre.IndexOf('\\');
        string dominio = barra > 0 ? nombre[..barra] : "";
        string cuenta = nombre[(barra + 1)..];
        if (dominio.Length > 0 && !dominio.Equals(equipo, StringComparison.OrdinalIgnoreCase) && !DominiosDeWindows.Contains(dominio))
            contexto.Privados.TryAdd(dominio, MarcaDominio);
        uint? rid = Rid(sid);
        // Las cuentas que trae Windows (Administrador, Invitado…) tienen un RID por debajo de 1000: no son de nadie.
        bool deWindows = DominiosDeWindows.Contains(dominio) || (rid is < 1000);
        if (!deWindows && cuenta.Length > 0 && !cuenta.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase))
            contexto.Privados.TryAdd(cuenta, MarcaOtraCuenta);
    }
}
