namespace MiOptimizadorWin11.Nucleo;

/// <summary>Las tareas programadas de verdad.</summary>
internal sealed class TareasDeWindows : ITareas
{
    private const int ArchivoNoEncontrado = unchecked((int)0x80070002);
    private const int CarpetaNoEncontrada = unchecked((int)0x80070003);

    public bool? EstaHabilitada(string carpeta, string nombre)
    {
        dynamic? tarea = Buscar(carpeta, nombre);
        if (tarea is null) return null;
        bool habilitada = tarea.Enabled;
        return habilitada;
    }

    public void Habilitar(string carpeta, string nombre, bool habilitada)
    {
        dynamic tarea = Buscar(carpeta, nombre)
            ?? throw new InvalidOperationException("la tarea ya no existe");
        tarea.Enabled = habilitada;
    }

    /// <summary>Usa el Programador de tareas de Windows directamente, sin depender del idioma del sistema.</summary>
    private static object? Buscar(string carpeta, string nombre)
    {
        Type tipo = Type.GetTypeFromProgID("Schedule.Service")
            ?? throw new InvalidOperationException("no se encuentra el Programador de tareas");
        dynamic programador = Activator.CreateInstance(tipo)
            ?? throw new InvalidOperationException("no se pudo abrir el Programador de tareas");
        programador.Connect();
        try
        {
            dynamic carpetaDeTareas = programador.GetFolder(carpeta);
            return carpetaDeTareas.GetTask(nombre);
        }
        catch (Exception e) when (e.HResult is ArchivoNoEncontrado or CarpetaNoEncontrada)
        {
            return null;
        }
    }
}
