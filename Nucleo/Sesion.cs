using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// La persona que está usando el ordenador. Si Windows pidió la contraseña de otra cuenta para dar permiso de
/// administrador, el programa corre con esa otra cuenta; los ajustes personales deben ir a la persona, no a ella.
/// </summary>
internal sealed class Sesion
{
    private static readonly Lazy<Sesion> Unica = new(Detectar);

    public static Sesion Actual => Unica.Value;

    private Sesion(string sid, string nombre, string perfil, bool esLaMismaCuenta)
    {
        Sid = sid;
        Nombre = nombre;
        Perfil = perfil;
        EsLaMismaCuenta = esLaMismaCuenta;
    }

    /// <summary>Número con el que Windows identifica la cuenta.</summary>
    public string Sid { get; }

    public string Nombre { get; }

    /// <summary>Carpeta personal, por ejemplo C:\Users\Nombre.</summary>
    public string Perfil { get; }

    public bool EsLaMismaCuenta { get; }

    /// <summary>true si esa cuenta sigue en este equipo. Cuando su carpeta se estropea, Windows la apunta con «.bak».</summary>
    public static bool Existe(string? sid)
    {
        const string cuentas = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\";
        return sid == Actual.Sid
            || Plataforma.Registro.ExisteClave(false, cuentas + sid)
            || Plataforma.Registro.ExisteClave(false, cuentas + sid + ".bak");
    }

    private static Sesion Detectar()
    {
        using WindowsIdentity propia = WindowsIdentity.GetCurrent();
        string sidPropio = propia.User?.Value
            ?? throw new InvalidOperationException("No se pudo identificar tu cuenta de Windows.");
        string sid = sidPropio;
        string nombre = propia.Name;

        string usuario = Consultar(Nativo.WTSUserName);
        if (usuario.Length > 0)
        {
            try
            {
                var cuenta = new NTAccount(Consultar(Nativo.WTSDomainName), usuario);
                string sidDeLaSesion = cuenta.Translate(typeof(SecurityIdentifier)).Value;
                if (TieneAjustesCargados(sidDeLaSesion))
                {
                    sid = sidDeLaSesion;
                    nombre = cuenta.Value;
                }
            }
            catch (SystemException)
            {
                // Windows no supo traducir el nombre: se usa la cuenta con la que corre el programa.
            }
        }
        return new Sesion(sid, nombre, BuscarPerfil(sid), sid == sidPropio);
    }

    private static string Consultar(int dato)
    {
        if (!Nativo.WTSQuerySessionInformationW(IntPtr.Zero, Nativo.WTS_CURRENT_SESSION, dato, out IntPtr memoria, out _))
            return "";
        try
        {
            return Marshal.PtrToStringUni(memoria) ?? "";
        }
        finally
        {
            Nativo.WTSFreeMemory(memoria);
        }
    }

    private static bool TieneAjustesCargados(string sid)
    {
        using RegistryKey? clave = Registry.Users.OpenSubKey(sid + @"\Software");
        return clave is not null;
    }

    private static string BuscarPerfil(string sid)
    {
        using RegistryKey? clave = Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid);
        return clave?.GetValue("ProfileImagePath") as string
            ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }
}
