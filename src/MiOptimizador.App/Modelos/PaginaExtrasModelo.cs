using System.Collections.ObjectModel;
using System.ComponentModel;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Los datos de la página Extras: parpadeos de pantalla (MPO, opción P de la consola), las apps que se pueden volver a
/// instalar desde Microsoft Store (opción T) y la seguridad basada en virtualización (opción V). Solo lee: MPO se
/// cambia en la ventana de operación, y las otras dos solo abren páginas, con los permisos normales de la persona.
/// </summary>
public sealed class PaginaExtrasModelo : Observable
{
    private const string DireccionAislamiento = "windowsdefender://coreisolation";

    /// <summary>El mismo texto que usa el motor cuando no ha podido leer VBS o la Integridad de memoria.</summary>
    private const string SinLeer = "no se ha podido leer";

    private const string Leyendo = "Leyendo…";

    /// <summary>La autoprueba espera 90 s por página: Cargando termina antes, y lo que falte se enseña cuando llegue.</summary>
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(75);

    /// <summary>Los textos de una opción de MPO, leídos en el hilo del motor.</summary>
    private sealed record TextosOpcion(string Titulo, string Ganas, string Pierdes, bool Reinicio);

    /// <summary>Lo que no cambia mientras el programa está abierto.</summary>
    private sealed record DatosFijos(IReadOnlyList<TextosOpcion> Opciones, IReadOnlyList<AppOpcional> Apps,
        string TextoVbs, int EstadoVbs, string TextoIntegridad, bool? Integridad, IReadOnlyList<SeccionVbs> Secciones);

    /// <summary>Cómo está MPO ahora: la opción que está puesta (o null si es otra combinación) y los dos valores.</summary>
    private sealed record EstadoMpo(int? Puesta, string? TituloPuesta, IReadOnlyList<string> Valores);

    private Equipo? _equipo;
    private bool _escuchandoVentana;
    private bool _visible;
    private bool _tiendaCaducada;
    private int _versionMpo;
    private int _versionTienda;

    private bool _estaCargando = true;
    private bool _hayError;
    private string _textoError = "";
    private string _textoEstadoMpo = Leyendo;
    private string _nivelEstadoMpo = "SinDatos";
    private bool _buscandoApps = true;
    private string _textoEstadoTienda = "Mirando cuáles tienes…";
    private string _nivelEstadoTienda = "SinDatos";
    private string _textoVbs = Leyendo;
    private string _nivelVbs = "SinDatos";
    private string _textoIntegridad = Leyendo;
    private string _nivelIntegridad = "SinDatos";

    public PaginaExtrasModelo()
    {
        AbrirAislamiento = new ComandoAsync(AbrirAislamientoAsync);
        Novedades.EquipoCambiado += AlCambiarElEquipo;
        EscucharVentana();
    }

    // ----- General -----

    public bool EstaCargando { get => _estaCargando; private set => Poner(ref _estaCargando, value); }

    public bool HayError { get => _hayError; private set => Poner(ref _hayError, value); }

    public string TextoError { get => _textoError; private set => Poner(ref _textoError, value); }

    /// <summary>El interruptor de simulación de arriba. Solo se lee: esta página nunca lo cambia.</summary>
    public bool Simulacion => Motor.Simulacion;

    // ----- Parpadeos (MPO), opción P -----

    /// <summary>Las tres soluciones, en el orden del submenú P de la consola.</summary>
    public ObservableCollection<ExtrasOpcionMpo> OpcionesMpo { get; } = new();

    /// <summary>Los dos valores del Registro tal cual, como «Cómo está ahora» en la consola.</summary>
    public ObservableCollection<string> ValoresMpo { get; } = new();

    public string TextoEstadoMpo { get => _textoEstadoMpo; private set => Poner(ref _textoEstadoMpo, value); }

    /// <summary>"Verde" (como viene de fábrica), "Info" (una de las soluciones), "Amarillo" (otra combinación) o "SinDatos".</summary>
    public string NivelEstadoMpo { get => _nivelEstadoMpo; private set => Poner(ref _nivelEstadoMpo, value); }

    // ----- Microsoft Store, opción T -----

    /// <summary>Las apps de la opción T, en el mismo orden que en la consola.</summary>
    public ObservableCollection<ExtrasAppTienda> AppsTienda { get; } = new();

    /// <summary>true mientras se mira cuáles tiene la persona (usa PowerShell y tarda unos segundos).</summary>
    public bool BuscandoApps { get => _buscandoApps; private set => Poner(ref _buscandoApps, value); }

    public string TextoEstadoTienda { get => _textoEstadoTienda; private set => Poner(ref _textoEstadoTienda, value); }

    /// <summary>"Verde" (las tienes todas), "Info" (falta alguna) o "SinDatos" (no se sabe).</summary>
    public string NivelEstadoTienda { get => _nivelEstadoTienda; private set => Poner(ref _nivelEstadoTienda, value); }

    // ----- VBS e Integridad de memoria, opción V -----

    /// <summary>Con el mismo texto que la consola: «en marcha», «desactivada»…</summary>
    public string TextoVbs { get => _textoVbs; private set => Poner(ref _textoVbs, value); }

    public string NivelVbs { get => _nivelVbs; private set => Poner(ref _nivelVbs, value); }

    /// <summary>Con el mismo texto que la consola: «activada», «desactivada» o «no se ha podido leer».</summary>
    public string TextoIntegridad { get => _textoIntegridad; private set => Poner(ref _textoIntegridad, value); }

    public string NivelIntegridad { get => _nivelIntegridad; private set => Poner(ref _nivelIntegridad, value); }

    /// <summary>La explicación de la opción V, por apartados.</summary>
    public ObservableCollection<ExtrasSeccionVbs> SeccionesVbs { get; } = new();

    /// <summary>Abre Seguridad de Windows en «Aislamiento del núcleo», con los permisos normales de la persona.</summary>
    public ComandoAsync AbrirAislamiento { get; }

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
                Bitacora.Escribir("Extras: algunos datos tardan más de lo normal; se enseñarán cuando lleguen.");
        }
        catch (Exception error)
        {
            // No debería pasar (CargarTodoAsync no deja escapar errores), pero Cargando nunca termina con error.
            Bitacora.Escribir("Extras: error inesperado al cargar: " + error);
        }
    }

    /// <summary>
    /// Lo llama la página al enseñarse (true) y al dejar de verse (false). Las apps se vuelven a buscar solo si la
    /// página se ve, porque usa PowerShell y tarda.
    /// </summary>
    public void CambiarVisible(bool visible)
    {
        _visible = visible;
        if (!visible) return;
        EscucharVentana();
        Avisar(nameof(Simulacion));
        if (_tiendaCaducada && !BuscandoApps) _ = BuscarAppsAsync();
    }

    private async Task CargarTodoAsync()
    {
        Equipo? equipo = null;
        try
        {
            equipo = await DatosDelEquipo.ObtenerAsync();
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Extras: no se han podido leer los datos del equipo: " + error);
            TextoError = error.Message;
            HayError = true;
        }
        _equipo = equipo;

        try
        {
            DatosFijos datos = await MotorUi.EnColaAsync(() => LeerDatosFijos(equipo));
            MostrarDatosFijos(datos);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Extras: no se han podido preparar las opciones: " + error);
            TextoError = error.Message;
            HayError = true;
        }
        finally
        {
            EstaCargando = false;
            Comando.Revisar();
        }

        await LeerMpoAsync();
        await BuscarAppsAsync();
    }

    /// <summary>En el hilo del motor: los textos de las opciones, la lista de apps y cómo están VBS e Integridad de memoria.</summary>
    private static DatosFijos LeerDatosFijos(Equipo? equipo)
    {
        List<TextosOpcion> opciones = Modulo5Juegos.OpcionesMpo()
            .Select(ajuste => new TextosOpcion(ajuste.Titulo, ajuste.Ganas ?? ajuste.Explicacion, ajuste.Pierdes ?? "", ajuste.Reinicio))
            .ToList();
        return new DatosFijos(
            opciones,
            Modulo2Bloatware.AppsOpcionales.ToList(),
            equipo is null ? SinLeer : Modulo5Juegos.TextoVbs(equipo),
            equipo?.EstadoVbs ?? -1,
            equipo is null ? SinLeer : Modulo5Juegos.TextoIntegridad(equipo),
            equipo?.IntegridadDeMemoria,
            Modulo5Juegos.SeccionesVbs().ToList());
    }

    private void MostrarDatosFijos(DatosFijos datos)
    {
        OpcionesMpo.Clear();
        for (int i = 0; i < datos.Opciones.Count; i++)
        {
            TextosOpcion texto = datos.Opciones[i];
            OpcionesMpo.Add(new ExtrasOpcionMpo(i, texto.Titulo, texto.Ganas, texto.Pierdes, texto.Reinicio, AplicarMpoAsync,
                PuedeCambiar));
        }

        AppsTienda.Clear();
        foreach (AppOpcional app in datos.Apps)
            AppsTienda.Add(new ExtrasAppTienda(app, AbrirEnTiendaAsync, AbrirEnLaWebAsync, PuedeAbrirTienda));

        TextoVbs = datos.TextoVbs;
        NivelVbs = datos.EstadoVbs switch
        {
            2 => "Verde",
            0 or 1 => "Amarillo",
            _ => "SinDatos",
        };
        TextoIntegridad = datos.TextoIntegridad;
        NivelIntegridad = datos.Integridad switch
        {
            true => "Verde",
            false => "Amarillo",
            null => "SinDatos",
        };

        SeccionesVbs.Clear();
        foreach (SeccionVbs seccion in datos.Secciones)
            SeccionesVbs.Add(new ExtrasSeccionVbs(seccion.Titulo, seccion.Parrafos));
    }

    // ----- MPO -----

    private async Task LeerMpoAsync()
    {
        int version = ++_versionMpo;
        try
        {
            EstadoMpo estado = await MotorUi.EnColaAsync(() => LeerEstadoMpo());
            if (version == _versionMpo) MostrarEstadoMpo(estado);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Extras: no se ha podido leer cómo está MPO: " + error.Message);
            if (version != _versionMpo) return;
            TextoEstadoMpo = "No se ha podido leer cómo está ahora.";
            NivelEstadoMpo = "SinDatos";
            ValoresMpo.Clear();
            foreach (ExtrasOpcionMpo opcion in OpcionesMpo) opcion.EsLaPuesta = false;
        }
    }

    /// <summary>En el hilo del motor: lee los dos valores, como hace la opción P de la consola, y busca qué opción está puesta.</summary>
    private static EstadoMpo LeerEstadoMpo()
    {
        List<Ajuste> opciones = Modulo5Juegos.OpcionesMpo();
        // Las mismas líneas que «Cómo está ahora» en la consola: sirven todas las opciones, tocan los mismos dos valores.
        List<string> valores = opciones[0].Cambios
            .Select(cambio => $"{cambio.Ubicacion}: {cambio.Describir(cambio.Capturar())}")
            .ToList();
        for (int i = 0; i < opciones.Count; i++)
        {
            if (opciones[i].Cambios.All(cambio => cambio.YaAplicado(cambio.Capturar())))
                return new EstadoMpo(i, opciones[i].Titulo, valores);
        }
        return new EstadoMpo(null, null, valores);
    }

    private void MostrarEstadoMpo(EstadoMpo estado)
    {
        ValoresMpo.Clear();
        foreach (string valor in estado.Valores) ValoresMpo.Add(valor);
        foreach (ExtrasOpcionMpo opcion in OpcionesMpo) opcion.EsLaPuesta = opcion.Indice == estado.Puesta;
        if (estado.Puesta is int puesta)
        {
            TextoEstadoMpo = estado.TituloPuesta ?? "";
            NivelEstadoMpo = puesta == 0 ? "Verde" : "Info";
        }
        else
        {
            TextoEstadoMpo = "Una combinación distinta de estas tres opciones (mira el detalle técnico).";
            NivelEstadoMpo = "Amarillo";
        }
    }

    private bool PuedeCambiar() => _equipo is not null && !MotorUi.Ocupado;

    /// <summary>
    /// Lo mismo que elegir esa opción en el submenú P de la consola, en la ventana de operación: primero la vista previa
    /// y solo después, si la persona dice que sí, el cambio (con su copia de seguridad y su punto de restauración).
    /// </summary>
    private async Task AplicarMpoAsync(int indice)
    {
        if (_equipo is not { } equipo || VentanaPrincipal.Actual is not { } principal) return;
        try
        {
            // El título es el nombre de la operación (Operaciones.ParpadeosMpo), que se crea dentro del trabajo del motor.
            await VentanaOperacion.MostrarPlanAsync(principal, Modulo5Juegos.SolucionMpo, () =>
            {
                Operacion operacion = Operaciones.ParpadeosMpo(indice);
                return Motor.Preparar(operacion.Nombre, operacion.Ajustes, operacion.Acciones, equipo);
            }, yaElegido: true);
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Extras: no se ha podido abrir la solución de parpadeos: " + error);
            ServiciosUi.Avisar("No se ha podido abrir esta opción", error.Message, WpfUi.ControlAppearance.Danger,
                WpfUi.SymbolRegular.ErrorCircle24);
        }
    }

    // ----- Microsoft Store -----

    private bool PuedeAbrirTienda() => !MotorUi.Ocupado;

    /// <summary>Mira cuáles de las apps tiene la persona, como la opción T de la consola. Nunca deja escapar errores.</summary>
    private async Task BuscarAppsAsync()
    {
        if (AppsTienda.Count == 0)
        {
            BuscandoApps = false;
            TextoEstadoTienda = "No se ha podido preparar la lista.";
            NivelEstadoTienda = "SinDatos";
            return;
        }
        int version = ++_versionTienda;
        _tiendaCaducada = false;
        BuscandoApps = true;
        TextoEstadoTienda = "Mirando cuáles tienes…";
        NivelEstadoTienda = "SinDatos";
        HashSet<string>? instaladas = null;
        try
        {
            instaladas = await MotorUi.EnColaAsync(() => Tienda.BuscarInstaladas());
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Extras: no se ha podido saber qué apps de la Tienda tienes: " + error.Message);
        }
        if (version != _versionTienda) return;
        BuscandoApps = false;
        MostrarInstaladas(instaladas);
        // Si mientras tanto ha terminado otra operación, se vuelve a mirar.
        if (_tiendaCaducada && _visible) _ = BuscarAppsAsync();
    }

    private void MostrarInstaladas(HashSet<string>? instaladas)
    {
        int faltan = 0;
        foreach (ExtrasAppTienda fila in AppsTienda)
        {
            bool? laTiene = instaladas?.Contains(fila.Datos.Paquete);
            fila.PonerEstado(laTiene);
            if (laTiene == false) faltan++;
        }

        if (instaladas is null)
        {
            TextoEstadoTienda = "No se ha podido saber cuáles tienes. Puedes abrir igualmente la página de cualquiera.";
            NivelEstadoTienda = "SinDatos";
        }
        else if (faltan == 0)
        {
            TextoEstadoTienda = "Las tienes todas: no hay nada que reinstalar.";
            NivelEstadoTienda = "Verde";
        }
        else
        {
            TextoEstadoTienda = faltan == 1
                ? $"Te falta 1 de las {AppsTienda.Count}. Abre su página y pulsa allí el botón para instalarla."
                : $"Te faltan {faltan} de las {AppsTienda.Count}. Abre la página de la que quieras y pulsa allí el botón para instalarla.";
            NivelEstadoTienda = "Info";
        }
    }

    /// <summary>
    /// La misma llamada que la opción T de la consola, por el motor: abre la página de la app en Microsoft Store con los
    /// permisos normales de la persona (no como administrador) y dice qué hacer si no aparece.
    /// </summary>
    private async Task AbrirEnTiendaAsync(ExtrasAppTienda fila)
    {
        try
        {
            var pantalla = new PantallaSilenciosa();
            AppOpcional app = fila.Datos;
            await MotorUi.EnColaAsync(() =>
            {
                Tienda.Abrir(app);
                return true;
            }, pantalla);

            // Lo que ha escrito el motor: «[OK] Se abre la página…», «Si no aparece…» o «[!] No puedo abrir la Tienda…».
            IReadOnlyList<string> lineas = pantalla.Lineas;
            string? aviso = QuitarMarca(lineas, "[!] ") ?? QuitarMarca(lineas, "[X] ");
            if (aviso is not null)
            {
                fila.PonerResultado(aviso, esAviso: true);
                ServiciosUi.Avisar("No se ha podido abrir Microsoft Store", aviso, WpfUi.ControlAppearance.Caution,
                    WpfUi.SymbolRegular.Warning24);
                return;
            }
            string bien = QuitarMarca(lineas, "[OK] ") ?? $"Se abre la página de {fila.Nombre}.";
            string siNoAparece = lineas.FirstOrDefault(texto => !texto.StartsWith('[')) ?? "";
            fila.PonerResultado(siNoAparece, esAviso: false);
            ServiciosUi.Avisar("Microsoft Store", bien, WpfUi.ControlAppearance.Success, WpfUi.SymbolRegular.StoreMicrosoft24);
        }
        catch (Exception error)
        {
            Bitacora.Escribir($"Extras: no se ha podido abrir la página de {fila.Nombre}: {error}");
            fila.PonerResultado("No se ha podido abrir Microsoft Store. Prueba a abrir su página en el navegador.", esAviso: true);
            ServiciosUi.Avisar("No se ha podido abrir Microsoft Store", error.Message, WpfUi.ControlAppearance.Caution,
                WpfUi.SymbolRegular.Warning24);
        }
    }

    /// <summary>Abre la página de la app en la web de Microsoft Store, por si la Tienda no se abre en este equipo.</summary>
    private async Task AbrirEnLaWebAsync(ExtrasAppTienda fila)
    {
        string direccion = fila.DireccionWeb;
        if (await AbrirFueraAsync(direccion, "la página web de " + fila.Nombre) is not null)
        {
            ServiciosUi.Avisar("No se ha podido abrir el navegador", "Escribe esto en tu navegador: " + direccion,
                WpfUi.ControlAppearance.Caution, WpfUi.SymbolRegular.Warning24);
        }
    }

    // ----- VBS -----

    private async Task AbrirAislamientoAsync()
    {
        if (await AbrirFueraAsync(DireccionAislamiento, "Aislamiento del núcleo") is not null)
        {
            ServiciosUi.Avisar("No se ha podido abrir Seguridad de Windows",
                "Ábrela a mano: Seguridad de Windows > Seguridad del dispositivo > Detalles de aislamiento del núcleo.",
                WpfUi.ControlAppearance.Caution, WpfUi.SymbolRegular.Warning24);
        }
    }

    // ----- Ayudas -----

    /// <summary>
    /// Abre una dirección (una página web o una de Windows) con los permisos normales de la persona, nunca como
    /// administrador. No cambia nada en Windows.
    /// </summary>
    /// <returns>null si se ha abierto; si no, el motivo.</returns>
    private static async Task<string?> AbrirFueraAsync(string direccion, string queEs)
    {
        try
        {
            await Task.Run(() => Plataforma.Herramientas.Abrir(direccion));
            Bitacora.Escribir($"Abierta {queEs}: {direccion}");
            return null;
        }
        catch (Exception error)
        {
            Bitacora.Escribir($"No se ha podido abrir {queEs}: {error.Message}");
            return error.Message;
        }
    }

    /// <summary>La primera línea que empieza por esa marca, sin la marca; o null si no hay ninguna.</summary>
    private static string? QuitarMarca(IReadOnlyList<string> lineas, string marca)
    {
        string? encontrada = lineas.FirstOrDefault(texto => texto.StartsWith(marca, StringComparison.Ordinal));
        return encontrada is null ? null : encontrada.Substring(marca.Length);
    }

    /// <summary>Después de una operación: MPO puede haber cambiado, y las apps también (el perfil puede quitar algunas).</summary>
    private void AlCambiarElEquipo(object? sender, EventArgs e)
    {
        if (OpcionesMpo.Count > 0) _ = LeerMpoAsync();
        if (AppsTienda.Count == 0) return;
        _tiendaCaducada = true;
        // Buscar las apps tarda (usa PowerShell): ahora solo si la página se está viendo; si no, al volver a ella.
        if (_visible && !BuscandoApps) _ = BuscarAppsAsync();
    }

    /// <summary>Escucha el interruptor de simulación de la ventana principal, para enseñar el aviso de la página.</summary>
    private void EscucharVentana()
    {
        if (_escuchandoVentana || VentanaPrincipal.Actual is not { } principal) return;
        principal.Modelo.PropertyChanged += AlCambiarLaVentana;
        _escuchandoVentana = true;
    }

    private void AlCambiarLaVentana(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(VentanaPrincipalModelo.Simulacion))
            Avisar(nameof(Simulacion));
    }
}
