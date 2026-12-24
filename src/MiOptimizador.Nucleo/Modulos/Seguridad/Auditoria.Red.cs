using System.Globalization;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Modulos;

/// <summary>Reglas de la red: SMBv1, Escritorio remoto y puertos abiertos.</summary>
internal static partial class Auditoria
{
    private const string EnlaceEscritorioRemoto = "ms-settings:remotedesktop";
    private const string TextoEscritorioRemoto = "Configuración > Sistema > Escritorio remoto";

    private static Veredicto Smb1(Contexto contexto)
    {
        IReadOnlyDictionary<string, uint>? caracteristicas = contexto.Fuentes.LeerCaracteristicasSmb1();

        // Cliente: el Registro basta. Sin la clave de mrxsmb10 no está instalado.
        const string Cliente = @"SYSTEM\CurrentControlSet\Services\mrxsmb10";
        bool cliente = ExisteClave(Cliente)
            && Dword(Cliente, "Start") != 4
            && Valor(false, @"SYSTEM\CurrentControlSet\Services\LanmanWorkstation", "DependOnService") is string[] dependencias
            && dependencias.Any(dependencia => dependencia.Equals("MRxSmb10", StringComparison.OrdinalIgnoreCase));
        if (EstadoSmb1(caracteristicas, "Client") is uint estadoCliente && estadoCliente != 1) cliente = false;

        // Servidor: el valor SMB1 no existe aunque esté activo, así que hace falta saber si está instalado (WMI).
        int? valorServidor = Dword(@"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "SMB1");
        bool? servidor = EstadoSmb1(caracteristicas, "Server") switch
        {
            null => valorServidor == 0 ? false : (bool?)null, // Sin WMI solo se sabe si alguien lo apagó a propósito.
            1 => valorServidor != 0,
            _ => false,
        };

        var detalle = new List<string>
        {
            "SMBv1 es la primera versión del protocolo de Windows para compartir archivos e impresoras. Es antigua e insegura.",
            "Servidor SMBv1 (para que otros aparatos entren en tus carpetas compartidas): " + servidor switch
            {
                true => "activo.",
                false => "no.",
                null => "no se sabe.",
            },
            "Cliente SMBv1 (para entrar en carpetas de aparatos muy antiguos): " + (cliente ? "activo." : "no."),
        };
        if (servidor == true || cliente)
        {
            return new Veredicto(Semaforo.Rojo,
                "SMBv1 está activo: es un protocolo antiguo e inseguro que han usado virus muy dañinos para pasar de un equipo a otro.",
                detalle, "Quítalo en «Activar o desactivar las características de Windows» (escríbelo en el menú Inicio): desmarca " +
                "«Compatibilidad con el protocolo para compartir archivos SMB 1.0/CIFS» y reinicia. Solo hace falta para aparatos " +
                "muy antiguos (algunos discos de red o impresoras): si tienes uno, busca si su fabricante tiene una actualización.");
        }
        return servidor is null
            ? new Veredicto(Semaforo.SinDatos, "No se ha podido comprobar si el servidor SMBv1 está activo.", detalle)
            : new Veredicto(Semaforo.Verde, "SMBv1, un protocolo antiguo e inseguro para compartir archivos, no está activo.", detalle);
    }

    /// <returns>
    /// 1 si esa parte de SMBv1 está activada, otro número si no; null si no se ha podido preguntar a Windows. Sin fila, no
    /// está instalada. Si solo existe la característica «madre» (Windows antiguos), vale para las dos partes.
    /// </returns>
    private static uint? EstadoSmb1(IReadOnlyDictionary<string, uint>? caracteristicas, string parte)
    {
        if (caracteristicas is null) return null;
        foreach ((string nombre, uint estado) in caracteristicas)
        {
            if (nombre.Equals("SMB1Protocol-" + parte, StringComparison.OrdinalIgnoreCase)) return estado;
        }
        bool tienePartes = caracteristicas.Keys.Any(nombre =>
            nombre.Equals("SMB1Protocol-Client", StringComparison.OrdinalIgnoreCase)
            || nombre.Equals("SMB1Protocol-Server", StringComparison.OrdinalIgnoreCase));
        if (!tienePartes)
        {
            foreach ((string nombre, uint estado) in caracteristicas)
            {
                if (nombre.Equals("SMB1Protocol", StringComparison.OrdinalIgnoreCase)) return estado;
            }
        }
        return 3; // Ausente.
    }

    private static Veredicto EscritorioRemoto(Contexto contexto)
    {
        const string QueEs = "Con el Escritorio remoto, otra persona puede manejar este equipo desde otro, con tu usuario y tu contraseña.";
        if (contexto.EsHome)
        {
            return new Veredicto(Semaforo.Info, "Windows Home no deja que otros se conecten a este equipo con el Escritorio remoto.",
                [QueEs]) { SinEnlace = true };
        }
        const string Directiva = @"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services";
        const string Normal = @"SYSTEM\CurrentControlSet\Control\Terminal Server";
        const string Conexion = Normal + @"\WinStations\RDP-Tcp";
        int? denegarPorDirectiva = Dword(Directiva, "fDenyTSConnections");
        int denegar = denegarPorDirectiva ?? Dword(Normal, "fDenyTSConnections") ?? 1; // Si no está, Windows no deja conectarse.
        string organizacion = denegarPorDirectiva is null ? "" : " (lo impone una directiva de tu organización)";
        if (denegar != 0)
            return new Veredicto(Semaforo.Verde, "El Escritorio remoto está desactivado: nadie puede conectarse a este equipo desde otro" +
                organizacion + ".", [QueEs]);

        int? nla = Dword(Directiva, "UserAuthentication") ?? Dword(Conexion, "UserAuthentication");
        int puerto = Dword(Conexion, "PortNumber") ?? 3389;
        var detalle = new List<string>
        {
            QueEs,
            "Escucha en el puerto " + puerto.ToString(CultureInfo.InvariantCulture) + ".",
            "Pide iniciar sesión antes de conectar (autenticación a nivel de red, NLA): " + nla switch
            {
                1 => "sí.",
                0 => "no.",
                _ => "no se sabe.",
            },
        };
        if (nla == 0)
        {
            return new Veredicto(Semaforo.Rojo,
                "El Escritorio remoto está activado sin pedir iniciar sesión antes: se puede atacar antes de que nadie escriba la contraseña" +
                organizacion + ".", detalle, "Si no lo usas, desactívalo. Si lo usas, activa «Requerir que los dispositivos usen la " +
                "autenticación a nivel de red para conectarse».");
        }
        return new Veredicto(Semaforo.Amarillo,
            "El Escritorio remoto está activado: cualquiera en tu red puede intentar entrar en este equipo" + organizacion + ".", detalle,
            "Si no lo usas, desactívalo. Si lo usas, pon una contraseña fuerte a tu cuenta y no lo abras a Internet.");
    }

    private static Veredicto PuertosAbiertos(Contexto contexto)
    {
        IReadOnlyList<PuertoEnEscucha> puertos = contexto.Fuentes.LeerPuertos();
        // Solo cuentan los abiertos a todas las redes: los de 127.0.0.1 o de una sola red no se ven desde fuera igual.
        List<PuertoEnEscucha> tcp = puertos
            .Where(puerto => puerto.EsTcp && puerto.EnTodasLasRedes)
            .GroupBy(puerto => (puerto.Numero, puerto.Pid)) // IPv4 e IPv6 del mismo programa: una sola línea
            .Select(grupo => grupo.First())
            .OrderBy(puerto => puerto.Numero)
            .ToList();
        int udp = puertos.Count(puerto => !puerto.EsTcp && puerto.EnTodasLasRedes);
        List<PuertoEnEscucha> deOtros = tcp.Where(puerto => !puerto.EsDeWindows).ToList();

        var detalle = new List<string>
        {
            "Un puerto abierto es una puerta por la que otros equipos de la red pueden hablar con un programa. Solo se cuentan " +
            "los abiertos a todas las redes (0.0.0.0 o ::).",
        };
        detalle.AddRange(deOtros.Select(puerto => $"Puerto {puerto.Numero}, «{NombreDelPrograma(puerto)}»: no es de Windows. " +
            "Comprueba que reconoces este programa" + (puerto.Ruta.Length > 0 ? $" ({puerto.Ruta})." : ".")));
        detalle.AddRange(tcp.Where(puerto => puerto.EsDeWindows).Select(puerto =>
            $"Puerto {puerto.Numero}, «{NombreDelPrograma(puerto)}»: normal de Windows" +
            (ExplicarPuerto(puerto) is string para ? $" ({para})." : ".")));
        if (udp > 0)
        {
            detalle.Add(udp == 1
                ? "Además hay 1 puerto UDP abierto a todas las redes (suele ser normal: lo usan Windows y los programas que buscan aparatos en la red)."
                : $"Además hay {udp} puertos UDP abiertos a todas las redes (suele ser normal: los usan Windows y los programas que buscan aparatos en la red).");
        }

        if (tcp.Count == 0)
            return new Veredicto(Semaforo.Verde, "Ningún programa espera conexiones desde otros equipos de la red.", detalle);
        if (deOtros.Count == 0)
        {
            return new Veredicto(Semaforo.Verde, tcp.Count == 1
                    ? "Solo Windows espera conexiones desde otros equipos de la red (1 puerto)."
                    : $"Solo Windows espera conexiones desde otros equipos de la red ({tcp.Count} puertos).", detalle);
        }
        int programas = deOtros.Select(puerto => puerto.Pid).Distinct().Count();
        return new Veredicto(Semaforo.Amarillo, programas == 1
                ? "Un programa que no es de Windows espera conexiones desde otros equipos de la red."
                : $"{programas} programas que no son de Windows esperan conexiones desde otros equipos de la red.", detalle,
            "Que un programa escuche no es malo por sí mismo (lo hacen juegos, programas para compartir archivos o para usar el " +
            "móvil con el equipo...), y el cortafuegos decide quién puede llegar. Si no reconoces alguno, desinstálalo o no le des " +
            "permiso cuando el cortafuegos lo pregunte.");
    }

    private static string NombreDelPrograma(PuertoEnEscucha puerto) =>
        puerto.Proceso.Length > 0 ? puerto.Proceso : "proceso " + puerto.Pid.ToString(CultureInfo.InvariantCulture);

    /// <summary>Para qué sirven los puertos más conocidos de Windows.</summary>
    private static string? ExplicarPuerto(PuertoEnEscucha puerto) => puerto.Numero switch
    {
        135 => "comunica unos servicios de Windows con otros (RPC)",
        139 => "compartir archivos en redes antiguas (NetBIOS)",
        445 => "compartir archivos e impresoras (SMB)",
        2179 => "conectarse a las máquinas virtuales de Hyper-V",
        3389 => "Escritorio remoto",
        5357 or 5358 => "encontrar impresoras y otros aparatos de la red",
        5985 or 5986 => "administración remota de Windows (WinRM)",
        >= 49664 => "puerto temporal de un servicio de Windows",
        _ when puerto.Pid == 4 => "lo abre Windows para algún servicio o programa que usa su servidor web integrado",
        _ => null,
    };
}
