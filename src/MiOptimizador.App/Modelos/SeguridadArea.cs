using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>Un grupo de puntos de la auditoría (Antivirus, Red…), con un icono y una frase que explica de qué trata.</summary>
public sealed class SeguridadArea
{
    internal SeguridadArea(string nombre, IReadOnlyList<SeguridadPunto> puntos)
    {
        Nombre = nombre;
        Puntos = puntos;
        (WpfUi.SymbolRegular icono, string descripcion) = Describir(nombre);
        Icono = icono;
        Descripcion = descripcion;
    }

    public string Nombre { get; }

    /// <summary>De qué trata, en palabras sencillas. Vacío si el área es nueva y no se conoce.</summary>
    public string Descripcion { get; }

    public bool HayDescripcion => Descripcion.Length > 0;

    public WpfUi.SymbolRegular Icono { get; }

    public IReadOnlyList<SeguridadPunto> Puntos { get; }

    /// <summary>Los nombres son los de Auditoria.Areas.</summary>
    private static (WpfUi.SymbolRegular Icono, string Descripcion) Describir(string area) => area switch
    {
        "Antivirus" => (WpfUi.SymbolRegular.Shield24,
            "El programa que vigila lo que abres y descargas para frenar virus y otros programas dañinos, y sus ajustes."),
        "Cortafuegos" => (WpfUi.SymbolRegular.ShieldGlobe24,
            "El filtro que decide qué conexiones de otros equipos pueden llegar al tuyo."),
        "SmartScreen y Smart App Control" => (WpfUi.SymbolRegular.WindowShield24,
            "Avisos y bloqueos de Windows antes de abrir programas descargados que podrían ser peligrosos."),
        "Control de cuentas" => (WpfUi.SymbolRegular.PersonLock24,
            "El aviso que pide permiso antes de que un programa haga cambios importantes en Windows."),
        "Núcleo y credenciales" => (WpfUi.SymbolRegular.ShieldKeyhole24,
            "Protecciones del corazón de Windows y de las contraseñas de tu sesión."),
        "Arranque y disco" => (WpfUi.SymbolRegular.LockShield24,
            "Protecciones que trabajan desde que enciendes el equipo, y el cifrado, que protege tus archivos si alguien se lleva el disco."),
        "Compatibilidad antitrampas" => (WpfUi.SymbolRegular.Games24,
            "Lo que piden los antitrampas de los juegos competitivos, comparado con lo que tiene tu equipo."),
        "Red" => (WpfUi.SymbolRegular.NetworkCheck24,
            "Lo que el equipo deja abierto a otros aparatos de la red."),
        "Nombres y DNS" => (WpfUi.SymbolRegular.Router24,
            "Cómo encuentra el equipo los nombres de otros equipos y de las páginas web."),
        "Windows Update" => (WpfUi.SymbolRegular.ArrowSync24,
            "Los parches de seguridad que Microsoft publica cada mes."),
        "Programas de inicio" => (WpfUi.SymbolRegular.AppsList24,
            "Los programas y las tareas que se abren solos al encender el equipo o a ciertas horas."),
        "Rastros sospechosos" => (WpfUi.SymbolRegular.Search24,
            "Señales que suele dejar un programa malicioso para quedarse en el equipo o borrar sus huellas."),
        _ => (WpfUi.SymbolRegular.Shield24, ""),
    };
}
