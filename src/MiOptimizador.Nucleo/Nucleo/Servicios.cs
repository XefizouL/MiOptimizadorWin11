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
                if (!Esperar(servicio, estado => estado == Nativo.SERVICE_STOPPED))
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
            ConServicio(nombre, Nativo.SERVICE_START | Nativo.SERVICE_QUERY_STATUS, servicio =>
            {
                // Mientras se está parando, Windows no deja arrancarlo.
                Esperar(servicio, estado => estado != Nativo.SERVICE_STOP_PENDING);
                if (!Nativo.StartServiceW(servicio, 0, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastPInvokeError());
                // Lo que se restaure después puede necesitarlo ya en marcha, como la compresión de memoria con SysMain.
                Esperar(servicio, estado => estado != Nativo.SERVICE_START_PENDING);
            });
        }
        catch (Win32Exception e)
        {
            Bitacora.Escribir($"No se pudo arrancar {nombre} ahora: {e.Message}");
        }
    }

    /// <returns>false si en medio minuto no ha llegado a ese estado.</returns>
    private static bool Esperar(IntPtr servicio, Func<uint, bool> haLlegado)
    {
        for (int intento = 0; intento < 120 && !haLlegado(LeerEstado(servicio)); intento++) Thread.Sleep(250);
        return haLlegado(LeerEstado(servicio));
    }

    /// <summary>Si está arrancando o parándose, todavía trabaja.</summary>
    private static bool EstaEnMarcha(string nombre)
    {
        uint estado = 0;
        ConServicio(nombre, Nativo.SERVICE_QUERY_STATUS, servicio => estado = LeerEstado(servicio));
        return estado != Nativo.SERVICE_STOPPED;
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
