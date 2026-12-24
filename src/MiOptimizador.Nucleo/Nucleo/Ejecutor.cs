using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace MiOptimizadorWin11.Nucleo;

internal sealed record ResultadoProceso(int Codigo, string Salida, string Errores)
{
    public bool Correcto => Codigo == 0;

    public string[] Lineas =>
        Salida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Explicación corta de por qué falló, para la pantalla y el registro de actividad.</summary>
    public string Motivo
    {
        get
        {
            string texto = (Errores.Length > 0 ? Errores : Salida).Trim();
            if (texto.Length == 0) return $"código {Codigo}";
            string primeraLinea = texto.Split('\n')[0].Trim();
            return primeraLinea.Length > 200 ? primeraLinea[..200] + "..." : primeraLinea;
        }
    }
}

/// <summary>Prepara las órdenes para las herramientas de Windows, siempre las de System32 y con un tiempo máximo.</summary>
internal static class Ejecutor
{
    private const string PreparacionPowerShell =
        "$ProgressPreference = 'SilentlyContinue'; " +
        "try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false } catch { }; ";

    /// <summary>Ejecuta un programa de System32, por ejemplo fsutil.exe.</summary>
    public static ResultadoProceso Sistema(string programa, params string[] argumentos) =>
        SistemaLento(programa, 60, argumentos);

    /// <summary>Igual, para las herramientas que pueden tardar mucho, como DISM.</summary>
    public static ResultadoProceso SistemaLento(string programa, int segundosMaximos, params string[] argumentos) =>
        Plataforma.Herramientas.Ejecutar(Path.Combine(Rutas.System32, programa), argumentos, segundosMaximos);

    /// <summary>Ejecuta órdenes con el Windows PowerShell que trae el sistema.</summary>
    public static ResultadoProceso PowerShell(string ordenes, int segundosMaximos = 60)
    {
        string programa = Path.Combine(Rutas.System32, "WindowsPowerShell", "v1.0", "powershell.exe");
        string[] argumentos = ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", PreparacionPowerShell + ordenes];
        return Plataforma.Herramientas.Ejecutar(programa, argumentos, segundosMaximos);
    }
}

/// <summary>Abre de verdad las herramientas de Windows, sin ventana, y recoge lo que contestan.</summary>
internal sealed class HerramientasDeWindows : IHerramientas
{
    public ResultadoProceso Ejecutar(string programa, string[] argumentos, int segundosMaximos)
    {
        var inicio = new ProcessStartInfo(programa)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Rutas.System32,
        };
        foreach (string argumento in argumentos) inicio.ArgumentList.Add(argumento);
        // PowerShell solo debe usar los módulos del sistema: ni los de PowerShell 7, que aquí no funcionan,
        // ni otros que alguien haya dejado en las carpetas de la persona.
        inicio.Environment["PSModulePath"] = Path.Combine(Rutas.System32, "WindowsPowerShell", "v1.0", "Modules");

        try
        {
            using Process proceso = Process.Start(inicio)
                ?? throw new InvalidOperationException("Windows no ha podido abrirlo");
            proceso.StandardInput.Close();
            Task<string> salida = proceso.StandardOutput.ReadToEndAsync();
            Task<string> errores = proceso.StandardError.ReadToEndAsync();

            if (!proceso.WaitForExit(segundosMaximos * 1000))
            {
                proceso.Kill(entireProcessTree: true);
                return new ResultadoProceso(-1, "", $"tardó más de {segundosMaximos} segundos y se ha parado");
            }

            Task.WaitAll(new Task[] { salida, errores }, 5000);
            return new ResultadoProceso(proceso.ExitCode, Texto(salida), Texto(errores));
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or AggregateException)
        {
            return new ResultadoProceso(-1, "", $"{Path.GetFileName(programa)}: {e.Message}");
        }
    }

    /// <summary>
    /// Este programa tiene permisos de administrador, y lo que abriera él mismo los heredaría. Por eso toma prestado el
    /// permiso del escritorio, que es el normal de la persona.
    /// </summary>
    public void Abrir(string direccion)
    {
        IntPtr escritorio = Nativo.GetShellWindow();
        if (escritorio == IntPtr.Zero) throw new InvalidOperationException("el escritorio de Windows no está abierto");
        _ = Nativo.GetWindowThreadProcessId(escritorio, out uint pid);
        IntPtr proceso = Nativo.OpenProcess(Nativo.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        IntPtr permiso = IntPtr.Zero, copia = IntPtr.Zero;
        try
        {
            Exigir(proceso != IntPtr.Zero);
            Exigir(Nativo.OpenProcessToken(proceso, Nativo.TOKEN_DUPLICATE, out permiso));
            Exigir(Nativo.DuplicateTokenEx(permiso, Nativo.PERMISOS_PARA_ABRIR, IntPtr.Zero, Nativo.SecurityImpersonation,
                Nativo.TokenPrimary, out copia));
            // Sin las comillas, el Explorador no entiende las direcciones que llevan «?».
            char[] orden = $"explorer.exe \"{direccion}\"\0".ToCharArray();
            var inicio = new Nativo.STARTUPINFOW { cb = Marshal.SizeOf<Nativo.STARTUPINFOW>() };
            Exigir(Nativo.CreateProcessWithTokenW(copia, 0, Path.Combine(Rutas.Windows, "explorer.exe"), orden, 0, IntPtr.Zero,
                null, ref inicio, out Nativo.PROCESS_INFORMATION abierto));
            Nativo.CloseHandle(abierto.hThread);
            Nativo.CloseHandle(abierto.hProcess);
        }
        finally
        {
            foreach (IntPtr abierto in new[] { copia, permiso, proceso })
            {
                if (abierto != IntPtr.Zero) Nativo.CloseHandle(abierto);
            }
        }

        static void Exigir(bool bien)
        {
            if (!bien) throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    private static string Texto(Task<string> lectura) => lectura.IsCompletedSuccessfully ? lectura.Result : "";
}
