using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Los planes y modos de energía de verdad.</summary>
internal sealed class EnergiaDeWindows : IEnergia
{
    public Guid PlanActivo()
    {
        uint error = Nativo.PowerGetActiveScheme(IntPtr.Zero, out IntPtr memoria);
        if (error != 0) throw new Win32Exception((int)error);
        try
        {
            return Marshal.PtrToStructure<Guid>(memoria);
        }
        finally
        {
            Nativo.LocalFree(memoria);
        }
    }

    public void Activar(Guid plan)
    {
        uint error = Nativo.PowerSetActiveScheme(IntPtr.Zero, ref plan);
        if (error != 0) throw new Win32Exception((int)error);
    }

    public bool Existe(Guid plan)
    {
        using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario: false);
        using RegistryKey? clave = raiz.OpenSubKey(
            @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes\" + plan.ToString("D"));
        return clave is not null;
    }

    public string Nombre(Guid plan)
    {
        byte[] texto = new byte[1024];
        uint bytes = (uint)texto.Length;
        uint error = Nativo.PowerReadFriendlyName(IntPtr.Zero, ref plan, IntPtr.Zero, IntPtr.Zero, texto, ref bytes);
        string nombre = error == 0 ? Encoding.Unicode.GetString(texto, 0, (int)bytes).TrimEnd('\0') : "";
        return nombre.Length > 0 ? nombre : plan.ToString("D");
    }

    public Guid? ModoEnchufado()
    {
        try
        {
            uint error = Nativo.PowerGetUserConfiguredACPowerMode(out Guid modo);
            return error == 0 ? modo : null;
        }
        catch (EntryPointNotFoundException)
        {
            return null; // Los primeros Windows 11 no traen esta función.
        }
    }

    public void PonerModoEnchufado(Guid modo)
    {
        uint error = Nativo.PowerSetUserConfiguredACPowerMode(ref modo);
        if (error != 0) throw new Win32Exception((int)error);
    }
}
