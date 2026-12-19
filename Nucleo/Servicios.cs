using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>Los servicios de verdad.</summary>
internal sealed class ServiciosDeWindows : IServicios
{
    public EstadoServicio? Leer(string nombre)
    {
        using RegistryKey raiz = ClaveRegistro.Raiz(deUsuario: false);
        using RegistryKey? clave = raiz.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + nombre);
        if (clave is null) return null;
        if (clave.GetValue("Start") is not int inicio) return null;
        bool retrasado = clave.GetValue("DelayedAutostart") is int valor && valor == 1;
        return new EstadoServicio(inicio, retrasado, EstaEnMarcha(nombre));
    }

    public void CambiarInicio(string nombre, int inicio, bool retrasado)
    {
        ConServicio(nombre, Nativo.SERVICE_CHANGE_CONFIG, servicio =>
        {
            bool cambiado = Nativo.ChangeServiceConfigW(servicio, Nativo.SERVICE_NO_CHANGE, (uint)inicio,
                Nativo.SERVICE_NO_CHANGE, null, null, IntPtr.Zero, null, null, null, null);
            if (!cambiado) throw new Win32Exception(Marshal.GetLastPInvokeError());

            if (inicio != TipoInicio.Automatico) return;
            var informacion = new Nativo.SERVICE_DELAYED_AUTO_START_INFO { fDelayedAutostart = retrasado };
            if (!Nativo.ChangeServiceConfig2W(servicio, Nativo.SERVICE_CONFIG_DELAYED_AUTO_START_INFO, ref informacion))
                throw new Win32Exception(Marshal.GetLastPInvokeError());
        });
    }

    public void IntentarDetener(string nombre)
    {
        try
        {
            ConServicio(nombre, Nativo.SERVICE_STOP | Nativo.SERVICE_QUERY_STATUS, servicio =>
            {
                Nativo.ControlService(servicio, Nativo.SERVICE_CONTROL_STOP, out _);
                for (int intento = 0; intento < 40 && LeerEstado(servicio) != Nativo.SERVICE_STOPPED; intento++)
                    Thread.Sleep(250);
                if (LeerEstado(servicio) != Nativo.SERVICE_STOPPED)
                    Bitacora.Escribir($"{nombre} sigue en marcha: se parará al reiniciar.");
            });
        }
        catch (Win32Exception e)
        {
            Bitacora.Escribir($"No se pudo parar {nombre} ahora: {e.Message}");
        }
    }

    public void IntentarArrancar(string nombre)
    {
        try
        {
            ConServicio(nombre, Nativo.SERVICE_START, servicio =>
            {
                if (!Nativo.StartServiceW(servicio, 0, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastPInvokeError());
            });
        }
        catch (Win32Exception e)
        {
            Bitacora.Escribir($"No se pudo arrancar {nombre} ahora: {e.Message}");
        }
    }

    private static bool EstaEnMarcha(string nombre)
    {
        uint estado = 0;
        ConServicio(nombre, Nativo.SERVICE_QUERY_STATUS, servicio => estado = LeerEstado(servicio));
        return estado == Nativo.SERVICE_RUNNING;
    }

    private static uint LeerEstado(IntPtr servicio) =>
        Nativo.QueryServiceStatus(servicio, out Nativo.SERVICE_STATUS estado) ? estado.dwCurrentState : 0;

    private static void ConServicio(string nombre, uint acceso, Action<IntPtr> accion)
    {
        IntPtr gestor = Nativo.OpenSCManagerW(null, null, Nativo.SC_MANAGER_CONNECT);
        if (gestor == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            IntPtr servicio = Nativo.OpenServiceW(gestor, nombre, acceso);
            if (servicio == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError());
            try
            {
                accion(servicio);
            }
            finally
            {
                Nativo.CloseServiceHandle(servicio);
            }
        }
        finally
        {
            Nativo.CloseServiceHandle(gestor);
        }
    }
}
