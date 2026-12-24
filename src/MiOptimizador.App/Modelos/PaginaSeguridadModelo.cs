using System.ComponentModel;
using System.Globalization;
using System.IO;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Los datos de la página Seguridad: la auditoría de seguridad (la opción A de la consola). Solo lee. Lo único que
/// escribe es el informe, en el archivo que elige la persona.
/// </summary>
public sealed class PaginaSeguridadModelo : Observable
{
    private InformeSeguridad? _informe;
    private int _turno;
    private bool _visible;
    private DateTime? _cambioEn;
    private Task<string>? _carpeta;

    private bool _estaCargando = true;
    private bool _hayDatos;
    private bool _hayError;
    private string _textoError = "";
    private bool _revisando;
    private bool _simulacionEncendida;
    private IReadOnlyList<SeguridadArea> _areas = [];

    public PaginaSeguridadModelo()
    {
        VolverARevisar = new ComandoAsync(() => PedirAsync(() => UltimaAuditoria.ObtenerAsync(repetir: true)), () => !Revisando);
        GuardarMarkdown = new ComandoAsync(() => GuardarAsync(markdown: true), () => _informe is not null);
        GuardarTexto = new ComandoAsync(() => GuardarAsync(markdown: false), () => _informe is not null);

        _simulacionEncendida = Motor.Simulacion;
        // La página vive mientras el programa está abierto (se guarda y vuelve), así que no hace falta darse de baja.
        UltimaAuditoria.Actualizada += AlActualizarseLaAuditoria;
        Novedades.EquipoCambiado += AlCambiarElEquipo;
        if (VentanaPrincipal.Actual is VentanaPrincipal principal) principal.Modelo.PropertyChanged += AlCambiarLaVentana;
    }

    // ---------- Estado de la página ----------

    /// <summary>true hasta que termina la primera revisión (bien o mal).</summary>
    public bool EstaCargando
    {
        get => _estaCargando;
        private set => Poner(ref _estaCargando, value);
    }

    public bool HayDatos
    {
        get => _hayDatos;
        private set
        {
            if (Poner(ref _hayDatos, value)) Avisar(nameof(RevisandoDeNuevo));
        }
    }

    public bool HayError
    {
        get => _hayError;
        private set => Poner(ref _hayError, value);
    }

    public string TextoError
    {
        get => _textoError;
        private set => Poner(ref _textoError, value);
    }

    /// <summary>true mientras se espera una revisión.</summary>
    public bool Revisando
    {
        get => _revisando;
        private set
        {
            if (Poner(ref _revisando, value)) Avisar(nameof(RevisandoDeNuevo));
        }
    }

    /// <summary>Se está repitiendo la revisión con la anterior a la vista.</summary>
    public bool RevisandoDeNuevo => Revisando && HayDatos;

    /// <summary>El interruptor «Simulación» de arriba. Esta página no lo cambia: solo lo explica.</summary>
    public bool SimulacionEncendida
    {
        get => _simulacionEncendida;
        private set => Poner(ref _simulacionEncendida, value);
    }

    // ---------- La puntuación ----------

    /// <summary>De 0 a 100, para el anillo. 0 si no hay nota.</summary>
    public double Puntuacion => _informe?.Puntuacion ?? 0;

    public bool HayNota => _informe?.Puntuacion is not null;

    public bool SinNota => !HayNota;

    public string TextoNota => _informe?.Puntuacion is int nota ? nota.ToString(CultureInfo.InvariantCulture) : "–";

    public string TextoDe100 => HayNota ? "de 100" : "sin nota";

    /// <summary>Los mismos cortes que la consola: 80 o más verde, 50 o más amarillo, menos rojo.</summary>
    public SeguridadColor ColorPuntuacion => _informe?.Puntuacion switch
    {
        null => SeguridadColor.Gris,
        >= 80 => SeguridadColor.Verde,
        >= 50 => SeguridadColor.Amarillo,
        _ => SeguridadColor.Rojo,
    };

    /// <summary>Por ejemplo «62 de 100 (8 bien, 3 a revisar, 2 con riesgo)».</summary>
    public string TextoPuntuacion => _informe is null ? "" : EnMayuscula(_informe.TextoPuntuacion());

    /// <summary>Por dónde empezar.</summary>
    public string TextoQueHacer => _informe switch
    {
        null => "",
        { Rojos: > 0 } => "Empieza por los puntos en rojo: están abiertos más abajo, con lo que conviene hacer.",
        { Amarillos: > 0 } => "No hay riesgos. Cuando puedas, mira los puntos en amarillo.",
        { Verdes: > 0 } => "Todo lo que se ha podido comprobar está bien.",
        _ => "No se ha podido calificar nada en este equipo: mira los puntos en gris.",
    };

    /// <summary>Cuándo se revisó y qué Windows es.</summary>
    public string TextoRevision
    {
        get
        {
            if (_informe is null) return "";
            DateTime fecha = _informe.Fecha;
            string hora = fecha.ToString("HH:mm", CultureInfo.InvariantCulture);
            string cuando = fecha.Date == DateTime.Today
                ? "Revisado hoy a las " + hora
                : $"Revisado el {fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} a las {hora}";
            return string.IsNullOrWhiteSpace(_informe.Windows) ? cuando : $"{cuando} · {_informe.Windows}";
        }
    }

    public string TextoVerdes => $"{_informe?.Verdes ?? 0} bien";

    public string TextoAmarillos => $"{_informe?.Amarillos ?? 0} a revisar";

    public string TextoRojos => $"{_informe?.Rojos ?? 0} con riesgo";

    public string TextoSinComprobar => $"{_informe?.SinComprobar ?? 0} sin comprobar";

    public bool HaySinComprobar => (_informe?.SinComprobar ?? 0) > 0;

    public string TextoInformativos => Informativos == 1 ? "1 informativo" : $"{Informativos} informativos";

    public bool HayInformativos => Informativos > 0;

    private int Informativos => _informe?.Puntos.Count(punto => punto.Estado == Semaforo.Info) ?? 0;

    // ---------- Los puntos ----------

    /// <summary>Los puntos agrupados por área, en el mismo orden que la consola.</summary>
    public IReadOnlyList<SeguridadArea> Areas
    {
        get => _areas;
        private set => Poner(ref _areas, value);
    }

    // ---------- Botones ----------

    /// <summary>Repite la auditoría (la opción A de la consola). Solo lee.</summary>
    public ComandoAsync VolverARevisar { get; }

    public ComandoAsync GuardarMarkdown { get; }

    public ComandoAsync GuardarTexto { get; }

    // ---------- Lo que llama la página ----------

    /// <summary>La primera lectura: la revisión que ya hay (por ejemplo, la que pidió Inicio) o una nueva. Nunca falla.</summary>
    public Task CargarAsync() => PedirAsync(() => UltimaAuditoria.ObtenerAsync());

    /// <summary>
    /// Cada vez que se enseña la página. Si una operación ha cambiado el equipo desde la última revisión, se repite
    /// (solo lee). Nunca falla.
    /// </summary>
    public Task AlAbrirseAsync()
    {
        _visible = true;
        SimulacionEncendida = Motor.Simulacion;
        return RevisarSiHaceFaltaAsync();
    }

    /// <summary>Cuando se deja de ver la página.</summary>
    public void AlCerrarse() => _visible = false;

    // ---------- Revisar ----------

    /// <summary>Espera una revisión y la enseña. Nunca lanza: los fallos se enseñan en la página.</summary>
    private async Task PedirAsync(Func<Task<InformeSeguridad>> pedir)
    {
        int turno = ++_turno;
        bool bien = false;
        try
        {
            Revisando = true;
            Comando.Revisar();
            InformeSeguridad informe = await pedir();
            if (turno == _turno) Mostrar(informe);
            bien = true;
        }
        catch (Exception e)
        {
            Bitacora.Escribir($"Seguridad: la revisión ha fallado: {e.GetType().Name}: {e.Message}");
            if (turno == _turno)
            {
                TextoError = $"La revisión no ha podido terminar ({e.Message}). " +
                    (HayDatos ? "Se sigue viendo la revisión anterior. " : "") +
                    "Pulsa «Volver a revisar (A)» para intentarlo otra vez.";
                HayError = true;
            }
        }
        finally
        {
            if (turno == _turno)
            {
                Revisando = false;
                EstaCargando = false;
                Comando.Revisar();
            }
        }
        // Si el equipo cambió mientras se revisaba, se repite una vez más.
        if (bien && turno == _turno && _visible) await RevisarSiHaceFaltaAsync();
    }

    /// <summary>Repite la revisión si una operación ha cambiado el equipo después de la última.</summary>
    private Task RevisarSiHaceFaltaAsync()
    {
        if (_cambioEn is not DateTime cambio || Revisando) return Task.CompletedTask;
        if (_informe is not null && _informe.Fecha >= cambio)
        {
            _cambioEn = null;
            return Task.CompletedTask;
        }
        return PedirAsync(() => UltimaAuditoria.ObtenerAsync(repetir: true));
    }

    /// <summary>Enseña un informe. Si ya es el que se ve, no hace nada.</summary>
    private void Mostrar(InformeSeguridad informe)
    {
        if (ReferenceEquals(informe, _informe)) return;
        _informe = informe;
        if (_cambioEn is DateTime cambio && informe.Fecha >= cambio) _cambioEn = null;

        // Por áreas, en el orden de la consola. Un área que no esté en la lista va al final.
        var orden = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string area in Auditoria.Areas) orden.TryAdd(area, orden.Count);
        Areas = informe.Puntos
            .GroupBy(punto => punto.Area, StringComparer.Ordinal)
            .OrderBy(grupo => orden.TryGetValue(grupo.Key, out int sitio) ? sitio : int.MaxValue)
            .Select(grupo => new SeguridadArea(grupo.Key, grupo.Select(punto => new SeguridadPunto(punto)).ToList()))
            .ToList();

        HayDatos = true;
        HayError = false;
        AvisarPuntuacion();
        Comando.Revisar();

        // La carpeta del informe se busca ya, para que «Guardar» no tenga que esperar.
        if (!App.EnAutoprueba) _carpeta ??= MotorUi.EnColaAsync(CarpetaDocumentos);
    }

    /// <summary>Los datos de la puntuación salen del informe: cambian todos a la vez.</summary>
    private void AvisarPuntuacion()
    {
        Avisar(nameof(Puntuacion));
        Avisar(nameof(HayNota));
        Avisar(nameof(SinNota));
        Avisar(nameof(TextoNota));
        Avisar(nameof(TextoDe100));
        Avisar(nameof(ColorPuntuacion));
        Avisar(nameof(TextoPuntuacion));
        Avisar(nameof(TextoQueHacer));
        Avisar(nameof(TextoRevision));
        Avisar(nameof(TextoVerdes));
        Avisar(nameof(TextoAmarillos));
        Avisar(nameof(TextoRojos));
        Avisar(nameof(TextoSinComprobar));
        Avisar(nameof(HaySinComprobar));
        Avisar(nameof(TextoInformativos));
        Avisar(nameof(HayInformativos));
    }

    private void AlActualizarseLaAuditoria(object? sender, EventArgs e)
    {
        // Otra página (Inicio) ha terminado una revisión: se enseña aquí también. Llega en el hilo de la ventana.
        Task<InformeSeguridad> ultima = UltimaAuditoria.ObtenerAsync();
        if (!ultima.IsCompletedSuccessfully) return;
        try
        {
            Mostrar(ultima.Result);
        }
        catch (Exception ex)
        {
            Bitacora.Escribir($"Seguridad: no se ha podido enseñar la revisión: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void AlCambiarElEquipo(object? sender, EventArgs e)
    {
        // Una operación ha cambiado algo: se vuelve a revisar ahora si se está viendo la página, o al volver a ella.
        _cambioEn = DateTime.Now;
        if (_visible) _ = RevisarSiHaceFaltaAsync();
    }

    private void AlCambiarLaVentana(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(VentanaPrincipalModelo.Simulacion))
            SimulacionEncendida = Motor.Simulacion;
    }

    // ---------- Guardar el informe ----------

    private async Task GuardarAsync(bool markdown)
    {
        if (_informe is not InformeSeguridad informe || VentanaPrincipal.Actual is not VentanaPrincipal principal) return;
        try
        {
            string extension = markdown ? ".md" : ".txt";
            var dialogo = new Microsoft.Win32.SaveFileDialog
            {
                Title = markdown ? "Guardar el informe de seguridad (Markdown)" : "Guardar el informe de seguridad (texto)",
                FileName = "Informe de seguridad " + informe.Fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + extension,
                DefaultExt = extension,
                AddExtension = true,
                Filter = markdown ? "Informe en Markdown (*.md)|*.md" : "Informe en texto (*.txt)|*.txt",
                OverwritePrompt = true,
                InitialDirectory = await CarpetaInicialAsync(),
            };
            if (dialogo.ShowDialog(principal) != true) return;

            // El botón decide el formato: el motor escribe Markdown solo si el archivo acaba en .md.
            string elegido = dialogo.FileName;
            string final = Path.ChangeExtension(elegido, extension);
            if (!string.Equals(final, elegido, StringComparison.OrdinalIgnoreCase)
                && await Task.Run(() => File.Exists(final))
                && !await ServiciosUi.PreguntarAsync("¿Reemplazar el archivo?",
                    $"Ya existe «{Path.GetFileName(final)}» en esa carpeta. Si sigues, se reemplaza por el informe nuevo.",
                    "Reemplazar", "Cancelar"))
            {
                return;
            }

            string ruta = await Task.Run(() => Auditoria.Guardar(informe, final));
            ServiciosUi.Avisar("Informe guardado", ruta, WpfUi.ControlAppearance.Success, WpfUi.SymbolRegular.CheckmarkCircle24);
        }
        catch (Exception e)
        {
            Bitacora.Escribir($"Seguridad: no se ha podido guardar el informe: {e.GetType().Name}: {e.Message}");
            string motivo = e is UnauthorizedAccessException
                ? "No hay permiso para escribir en esa carpeta. Prueba con otra, por ejemplo Documentos."
                : e.Message;
            ServiciosUi.Avisar("No se ha podido guardar el informe", motivo,
                WpfUi.ControlAppearance.Danger, WpfUi.SymbolRegular.ErrorCircle24);
        }
    }

    /// <summary>Dónde se abre el diálogo de guardar. Si tarda (el motor está ocupado), la carpeta de datos del programa.</summary>
    private async Task<string> CarpetaInicialAsync()
    {
        Task<string> carpeta = _carpeta ??= MotorUi.EnColaAsync(CarpetaDocumentos);
        await Task.WhenAny(carpeta, Task.Delay(TimeSpan.FromSeconds(5)));
        return carpeta.IsCompletedSuccessfully ? carpeta.Result : Rutas.Datos;
    }

    /// <summary>
    /// La carpeta Documentos de la persona que usa el equipo, aunque el programa corra con otra cuenta de administrador.
    /// Se lee del Registro de esa persona. Si no se encuentra, la carpeta de datos del programa.
    /// </summary>
    private static string CarpetaDocumentos()
    {
        try
        {
            Sesion sesion = Sesion.Actual;
            if (Plataforma.Registro.Leer(deUsuario: true, @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
                    "Personal")?.Dato is string valor)
            {
                string ruta = valor.Replace("%USERPROFILE%", sesion.Perfil, StringComparison.OrdinalIgnoreCase);
                // Otras variables solo se pueden traducir si el programa corre con la misma cuenta.
                if (ruta.Contains('%') && sesion.EsLaMismaCuenta) ruta = Environment.ExpandEnvironmentVariables(ruta);
                if (!ruta.Contains('%') && Path.IsPathFullyQualified(ruta) && Directory.Exists(ruta)) return ruta;
            }
            string documentos = Path.Combine(sesion.Perfil, "Documents");
            if (Directory.Exists(documentos)) return documentos;
        }
        catch (Exception e)
        {
            Bitacora.Escribir($"Seguridad: no se ha encontrado la carpeta Documentos: {e.GetType().Name}: {e.Message}");
        }
        return Rutas.Datos;
    }

    /// <summary>La primera letra en mayúscula («sin calificar…» pasa a «Sin calificar…»).</summary>
    private static string EnMayuscula(string texto) =>
        texto.Length == 0 ? texto : char.ToUpper(texto[0], CultureInfo.CurrentCulture) + texto[1..];
}
