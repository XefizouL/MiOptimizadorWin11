using System.ComponentModel;
using System.Globalization;
using System.IO;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Paginas;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Los datos de la página de inicio: cómo es el equipo, su copia de seguridad, su seguridad y los dos perfiles
/// recomendados. Solo lee: los cambios van siempre por la ventana de operación, con su vista previa.
/// </summary>
public sealed class PaginaInicioModelo : Observable
{
    // Los mismos títulos que las operaciones del motor (Operaciones.PerfilSeguro y PerfilGaming). La operación se crea
    // dentro del trabajo del motor, así que su nombre hay que saberlo antes.
    private const string TituloSeguro = "PERFIL SEGURO RECOMENDADO";
    private const string TituloGaming = "PERFIL GAMING / BAJA LATENCIA";

    private const string Leyendo = "Leyendo…";
    private const string SinLeer = "No se ha podido leer";
    private const string ParaQueSirveLaCopia = "Guarda cómo estaba cada ajuste antes de cambiarlo, para poder deshacerlo.";

    /// <summary>La autoprueba espera 90 s por página: Cargando termina antes, y lo que falte se enseña cuando llegue.</summary>
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(75);

    /// <summary>Números en español (coma decimal), aunque Windows esté en otro idioma.</summary>
    private static readonly NumberFormatInfo Numeros = FormatoEspanol();

    /// <summary>Lo que se lee en el hilo del motor al abrir la página.</summary>
    private sealed record DatosDeInicio(string TextoWindows, string? Motivo, string? Cuenta, bool MismaCuenta);

    /// <summary>La copia de seguridad y lo que ha cambiado desde que se aplicó, leídos en el hilo del motor.</summary>
    private sealed record DatosDeRespaldo(ResumenRespaldo Resumen, int AjustesCambiados, string? ProblemaRevision,
        bool CopiaInutilizable);

    private Equipo? _equipo;
    private bool _escuchandoVentana;
    private int _versionRespaldo;
    private int _versionMemoria;
    private int _versionSeguridad;

    private bool _estaCargando = true;
    private bool _hayError;
    private string _textoError = "";
    private bool _hayMotivo;
    private string _textoMotivo = "";
    private bool _hayOtraCuenta;
    private string _textoOtraCuenta = "";
    private bool _hayAjustesCambiados;
    private string _tituloAjustesCambiados = "";
    private bool _hayProblemaRevision;
    private string _tituloProblemaRevision = "";
    private string _textoProblemaRevision = "";

    private string _textoWindows = Leyendo;
    private string _textoTipoEquipo = Leyendo;
    private string _detalleTipoEquipo = "";
    private WpfUi.SymbolRegular _iconoTipoEquipo = WpfUi.SymbolRegular.Desktop24;
    private string _textoProcesador = "";
    private string _textoRam = Leyendo;
    private string _textoRamUso = "";
    private double _porcentajeRam;
    private bool _hayUsoRam;
    private string _textoDisco = Leyendo;
    private string _detalleDisco = "";
    private string _textoRespaldo = Leyendo;
    private string _detalleRespaldo = "";
    private string _significadoRespaldo = ParaQueSirveLaCopia;
    private string _nivelRespaldo = "SinDatos";
    private bool _seguridadCalculando = true;
    private string _textoPuntuacion = "Calculando…";
    private string _detalleSeguridad = "Revisando cómo está protegido el equipo. Solo mira: no cambia nada.";
    private string _nivelSeguridad = "SinDatos";
    private bool _hayRecuento;
    private string _textoVerdes = "";
    private string _textoAmarillos = "";
    private string _textoRojos = "";
    private bool _haySinComprobar;
    private string _textoSinComprobar = "";
    private string _resumenSeguridad = "Seguridad: calculando.";
    private string _textoPerfilSeguridad = "";

    public PaginaInicioModelo()
    {
        PerfilSeguro = new ComandoAsync(() => AbrirPerfilAsync(gaming: false), PuedeAbrirPerfil);
        PerfilGaming = new ComandoAsync(() => AbrirPerfilAsync(gaming: true), PuedeAbrirPerfil);
        VerSeguridad = new Comando(() => Navegar(typeof(PaginaSeguridad)));
        IrARevisar = new Comando(() =>
        {
            Navegar(typeof(PaginaMedirYRevisar));
            // Directamente a «¿Ha cambiado algo?», no al principio de la página.
            (RegistroDePaginas.Buscar(typeof(PaginaMedirYRevisar)) as PaginaMedirYRevisar)?.IrARevision();
        });
        TextoProblemaCarpeta = App.ProblemaCarpeta ?? "";
        UltimaAuditoria.Actualizada += AlActualizarseLaAuditoria;
        Novedades.EquipoCambiado += AlCambiarElEquipo;
        EscucharVentana();
    }

    // ----- Botones -----

    /// <summary>Opción 1 de la consola: vista previa del perfil Seguro y, solo si la persona dice que sí, los cambios.</summary>
    public ComandoAsync PerfilSeguro { get; }

    /// <summary>Opción 2 de la consola: el perfil Gaming, que incluye el Seguro.</summary>
    public ComandoAsync PerfilGaming { get; }

    /// <summary>Abre la página Seguridad, con el informe entero.</summary>
    public Comando VerSeguridad { get; }

    /// <summary>Abre «Medir y revisar», donde está la opción U: ver lo que ha cambiado y volver a ponerlo.</summary>
    public Comando IrARevisar { get; }

    // ----- Simulación -----

    /// <summary>El interruptor de simulación de arriba. Solo se lee: esta página nunca lo cambia.</summary>
    public bool Simulacion => Motor.Simulacion;

    public string TextoSimulacion => Motor.Simulacion
        ? "La simulación está encendida: puedes abrir los perfiles y ver todo lo que harían, pero no se cambiará nada."
        : "Con el interruptor «Modo simulación» de arriba puedes verlo todo sin cambiar nada en Windows.";

    // ----- Estado de la página y avisos -----

    public bool EstaCargando { get => _estaCargando; private set => Poner(ref _estaCargando, value); }

    public bool HayError { get => _hayError; private set => Poner(ref _hayError, value); }

    public string TextoError { get => _textoError; private set => Poner(ref _textoError, value); }

    /// <summary>La carpeta de datos no se puede usar: sin ella no hay copia para deshacer, así que no se cambia nada.</summary>
    public bool HayProblemaCarpeta => TextoProblemaCarpeta.Length > 0;

    public string TextoProblemaCarpeta { get; }

    /// <summary>Por qué no se cambia nada en este equipo (por ejemplo, porque no es Windows 11).</summary>
    public bool HayMotivo { get => _hayMotivo; private set => Poner(ref _hayMotivo, value); }

    public string TextoMotivo { get => _textoMotivo; private set => Poner(ref _textoMotivo, value); }

    /// <summary>El permiso de administrador lo ha dado otra cuenta: los ajustes personales van a la persona que usa el equipo.</summary>
    public bool HayOtraCuenta { get => _hayOtraCuenta; private set => Poner(ref _hayOtraCuenta, value); }

    public string TextoOtraCuenta { get => _textoOtraCuenta; private set => Poner(ref _textoOtraCuenta, value); }

    /// <summary>Algún ajuste aplicado ya no está como se dejó (suele ser por una actualización de Windows).</summary>
    public bool HayAjustesCambiados { get => _hayAjustesCambiados; private set => Poner(ref _hayAjustesCambiados, value); }

    public string TituloAjustesCambiados { get => _tituloAjustesCambiados; private set => Poner(ref _tituloAjustesCambiados, value); }

    /// <summary>No se ha podido comparar con la copia de seguridad (por ejemplo, porque es de otro equipo).</summary>
    public bool HayProblemaRevision { get => _hayProblemaRevision; private set => Poner(ref _hayProblemaRevision, value); }

    public string TituloProblemaRevision { get => _tituloProblemaRevision; private set => Poner(ref _tituloProblemaRevision, value); }

    public string TextoProblemaRevision { get => _textoProblemaRevision; private set => Poner(ref _textoProblemaRevision, value); }

    // ----- Tarjetas -----

    public string TextoWindows { get => _textoWindows; private set => Poner(ref _textoWindows, value); }

    public string TextoTipoEquipo { get => _textoTipoEquipo; private set => Poner(ref _textoTipoEquipo, value); }

    public string DetalleTipoEquipo { get => _detalleTipoEquipo; private set => Poner(ref _detalleTipoEquipo, value); }

    public WpfUi.SymbolRegular IconoTipoEquipo { get => _iconoTipoEquipo; private set => Poner(ref _iconoTipoEquipo, value); }

    public string TextoProcesador { get => _textoProcesador; private set => Poner(ref _textoProcesador, value); }

    public string TextoRam { get => _textoRam; private set => Poner(ref _textoRam, value); }

    public string TextoRamUso { get => _textoRamUso; private set => Poner(ref _textoRamUso, value); }

    /// <summary>De 0 a 100: cuánta memoria RAM está en uso ahora.</summary>
    public double PorcentajeRam { get => _porcentajeRam; private set => Poner(ref _porcentajeRam, value); }

    public bool HayUsoRam { get => _hayUsoRam; private set => Poner(ref _hayUsoRam, value); }

    public string TextoDisco { get => _textoDisco; private set => Poner(ref _textoDisco, value); }

    public string DetalleDisco { get => _detalleDisco; private set => Poner(ref _detalleDisco, value); }

    public string TextoRespaldo { get => _textoRespaldo; private set => Poner(ref _textoRespaldo, value); }

    public string DetalleRespaldo { get => _detalleRespaldo; private set => Poner(ref _detalleRespaldo, value); }

    /// <summary>Qué significa el estado de la copia, en una frase.</summary>
    public string SignificadoRespaldo { get => _significadoRespaldo; private set => Poner(ref _significadoRespaldo, value); }

    /// <summary>"Verde", "Amarillo" o "SinDatos": el color del punto de la tarjeta.</summary>
    public string NivelRespaldo { get => _nivelRespaldo; private set => Poner(ref _nivelRespaldo, value); }

    public bool SeguridadCalculando { get => _seguridadCalculando; private set => Poner(ref _seguridadCalculando, value); }

    /// <summary>«72 de 100», «Sin calificar», «Calculando…» o «No se ha podido revisar».</summary>
    public string TextoPuntuacion { get => _textoPuntuacion; private set => Poner(ref _textoPuntuacion, value); }

    public string DetalleSeguridad { get => _detalleSeguridad; private set => Poner(ref _detalleSeguridad, value); }

    /// <summary>"Verde", "Amarillo", "Rojo" o "SinDatos": el color y el dibujo del escudo.</summary>
    public string NivelSeguridad { get => _nivelSeguridad; private set => Poner(ref _nivelSeguridad, value); }

    public bool HayRecuento { get => _hayRecuento; private set => Poner(ref _hayRecuento, value); }

    public string TextoVerdes { get => _textoVerdes; private set => Poner(ref _textoVerdes, value); }

    public string TextoAmarillos { get => _textoAmarillos; private set => Poner(ref _textoAmarillos, value); }

    public string TextoRojos { get => _textoRojos; private set => Poner(ref _textoRojos, value); }

    public bool HaySinComprobar { get => _haySinComprobar; private set => Poner(ref _haySinComprobar, value); }

    public string TextoSinComprobar { get => _textoSinComprobar; private set => Poner(ref _textoSinComprobar, value); }

    /// <summary>La puntuación con el mismo texto que la consola, para quien usa un lector de pantalla.</summary>
    public string ResumenSeguridad { get => _resumenSeguridad; private set => Poner(ref _resumenSeguridad, value); }

    /// <summary>Con qué perfil (las tres preguntas) se ha hecho la revisión; se cambia en la página Seguridad.</summary>
    public string TextoPerfilSeguridad
    {
        get => _textoPerfilSeguridad;
        private set
        {
            if (Poner(ref _textoPerfilSeguridad, value)) Avisar(nameof(HayPerfilSeguridad));
        }
    }

    public bool HayPerfilSeguridad => TextoPerfilSeguridad.Length > 0;

    // ----- Carga -----

    /// <summary>
    /// Lee los datos de la página. Nunca termina con error: si algo falla, se explica en la página. Si algo tarda
    /// demasiado, termina igual y ese dato se enseña cuando llegue.
    /// </summary>
    public async Task CargarAsync()
    {
        try
        {
            Task carga = CargarTodoAsync();
            if (await Task.WhenAny(carga, Task.Delay(EsperaMaxima)) != carga)
                Bitacora.Escribir("Inicio: algunos datos tardan más de lo normal; se enseñarán cuando lleguen.");
        }
        catch (Exception error)
        {
            // No debería pasar (CargarTodoAsync no deja escapar errores), pero Cargando nunca termina con error.
            Bitacora.Escribir("Inicio: error inesperado al cargar: " + error);
        }
    }

    /// <summary>Lo llama la página cada vez que se enseña: pone al día la RAM y el texto de la simulación.</summary>
    public void AlMostrarse()
    {
        EscucharVentana();
        Avisar(nameof(Simulacion));
        Avisar(nameof(TextoSimulacion));
        if (!EstaCargando) _ = LeerMemoriaAsync();
    }

    private async Task CargarTodoAsync()
    {
        // La seguridad y la memoria no pasan por el motor: van a la vez que lo demás.
        Task seguridad = CargarSeguridadAsync();
        Task memoria = LeerMemoriaAsync();
        try
        {
            Equipo equipo = await DatosDelEquipo.ObtenerAsync();
            DatosDeInicio datos = await MotorUi.EnColaAsync(() => LeerDatos(equipo));
            Mostrar(equipo, datos);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Inicio: no se han podido leer los datos del equipo: " + error);
            MostrarError(error.Message);
        }
        finally
        {
            EstaCargando = false;
            Comando.Revisar();
        }
        await RecargarRespaldoAsync();
        await memoria;
        await seguridad;
    }

    /// <summary>En el hilo del motor: el texto de Windows, si se puede cambiar algo aquí y de quién es la sesión.</summary>
    private static DatosDeInicio LeerDatos(Equipo equipo)
    {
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
        return new DatosDeInicio(Modulo1Diagnostico.TextoWindows(equipo), Motor.MotivoParaNoCambiar(equipo), cuenta, mismaCuenta);
    }

    private void Mostrar(Equipo equipo, DatosDeInicio datos)
    {
        TextoWindows = datos.TextoWindows;

        if (equipo.TieneBateria && equipo.ModernStandby)
        {
            TextoTipoEquipo = "Portátil con espera moderna (S0)";
            DetalleTipoEquipo = "Espera moderna: en reposo sigue conectado a internet, como un móvil.";
        }
        else
        {
            TextoTipoEquipo = equipo.TieneBateria ? "Portátil" : "De escritorio";
            DetalleTipoEquipo = "";
        }
        IconoTipoEquipo = equipo.TieneBateria ? WpfUi.SymbolRegular.Laptop24 : WpfUi.SymbolRegular.Desktop24;
        string procesador = equipo.Procesador.Trim();
        TextoProcesador = procesador.Length == 0
            ? "Procesador: no se ha podido leer"
            : equipo.Hilos > 0 ? $"Procesador: {procesador} ({equipo.Hilos} hilos)" : "Procesador: " + procesador;

        TextoRam = equipo.RamInstaladaGb > 0 ? Gb(equipo.RamInstaladaGb) + " instalados" : SinLeer;

        (TextoDisco, DetalleDisco) = equipo.Disco switch
        {
            TipoDisco.Ssd => ("SSD", "Rápido y sin piezas móviles."),
            TipoDisco.Hdd => ("HDD", "Disco de plato giratorio: más lento que un SSD."),
            _ => ("No se ha podido saber", "Windows no ha dicho de qué tipo es."),
        };

        // La carpeta de datos tiene su propio aviso: aquí solo va el otro motivo (que no es Windows 11).
        HayMotivo = datos.Motivo is not null && datos.Motivo != App.ProblemaCarpeta;
        TextoMotivo = datos.Motivo ?? "";
        HayOtraCuenta = datos.Cuenta is not null && !datos.MismaCuenta;
        TextoOtraCuenta = datos.Cuenta is null ? "" : $"Los ajustes personales se aplicarán a {datos.Cuenta}.";
        _equipo = equipo;
    }

    private void MostrarError(string mensaje)
    {
        TextoError = mensaje;
        HayError = true;
        TextoWindows = SinLeer;
        TextoTipoEquipo = SinLeer;
        DetalleTipoEquipo = "";
        TextoProcesador = "";
        TextoRam = SinLeer;
        TextoDisco = SinLeer;
        DetalleDisco = "";
    }

    // ----- Memoria RAM -----

    /// <summary>Cuánta RAM hay en uso ahora. Es una lectura rápida que no cambia nada: no hace falta esperar al motor.</summary>
    private async Task LeerMemoriaAsync()
    {
        int version = ++_versionMemoria;
        try
        {
            UsoMemoria uso = await Task.Run(() => UsoMemoria.Leer());
            if (version == _versionMemoria) MostrarMemoria(uso);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Inicio: no se ha podido leer la memoria en uso: " + error.Message);
            if (version == _versionMemoria) MostrarMemoria(new UsoMemoria(0, 0, 0));
        }
    }

    private void MostrarMemoria(UsoMemoria uso)
    {
        if (uso.TotalGb <= 0)
        {
            HayUsoRam = false;
            PorcentajeRam = 0;
            TextoRamUso = "No se ha podido leer cuánta está en uso.";
            return;
        }
        double enUso = Math.Max(0, uso.TotalGb - uso.LibreGb);
        PorcentajeRam = Math.Clamp(uso.Porcentaje, 0, 100);
        TextoRamUso = $"En uso: {Gb(enUso)} ({uso.Porcentaje} %) · Libre: {Gb(uso.LibreGb)}";
        HayUsoRam = true;
    }

    // ----- Copia de seguridad y revisión (opción U) -----

    /// <summary>Lee la copia de seguridad y compara cada ajuste aplicado con cómo está ahora. Nunca deja escapar errores.</summary>
    private async Task RecargarRespaldoAsync()
    {
        int version = ++_versionRespaldo;
        Equipo? equipo = _equipo;
        try
        {
            DatosDeRespaldo datos = await MotorUi.EnColaAsync(() => LeerRespaldo(equipo));
            if (version == _versionRespaldo) MostrarRespaldo(datos);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Inicio: no se ha podido leer la copia de seguridad: " + error);
            if (version != _versionRespaldo) return;
            TextoRespaldo = SinLeer;
            DetalleRespaldo = error.Message;
            SignificadoRespaldo = ParaQueSirveLaCopia;
            NivelRespaldo = "SinDatos";
            HayAjustesCambiados = false;
            HayProblemaRevision = false;
        }
    }

    /// <summary>En el hilo del motor. Sin equipo leído solo se mira la copia: la comparación necesita el equipo.</summary>
    private static DatosDeRespaldo LeerRespaldo(Equipo? equipo)
    {
        ResumenRespaldo resumen = Respaldo.Resumir();
        int ajustes = 0;
        string? problema = null;
        bool inutilizable = false;
        if (equipo is not null)
        {
            try
            {
                // null si no hay copia o si la carpeta de datos no es de fiar (eso ya lo cuentan la tarjeta y su aviso).
                if (Revision.Revisar(equipo) is { } informe && informe.Perdidos.Count > 0)
                {
                    // Se cuentan ajustes, como los agrupa la opción U: un ajuste puede tener varios cambios.
                    ajustes = Revision.Describir(informe).Select(perdido => perdido.Titulo).Distinct(StringComparer.Ordinal).Count();
                }
            }
            catch (RespaldoInutilizableException e)
            {
                problema = e.Message;
                inutilizable = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
                                          or InvalidOperationException)
            {
                Bitacora.Escribir("Inicio: no se ha podido comparar con la copia de seguridad: " + e);
                problema = e.Message;
            }
        }
        return new DatosDeRespaldo(resumen, ajustes, problema, inutilizable);
    }

    private void MostrarRespaldo(DatosDeRespaldo datos)
    {
        ResumenRespaldo resumen = datos.Resumen;

        HayAjustesCambiados = datos.AjustesCambiados > 0;
        TituloAjustesCambiados = datos.AjustesCambiados == 1
            ? "Hay 1 ajuste que ya no está como lo dejaste."
            : $"Hay {datos.AjustesCambiados} ajustes que ya no están como los dejaste.";

        HayProblemaRevision = datos.ProblemaRevision is not null;
        TituloProblemaRevision = datos.CopiaInutilizable
            ? "La copia de seguridad no se puede usar."
            : "No se ha podido comparar con la copia de seguridad.";
        TextoProblemaRevision = datos.ProblemaRevision ?? "";

        if (resumen.Problema is string problema)
        {
            // Si el motivo ya está en un aviso de arriba, no se repite aquí.
            bool yaAvisado = problema == App.ProblemaCarpeta || problema == datos.ProblemaRevision;
            TextoRespaldo = "No se puede usar";
            DetalleRespaldo = yaAvisado ? "El motivo está en el aviso de arriba." : problema;
            SignificadoRespaldo = "Mientras no se pueda usar, el programa no cambia nada: no podría deshacerlo.";
            NivelRespaldo = "Amarillo";
        }
        else if (!resumen.Existe)
        {
            TextoRespaldo = "Todavía no hay copia";
            DetalleRespaldo = "Se crea sola la primera vez que apliques algo.";
            SignificadoRespaldo = ParaQueSirveLaCopia;
            NivelRespaldo = "SinDatos";
        }
        else
        {
            TextoRespaldo = resumen.Creado is DateTime creado
                ? "Creada el " + (creado.Kind == DateTimeKind.Utc ? creado.ToLocalTime() : creado)
                    .ToString("dd/MM/yyyy 'a las' HH:mm", CultureInfo.InvariantCulture)
                : "Hay copia";
            DetalleRespaldo = resumen.Entradas switch
            {
                0 => "Todavía no guarda ningún ajuste.",
                1 => "Guarda 1 ajuste.",
                _ => $"Guarda {resumen.Entradas} ajustes.",
            };
            SignificadoRespaldo = "Es cómo estaba cada ajuste antes del primer cambio: con ella puedes deshacerlos cuando quieras.";
            NivelRespaldo = "Verde";
        }
    }

    // ----- Seguridad -----

    /// <summary>La puntuación de la última revisión de seguridad (la misma que usa la página Seguridad).</summary>
    private async Task CargarSeguridadAsync()
    {
        int version = ++_versionSeguridad;
        try
        {
            InformeSeguridad informe = await UltimaAuditoria.ObtenerAsync();
            if (version == _versionSeguridad) MostrarSeguridad(informe);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Inicio: no se ha podido revisar la seguridad: " + error.Message);
            if (version != _versionSeguridad) return;
            SeguridadCalculando = false;
            TextoPuntuacion = "No se ha podido revisar";
            DetalleSeguridad = "Puedes repetir la revisión en la página Seguridad.";
            NivelSeguridad = "SinDatos";
            HayRecuento = false;
            ResumenSeguridad = "Seguridad: no se ha podido revisar.";
        }
    }

    private void MostrarSeguridad(InformeSeguridad informe)
    {
        SeguridadCalculando = false;
        TextoPuntuacion = informe.Puntuacion is int puntos ? $"{puntos} de 100" : "Sin calificar";
        DetalleSeguridad = "";
        // El escudo enseña lo peor que se ha encontrado.
        NivelSeguridad = informe.Rojos > 0 ? "Rojo"
            : informe.Amarillos > 0 ? "Amarillo"
            : informe.Verdes > 0 ? "Verde"
            : "SinDatos";
        TextoVerdes = $"{informe.Verdes} bien";
        TextoAmarillos = $"{informe.Amarillos} a revisar";
        TextoRojos = $"{informe.Rojos} con riesgo";
        HaySinComprobar = informe.SinComprobar > 0;
        TextoSinComprobar = $"{informe.SinComprobar} sin poder comprobar";
        HayRecuento = true;
        ResumenSeguridad = "Seguridad: " + informe.TextoPuntuacion();
        TextoPerfilSeguridad = informe.Perfil is PerfilEquipo perfil
            ? "Perfil: " + perfil.Describir() + (perfil.Elegido ? "." : " (propuesto: contesta las 3 preguntas en «Ver detalles»).")
            : "";
    }

    // ----- Avisos de fuera -----

    private void AlActualizarseLaAuditoria(object? sender, EventArgs e) => _ = CargarSeguridadAsync();

    /// <summary>Después de una operación: la copia, el aviso de lo que ha cambiado y la RAM pueden ser otros.</summary>
    private void AlCambiarElEquipo(object? sender, EventArgs e)
    {
        _ = RecargarRespaldoAsync();
        _ = LeerMemoriaAsync();
    }

    /// <summary>Escucha el interruptor de simulación de la ventana principal, para cambiar el texto de la página.</summary>
    private void EscucharVentana()
    {
        if (_escuchandoVentana || VentanaPrincipal.Actual is not { } principal) return;
        principal.Modelo.PropertyChanged += AlCambiarLaVentana;
        _escuchandoVentana = true;
    }

    private void AlCambiarLaVentana(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(VentanaPrincipalModelo.Simulacion))
        {
            Avisar(nameof(Simulacion));
            Avisar(nameof(TextoSimulacion));
        }
    }

    // ----- Acciones -----

    private bool PuedeAbrirPerfil() => _equipo is not null && !MotorUi.Ocupado;

    /// <summary>
    /// La misma operación que las opciones 1 y 2 de la consola, en la ventana de operación: primero la vista previa y
    /// solo después, si la persona dice que sí, los cambios (con su copia de seguridad y su punto de restauración).
    /// </summary>
    private async Task AbrirPerfilAsync(bool gaming)
    {
        if (_equipo is not { } equipo || VentanaPrincipal.Actual is not { } principal) return;
        string titulo = gaming ? TituloGaming : TituloSeguro;
        try
        {
            await VentanaOperacion.MostrarPlanAsync(principal, titulo, () =>
            {
                // Se crea aquí, en el hilo del motor: cada uso necesita listas nuevas.
                Operacion operacion = gaming ? Operaciones.PerfilGaming(equipo) : Operaciones.PerfilSeguro(equipo);
                return Motor.Preparar(operacion.Nombre, operacion.Ajustes, operacion.Acciones, equipo);
            });
        }
        catch (Exception error)
        {
            Bitacora.Escribir($"Inicio: no se ha podido abrir «{titulo}»: {error}");
            ServiciosUi.Avisar("No se ha podido abrir el perfil", error.Message, WpfUi.ControlAppearance.Danger,
                WpfUi.SymbolRegular.ErrorCircle24);
        }
    }

    private static void Navegar(Type pagina)
    {
        try
        {
            VentanaPrincipal.Actual?.Navegar(pagina);
        }
        catch (Exception error)
        {
            Bitacora.Escribir($"Inicio: no se ha podido abrir la página {pagina.Name}: {error}");
            ServiciosUi.Avisar("No se ha podido abrir esa página", error.Message, WpfUi.ControlAppearance.Caution,
                WpfUi.SymbolRegular.Warning24);
        }
    }

    // ----- Formato -----

    private static string Gb(double valor) => valor.ToString("0.#", Numeros) + " GB";

    private static NumberFormatInfo FormatoEspanol()
    {
        try
        {
            return CultureInfo.GetCultureInfo("es-ES").NumberFormat;
        }
        catch (CultureNotFoundException)
        {
            // Sin los datos de idiomas (modo invariante de .NET): los mismos separadores, puestos a mano.
            var formato = (NumberFormatInfo)NumberFormatInfo.InvariantInfo.Clone();
            formato.NumberDecimalSeparator = ",";
            formato.NumberGroupSeparator = ".";
            return NumberFormatInfo.ReadOnly(formato);
        }
    }
}
