using Microsoft.Win32;

namespace MiOptimizadorWin11.Nucleo;

/// <summary>
/// Las puertas por las que el programa cambia Windows. Las pruebas automáticas ponen aquí un Windows simulado en
/// memoria, para no tocar el equipo donde se pasan.
/// </summary>
internal static class Plataforma
{
    public static IRegistro Registro { get; set; } = new RegistroDeWindows();
    public static IServicios Servicios { get; set; } = new ServiciosDeWindows();
    public static ITareas Tareas { get; set; } = new TareasDeWindows();
    public static IEnergia Energia { get; set; } = new EnergiaDeWindows();
    public static IHerramientas Herramientas { get; set; } = new HerramientasDeWindows();
}

/// <summary>Un valor del Registro tal como está guardado.</summary>
internal sealed record ValorLeido(object Dato, RegistryValueKind Tipo);

/// <param name="Inicio">Uno de los números de <see cref="TipoInicio"/>.</param>
/// <param name="Retrasado">Automático, pero arranca un poco después que los demás.</param>
internal sealed record EstadoServicio(int Inicio, bool Retrasado, bool EnMarcha);

/// <summary>Cómo arranca un servicio, con los números que usa Windows.</summary>
internal static class TipoInicio
{
    public const int Automatico = 2;
    public const int Manual = 3;
    public const int Deshabilitado = 4;
}

/// <summary>La base de datos donde Windows guarda sus ajustes.</summary>
internal interface IRegistro
{
    /// <returns>null si el valor no existe.</returns>
    ValorLeido? Leer(bool deUsuario, string ruta, string nombre);

    bool ExisteClave(bool deUsuario, string ruta);

    /// <returns>Los nombres de los valores de una clave. Lista vacía si la clave no existe o Windows no deja leerla.</returns>
    IReadOnlyList<string> Nombres(bool deUsuario, string ruta);

    /// <returns>Los nombres de las claves que cuelgan de otra. Lista vacía si no existe o Windows no deja leerla.</returns>
    IReadOnlyList<string> Subclaves(bool deUsuario, string ruta);

    void Escribir(bool deUsuario, string ruta, string nombre, object dato, RegistryValueKind tipo);

    void BorrarValor(bool deUsuario, string ruta, string nombre);

    /// <returns>false si la clave tiene algo dentro y por eso se ha dejado.</returns>
    bool BorrarClaveSiEstaVacia(bool deUsuario, string ruta);
}

/// <summary>Los servicios: programas del sistema que trabajan sin ventana.</summary>
internal interface IServicios
{
    /// <returns>null si el servicio no existe en este equipo.</returns>
    EstadoServicio? Leer(string nombre);

    void CambiarInicio(string nombre, int inicio, bool retrasado);

    /// <summary>Intenta parar el servicio ahora. Si Windows no lo permite, quedará parado al reiniciar.</summary>
    void IntentarDetener(string nombre);

    void IntentarArrancar(string nombre);
}

/// <summary>Las tareas programadas: trabajos que Windows lanza solo a ciertas horas.</summary>
internal interface ITareas
{
    /// <returns>null si la tarea no existe en este equipo.</returns>
    bool? EstaHabilitada(string carpeta, string nombre);

    void Habilitar(string carpeta, string nombre, bool habilitada);
}

/// <summary>Los planes y modos de energía.</summary>
internal interface IEnergia
{
    Guid PlanActivo();

    void Activar(Guid plan);

    bool Existe(Guid plan);

    string Nombre(Guid plan);

    /// <returns>El modo de energía cuando el equipo está enchufado, o null si este Windows no lo ofrece.</returns>
    Guid? ModoEnchufado();

    void PonerModoEnchufado(Guid modo);
}

/// <summary>Las herramientas de Windows que se usan por órdenes, como fsutil o PowerShell.</summary>
internal interface IHerramientas
{
    ResultadoProceso Ejecutar(string programa, string[] argumentos, int segundosMaximos);

    /// <summary>Abre una dirección, por ejemplo la ficha de una app en Microsoft Store.</summary>
    void Abrir(string direccion);
}
