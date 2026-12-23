using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>Los datos de la página de inicio: cómo es el equipo y los dos perfiles recomendados.</summary>
public sealed class PaginaInicioModelo : Observable
{
    private const string TituloSeguro = "PERFIL SEGURO RECOMENDADO";
    private const string TituloGaming = "PERFIL GAMING / BAJA LATENCIA";

    /// <summary>Lo que se lee del equipo en el hilo del motor, de una vez.</summary>
    private sealed record DatosDeInicio(Equipo Equipo, UsoMemoria Memoria, string TextoWindows, string? Cuenta, bool MismaCuenta);

    private Equipo? _equipo;
    private bool _estaCargando = true;
    private bool _hayDatos;
    private bool _hayError;
    private string _textoError = "";
    private string _textoWindows = "";
    private string _textoProcesador = "";
    private string _textoRam = "";
    private string _textoRamUso = "";
    private double _porcentajeRam;
    private string _textoDisco = "";
    private string _textoTipoEquipo = "";
    private WpfUi.SymbolRegular _iconoTipoEquipo = WpfUi.SymbolRegular.Desktop24;
    private bool _noEsWindows11;
    private bool _hayOtraCuenta;
    private string _textoOtraCuenta = "";

    public PaginaInicioModelo()
    {
        PerfilSeguro = new ComandoAsync(() => AbrirPerfilAsync(TituloSeguro, Perfil.Seguro), PuedeAbrirPerfil);
        PerfilGaming = new ComandoAsync(() => AbrirPerfilAsync(TituloGaming, Perfil.Gaming), PuedeAbrirPerfil);
        TextoProblemaCarpeta = App.ProblemaCarpeta ?? "";
    }

    /// <summary>Abre el perfil Seguro: lectura, vista previa y, solo si la persona dice que sí, los cambios.</summary>
    public ComandoAsync PerfilSeguro { get; }

    /// <summary>Abre el perfil Gaming, que incluye el Seguro.</summary>
    public ComandoAsync PerfilGaming { get; }

    public bool EstaCargando { get => _estaCargando; private set => Poner(ref _estaCargando, value); }

    public bool HayDatos { get => _hayDatos; private set => Poner(ref _hayDatos, value); }

    public bool HayError { get => _hayError; private set => Poner(ref _hayError, value); }

    public string TextoError { get => _textoError; private set => Poner(ref _textoError, value); }

    public string TextoWindows { get => _textoWindows; private set => Poner(ref _textoWindows, value); }

    public string TextoProcesador { get => _textoProcesador; private set => Poner(ref _textoProcesador, value); }

    public string TextoRam { get => _textoRam; private set => Poner(ref _textoRam, value); }

    public string TextoRamUso { get => _textoRamUso; private set => Poner(ref _textoRamUso, value); }

    /// <summary>De 0 a 100: cuánta memoria RAM está en uso ahora.</summary>
    public double PorcentajeRam { get => _porcentajeRam; private set => Poner(ref _porcentajeRam, value); }

    public string TextoDisco { get => _textoDisco; private set => Poner(ref _textoDisco, value); }

    public string TextoTipoEquipo { get => _textoTipoEquipo; private set => Poner(ref _textoTipoEquipo, value); }

    public WpfUi.SymbolRegular IconoTipoEquipo { get => _iconoTipoEquipo; private set => Poner(ref _iconoTipoEquipo, value); }

    /// <summary>En Windows 10 o en Windows Server se puede mirar y simular, pero no se cambia nada.</summary>
    public bool NoEsWindows11 { get => _noEsWindows11; private set => Poner(ref _noEsWindows11, value); }

    /// <summary>El permiso de administrador lo ha dado otra cuenta: los ajustes personales van a la persona que usa el equipo.</summary>
    public bool HayOtraCuenta { get => _hayOtraCuenta; private set => Poner(ref _hayOtraCuenta, value); }

    public string TextoOtraCuenta { get => _textoOtraCuenta; private set => Poner(ref _textoOtraCuenta, value); }

    /// <summary>La carpeta de datos no se puede usar: sin ella no hay copia para deshacer, así que no se cambia nada.</summary>
    public bool HayProblemaCarpeta => TextoProblemaCarpeta.Length > 0;

    public string TextoProblemaCarpeta { get; }

    /// <summary>Lee los datos del equipo. Nunca termina con error: si algo falla, se explica en la página.</summary>
    public async Task CargarAsync()
    {
        EstaCargando = true;
        HayError = false;
        try
        {
            DatosDeInicio datos = await MotorUi.EnColaAsync(() => LeerDatos());
            Mostrar(datos);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("No se han podido leer los datos del equipo: " + error);
            TextoError = error.Message;
            HayError = true;
        }
        finally
        {
            EstaCargando = false;
            Comando.Revisar();
        }
    }

    /// <summary>En el hilo del motor: lee Windows, la memoria y la cuenta, y lo apunta en el registro de actividad.</summary>
    private static DatosDeInicio LeerDatos()
    {
        Equipo equipo = Equipo.Analizar();
        Modulo1Diagnostico.AnotarAnalisis(equipo);
        string? cuenta = null;
        bool mismaCuenta = true;
        try
        {
            cuenta = Sesion.Actual.Nombre;
            mismaCuenta = Sesion.Actual.EsLaMismaCuenta;
        }
        catch (SystemException)
        {
            // No se ha podido saber quién usa el equipo: no se enseña el aviso de la otra cuenta.
        }
        return new DatosDeInicio(equipo, UsoMemoria.Leer(), Modulo1Diagnostico.TextoWindows(equipo), cuenta, mismaCuenta);
    }

    private void Mostrar(DatosDeInicio datos)
    {
        Equipo equipo = datos.Equipo;
        TextoWindows = datos.TextoWindows;
        TextoProcesador = equipo.Hilos > 0 ? $"{equipo.Procesador} ({equipo.Hilos} hilos)" : equipo.Procesador;
        TextoRam = $"{equipo.RamInstaladaGb:0.#} GB instalados";
        TextoRamUso = datos.Memoria.TotalGb > 0
            ? $"{datos.Memoria.Porcentaje} % en uso ({datos.Memoria.LibreGb:0.#} GB libres)"
            : "No se ha podido leer cuánta está en uso.";
        PorcentajeRam = Math.Clamp(datos.Memoria.Porcentaje, 0, 100);
        TextoDisco = equipo.Disco switch
        {
            TipoDisco.Ssd => "SSD (rápido, sin piezas móviles)",
            TipoDisco.Hdd => "HDD (con plato giratorio)",
            _ => "No se ha podido saber",
        };
        TextoTipoEquipo = equipo.TieneBateria ? "Portátil (con batería)" : "De mesa (sin batería)";
        IconoTipoEquipo = equipo.TieneBateria ? WpfUi.SymbolRegular.Laptop24 : WpfUi.SymbolRegular.Desktop24;
        NoEsWindows11 = !equipo.EsWindows11;
        HayOtraCuenta = datos.Cuenta is not null && !datos.MismaCuenta;
        TextoOtraCuenta = datos.Cuenta is null ? "" : $"Los ajustes personales se aplicarán a {datos.Cuenta}.";
        _equipo = equipo;
        HayDatos = true;
    }

    private bool PuedeAbrirPerfil() => _equipo is not null && !MotorUi.Ocupado;

    /// <summary>La misma operación que las opciones 1 y 2 del menú de la consola, en la ventana de operación.</summary>
    private async Task AbrirPerfilAsync(string titulo, Perfil perfil)
    {
        Equipo? equipo = _equipo;
        if (equipo is null || VentanaPrincipal.Actual is not { } principal) return;
        await VentanaOperacion.MostrarAsync(
            principal,
            titulo,
            () => Motor.Ejecutar(titulo, Catalogo.DelPerfil(perfil, equipo), Catalogo.Limpiezas(equipo), equipo));
    }
}
