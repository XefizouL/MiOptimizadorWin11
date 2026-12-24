using System.Windows.Input;
using MiOptimizadorWin11.Nucleo;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Una app que se abre sola al iniciar Windows, tal como la enseña la página «Memoria y apps». El interruptor solo apunta
/// lo que quiere la persona: no se cambia nada hasta pulsar «Aplicar cambios».
/// </summary>
public sealed class MemoriaYAppsFila : Observable
{
    private readonly Action _alCambiar;
    private bool _activada;

    /// <param name="motivo">Por qué no se toca (<see cref="AppsIntocables.Motivo"/>), o null.</param>
    /// <param name="textoMemoria">La frase del motor: «usa 250 MB de RAM (120 MB en WebView2)».</param>
    /// <param name="bytes">RAM que usa ahora con todo lo que abre (también sus WebView2).</param>
    /// <param name="bytesMaximos">La RAM de la app que más usa: su barra va llena.</param>
    /// <param name="deseada">Lo que la persona ya había elegido antes de volver a leer la lista, o null.</param>
    /// <param name="alCambiar">Avisa al modelo de la página cuando se mueve el interruptor.</param>
    internal MemoriaYAppsFila(AppDeInicio app, string? motivo, string textoMemoria, long bytes, long bytesMaximos,
        bool? deseada, ICommand abrirConfiguracion, Action alCambiar)
    {
        ArgumentNullException.ThrowIfNull(app);
        App = app;
        _alCambiar = alCambiar ?? throw new ArgumentNullException(nameof(alCambiar));
        AbrirConfiguracion = abrirConfiguracion ?? throw new ArgumentNullException(nameof(abrirConfiguracion));

        Nombre = Consola.QuitarCaracteresDeControl(app.Nombre);
        TextoOrigen = Origen(app);
        TextoMemoria = EnMayuscula(textoMemoria);
        TieneRam = bytes > 0 && bytesMaximos > 0;
        ProporcionRam = TieneRam ? Math.Clamp(bytes * 100.0 / bytesMaximos, 1, 100) : 0;
        Habilitada = app.Habilitada;
        EsDeLaTienda = app.Sitio is null;

        // La misma regla que Modulo7Inicio.Cambiar: volver a activar una app no tiene peligro, salvo si es de la Tienda.
        SePuedeCambiar = app.Sitio is not null && (motivo is null || !app.Habilitada);
        TextoMotivo = EsDeLaTienda
            ? "El programa solo puede enseñártela: las apps de la Tienda se cambian en Configuración > Aplicaciones > Inicio."
            : motivo is null ? ""
            : app.Habilitada ? $"No se apaga desde aquí: {motivo}."
            : $"Se puede volver a activar, pero después no se podrá apagar desde aquí: {motivo}.";
        Clave = ClaveDe(app);
        _activada = SePuedeCambiar && deseada is bool quiere ? quiere : app.Habilitada;
    }

    /// <summary>
    /// Dónde la apunta Windows y con qué nombre: sirve para reconocer la misma app al volver a leer la lista. Vacío en las
    /// apps de la Tienda, que no se cambian desde aquí.
    /// </summary>
    internal static string ClaveDe(AppDeInicio app) =>
        app.Sitio is { } sitio ? $"{sitio.DeUsuario}|{sitio.Grupo}|{app.Entrada}" : "";

    /// <summary>La app tal como la ha listado el motor.</summary>
    internal AppDeInicio App { get; }

    /// <summary>Ver <see cref="ClaveDe"/>.</summary>
    internal string Clave { get; }

    public string Nombre { get; }

    /// <summary>Desde dónde la abre Windows, con palabras sencillas.</summary>
    public string TextoOrigen { get; }

    /// <summary>Cuánta RAM usa ahora, contando lo que abre por su cuenta.</summary>
    public string TextoMemoria { get; }

    /// <summary>true si ahora usa algo de RAM: solo entonces se dibuja su barra.</summary>
    public bool TieneRam { get; }

    /// <summary>De 0 a 100: su RAM comparada con la de la app de la lista que más usa.</summary>
    public double ProporcionRam { get; }

    /// <summary>Cómo está ahora en Windows: true si se abre sola.</summary>
    public bool Habilitada { get; }

    public bool EsDeLaTienda { get; }

    /// <summary>false en las protegidas (antivirus, controladores, Windows) y en las de la Tienda.</summary>
    public bool SePuedeCambiar { get; }

    /// <summary>Por qué no se puede apagar desde aquí, o vacío.</summary>
    public string TextoMotivo { get; }

    public bool HayMotivo => TextoMotivo.Length > 0;

    public WpfUi.SymbolRegular Icono => EsDeLaTienda ? WpfUi.SymbolRegular.StoreMicrosoft24 : WpfUi.SymbolRegular.AppGeneric24;

    public WpfUi.SymbolRegular IconoMotivo => EsDeLaTienda ? WpfUi.SymbolRegular.Info16 : WpfUi.SymbolRegular.LockClosed16;

    /// <summary>Para los lectores de pantalla: qué hace el interruptor de esta fila.</summary>
    public string TextoInterruptor => $"{Nombre}: abrirse sola al iniciar Windows";

    /// <summary>Abre Configuración > Aplicaciones > Inicio (para las apps de la Tienda).</summary>
    public ICommand AbrirConfiguracion { get; }

    /// <summary>Lo que quiere la persona (el interruptor). Solo se aplica al pulsar «Aplicar cambios».</summary>
    public bool Activada
    {
        get => _activada;
        set
        {
            if (!SePuedeCambiar || !Poner(ref _activada, value)) return;
            Avisar(nameof(Cambiada));
            Avisar(nameof(TextoPendiente));
            _alCambiar();
        }
    }

    /// <summary>true si el interruptor ya no está como la app en Windows: es un cambio pendiente.</summary>
    public bool Cambiada => SePuedeCambiar && _activada != Habilitada;

    public string TextoPendiente => _activada
        ? "Pendiente: se abrirá sola al iniciar Windows"
        : "Pendiente: dejará de abrirse sola";

    /// <summary>Vuelve a dejar el interruptor como está la app en Windows. El modelo de la página recuenta después.</summary>
    internal void Descartar()
    {
        if (_activada == Habilitada) return;
        _activada = Habilitada;
        Avisar(nameof(Activada));
        Avisar(nameof(Cambiada));
        Avisar(nameof(TextoPendiente));
    }

    /// <summary>
    /// Los sitios que conoce el motor (<see cref="Arranque"/>), dichos para cualquiera. Si algún día hay otro, se enseña el
    /// nombre que le da el motor.
    /// </summary>
    private static string Origen(AppDeInicio app) => app.Sitio switch
    {
        null => "App de la Tienda (Microsoft Store)",
        { Grupo: "Run", DeUsuario: true } => "Desde el Registro de Windows, solo en tu cuenta",
        { Grupo: "Run", DeUsuario: false } => "Desde el Registro de Windows, en todas las cuentas del equipo",
        { Grupo: "Run32" } => "Desde el Registro de Windows (programas de 32 bits), en todas las cuentas del equipo",
        { Grupo: "StartupFolder", DeUsuario: true } => "Desde tu carpeta Inicio",
        { Grupo: "StartupFolder", DeUsuario: false } => "Desde la carpeta Inicio de todas las cuentas del equipo",
        _ => "Desde: " + app.Origen,
    };

    private static string EnMayuscula(string texto) =>
        string.IsNullOrEmpty(texto) ? "" : char.ToUpperInvariant(texto[0]) + texto[1..];
}
