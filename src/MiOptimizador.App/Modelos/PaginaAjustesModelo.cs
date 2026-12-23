using System.Collections.ObjectModel;
using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;
using MiOptimizadorWin11.Ventana.Servicios;
using MiOptimizadorWin11.Ventana.Ventanas;
// Con este nombre no hay dudas entre la clase del motor y el método Operaciones.Multimedia.
using ModuloMultimedia = MiOptimizadorWin11.Modulos.Multimedia;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Los datos de la página de ajustes: cada ajuste que sabe hacer el programa, cómo está ahora en este equipo y lo que la
/// persona elige incluir. Aquí solo se lee: los cambios se hacen siempre en la ventana de operación, con vista previa.
/// </summary>
public sealed class PaginaAjustesModelo : Observable
{
    /// <summary>El nombre de la operación con lo elegido.</summary>
    private const string NombreSeleccion = "AJUSTES ELEGIDOS";

    private const string AvisoSimulacion = "La simulación está encendida: verás lo que se haría, pero no se cambiará nada.";

    /// <summary>Lo más que espera Cargando a la primera lectura (la prueba automática da 90 s a cada página).</summary>
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(75);

    /// <summary>Las secciones de la página, en este orden.</summary>
    private enum Zona
    {
        Seguro,
        Gaming,
        Opcional,
    }

    /// <summary>Un ajuste leído y la sección donde va.</summary>
    private sealed record Fila(EstadoDeAjuste Estado, Zona Seccion, string NombreModulo, string? Pregunta);

    /// <summary>Una opción de Multimedia leída y su posición en Multimedia.Opciones().</summary>
    private sealed record FilaMultimedia(int Indice, EstadoDeAjuste Estado, string? Pregunta);

    /// <summary>Un número de Multimedia como texto («20 (0x14)») y lo que hace Windows con él si es raro.</summary>
    private sealed record ValorMultimedia(string Texto, string? Aclaracion);

    /// <summary>Todo lo que se lee de una vez en el hilo del motor.</summary>
    private sealed record Lectura(
        IReadOnlyList<Fila> Filas,
        IReadOnlyList<FilaMultimedia> FilasMultimedia,
        ValorMultimedia Reserva,
        ValorMultimedia Red,
        string? MotivoParaNoCambiar);

    /// <summary>Todas las tarjetas de las secciones, en el orden del catálogo.</summary>
    private readonly List<AjustesTarjeta> _tarjetas = [];
    private Equipo? _equipo;
    private bool _leyendo;
    private bool _otraVez;
    private bool _visible;
    private bool _desactualizada;
    private bool _estaCargando = true;
    private bool _actualizando;
    private bool _hayDatos;
    private bool _hayError;
    private string _textoError = "";
    private string _motivoParaNoCambiar = "";
    private string _textoLeido = "";
    private int _elegidos;

    public PaginaAjustesModelo()
    {
        Mmcss = new AjustesMultimedia(AplicarMultimediaAsync, AplicarMultimediaRapidaAsync, DeshacerMultimediaAsync);
        Mmcss.PonerSimulacion(Motor.Simulacion);
        AplicarSeleccion = new ComandoAsync(AplicarSeleccionAsync, () => Elegidos > 0 && _equipo is not null && !_leyendo);
        QuitarSeleccion = new Comando(Quitar, () => Elegidos > 0);
        VolverALeer = new ComandoAsync(RecargarAsync, () => !_leyendo);
        Novedades.EquipoCambiado += AlCambiarElEquipo;
    }

    /// <summary>«Seguro», «Gaming» y «Opcional», con sus tarjetas.</summary>
    public ObservableCollection<AjustesSeccion> Secciones { get; } = new();

    /// <summary>Las cifras de arriba: cuántos ajustes hay en cada estado.</summary>
    public ObservableCollection<AjustesCifra> Resumen { get; } = new();

    /// <summary>La parte de Multimedia (MMCSS).</summary>
    public AjustesMultimedia Mmcss { get; }

    /// <summary>«Aplicar selección (N)»: vista previa con lo elegido y, solo si la persona dice que sí, los cambios.</summary>
    public ComandoAsync AplicarSeleccion { get; }

    public Comando QuitarSeleccion { get; }

    public ComandoAsync VolverALeer { get; }

    /// <summary>true hasta que termina la primera lectura.</summary>
    public bool EstaCargando { get => _estaCargando; private set => Poner(ref _estaCargando, value); }

    /// <summary>true mientras se vuelve a leer con las tarjetas ya a la vista.</summary>
    public bool Actualizando { get => _actualizando; private set => Poner(ref _actualizando, value); }

    public bool HayDatos { get => _hayDatos; private set => Poner(ref _hayDatos, value); }

    public bool HayError { get => _hayError; private set => Poner(ref _hayError, value); }

    public string TextoError { get => _textoError; private set => Poner(ref _textoError, value); }

    /// <summary>Por qué no se puede cambiar nada en este equipo (no es Windows 11, no hay carpeta de datos…), o "".</summary>
    public string MotivoParaNoCambiar
    {
        get => _motivoParaNoCambiar;
        private set
        {
            if (Poner(ref _motivoParaNoCambiar, value)) Avisar(nameof(HayMotivoParaNoCambiar));
        }
    }

    public bool HayMotivoParaNoCambiar => MotivoParaNoCambiar.Length > 0;

    /// <summary>Por ejemplo, «Leído a las 14:32».</summary>
    public string TextoLeido { get => _textoLeido; private set => Poner(ref _textoLeido, value); }

    /// <summary>Cuántos ajustes tienen «Incluir» encendido.</summary>
    public int Elegidos { get => _elegidos; private set => Poner(ref _elegidos, value); }

    public string TextoElegidos => Elegidos switch
    {
        0 => "Ningún ajuste elegido",
        1 => "1 ajuste elegido",
        _ => $"{Elegidos} ajustes elegidos",
    };

    public string TextoAplicar => $"{(Motor.Simulacion ? "Simular" : "Aplicar")} selección ({Elegidos})";

    public string TextoPie => Motor.Simulacion
        ? AvisoSimulacion
        : "Activa «Incluir» en los ajustes que quieras. Antes de cambiar nada verás la vista previa, y cada cambio se " +
          "guarda en el respaldo para poder deshacerlo.";

    public WpfUi.SymbolRegular IconoPie => Motor.Simulacion ? WpfUi.SymbolRegular.Beaker24 : WpfUi.SymbolRegular.TaskListLtr24;

    /// <summary>
    /// Lee cómo está cada ajuste. Nunca termina con error: si algo falla, se explica en la página. Si la lectura tarda
    /// demasiado (lo de Recall pregunta a PowerShell, que puede tardar hasta 2 minutos), termina igual y las tarjetas salen
    /// cuando llegue. Así la página nunca se queda «cargando» más de lo que espera la prueba automática (90 s).
    /// </summary>
    public async Task CargarAsync()
    {
        try
        {
            Task lectura = RecargarAsync();
            if (await Task.WhenAny(lectura, Task.Delay(EsperaMaxima)) != lectura)
                Bitacora.Escribir("Ajustes: la lectura tarda más de lo normal; las tarjetas saldrán cuando termine.");
        }
        catch (Exception error)
        {
            // No debería pasar (RecargarAsync no deja escapar errores), pero Cargando nunca termina con error.
            Bitacora.Escribir("Ajustes: error inesperado al cargar: " + error);
        }
    }

    /// <summary>La página se ve o deja de verse. Si el equipo cambió mientras no se veía, se vuelve a leer ahora.</summary>
    internal void CambiarVisibilidad(bool visible)
    {
        _visible = visible;
        if (visible && _desactualizada) _ = RecargarAsync();
    }

    /// <summary>La simulación se ha encendido o apagado en la franja de arriba: cambian los textos de los botones.</summary>
    internal void RefrescarSimulacion()
    {
        Avisar(nameof(TextoAplicar));
        Avisar(nameof(TextoPie));
        Avisar(nameof(IconoPie));
        Mmcss.PonerSimulacion(Motor.Simulacion);
    }

    /// <summary>Después de una operación: si la página se ve, se vuelve a leer; si no, al volver a ella.</summary>
    private void AlCambiarElEquipo(object? sender, EventArgs e)
    {
        if (_visible) _ = RecargarAsync();
        else _desactualizada = true;
    }

    /// <summary>Lee y enseña. Si ya se está leyendo, se vuelve a leer al terminar. Nunca termina con error.</summary>
    private async Task RecargarAsync()
    {
        if (_leyendo)
        {
            _otraVez = true;
            return;
        }
        _leyendo = true;
        _desactualizada = false;
        Actualizando = HayDatos;
        Comando.Revisar();
        try
        {
            do
            {
                _otraVez = false;
                await LeerYMostrarAsync();
            }
            while (_otraVez);
        }
        finally
        {
            _leyendo = false;
            EstaCargando = false;
            Actualizando = false;
            Comando.Revisar();
        }
    }

    private async Task LeerYMostrarAsync()
    {
        try
        {
            Equipo equipo = await DatosDelEquipo.ObtenerAsync();
            Lectura lectura = await MotorUi.EnColaAsync(() => Leer(equipo));
            _equipo = equipo;
            Mostrar(lectura);
            HayError = false;
            HayDatos = true;
            TextoLeido = $"Leído a las {DateTime.Now:HH:mm}";
        }
        catch (Exception error)
        {
            Bitacora.Escribir("Ajustes: no se ha podido leer cómo está cada ajuste: " + error);
            TextoError = error.Message + " Pulsa «Volver a leer» para intentarlo otra vez.";
            HayError = true;
        }
    }

    /// <summary>
    /// En el hilo del motor: cómo está cada ajuste (con lo que dice el respaldo y si conviene en este equipo), el aviso que
    /// sacaría la vista previa, los dos números de Multimedia y si se puede cambiar algo en este equipo. No cambia nada.
    /// </summary>
    private static Lectura Leer(Equipo equipo)
    {
        IReadOnlyList<EstadoDeAjuste> estados = EstadoAjustes.Calcular(equipo);
        List<Ajuste> opciones = ModuloMultimedia.Opciones();
        var filas = new List<Fila>();
        var multimedia = new List<FilaMultimedia>();
        foreach (EstadoDeAjuste estado in estados)
        {
            Ajuste ajuste = estado.Ajuste;
            bool esMultimedia = ajuste.Modulo == ModuloMultimedia.Numero;
            Zona? seccion = esMultimedia ? null : SeccionDe(ajuste);
            if (!esMultimedia && seccion is null) continue; // Las opciones de MPO van en la página Extras.

            string? pregunta = AjustesTextos.SePuedeIncluir(estado.Estado) ? LeerPregunta(ajuste, equipo) : null;
            if (seccion is Zona zona)
            {
                filas.Add(new Fila(estado, zona, NombreCorto(ajuste.Modulo), pregunta));
                continue;
            }
            int indice = opciones.FindIndex(opcion => opcion.Titulo == ajuste.Titulo);
            if (indice >= 0) multimedia.Add(new FilaMultimedia(indice, estado, pregunta));
        }
        return new Lectura(filas, multimedia, LeerValor(reserva: true), LeerValor(reserva: false), Motor.MotivoParaNoCambiar(equipo));
    }

    /// <summary>
    /// Como en la consola: los opcionales van aparte; lo que lleva el perfil Seguro, en «Seguro»; lo que solo lleva el
    /// Gaming, en «Gaming». Lo que no está en ningún perfil (las opciones de MPO) va en la página Extras.
    /// </summary>
    private static Zona? SeccionDe(Ajuste ajuste)
    {
        if (ajuste.Modulo == Opcionales.Numero) return Zona.Opcional;
        if ((ajuste.Perfiles & Perfil.Seguro) != 0) return Zona.Seguro;
        if ((ajuste.Perfiles & Perfil.Gaming) != 0) return Zona.Gaming;
        return null;
    }

    /// <summary>En el hilo del motor: el aviso que sacará la vista previa, o null. Solo sirve para avisar en la tarjeta.</summary>
    private static string? LeerPregunta(Ajuste ajuste, Equipo equipo)
    {
        try
        {
            return ajuste.Pregunta(equipo);
        }
        catch (Exception error)
        {
            // La vista previa lo vuelve a mirar: aquí basta con no enseñar el aviso.
            Bitacora.Escribir($"Ajustes: no se ha podido saber si «{ajuste.Titulo}» pide confirmación: {error.Message}");
            return null;
        }
    }

    /// <summary>En el hilo del motor: un número de Multimedia tal cual está, en decimal y en hexadecimal.</summary>
    private static ValorMultimedia LeerValor(bool reserva)
    {
        try
        {
            uint? valor = ModuloMultimedia.ValorActual(reserva);
            return new ValorMultimedia(ModuloMultimedia.Describir(valor), ModuloMultimedia.QueHaceWindows(reserva, valor));
        }
        catch (Exception error)
        {
            return new ValorMultimedia("no se puede leer", AjustesTextos.Frase(error.Message));
        }
    }

    /// <summary>El nombre del módulo sin «MÓDULO N · », por ejemplo «Energía y respuesta».</summary>
    private static string NombreCorto(int modulo)
    {
        string nombre = Catalogo.NombreDelModulo(modulo);
        int separador = nombre.IndexOf(" · ", StringComparison.Ordinal);
        return separador >= 0 ? nombre[(separador + 3)..] : nombre;
    }

    /// <summary>En el hilo de la ventana: pone lo leído. Si la lista es la misma, actualiza las tarjetas en su sitio.</summary>
    private void Mostrar(Lectura lectura)
    {
        MotivoParaNoCambiar = lectura.MotivoParaNoCambiar ?? "";

        bool mismaLista = _tarjetas.Count == lectura.Filas.Count
            && _tarjetas.Zip(lectura.Filas).All(par => par.First.Titulo == par.Second.Estado.Ajuste.Titulo);
        if (mismaLista)
        {
            for (int i = 0; i < _tarjetas.Count; i++) _tarjetas[i].Actualizar(lectura.Filas[i].Estado, lectura.Filas[i].Pregunta);
        }
        else
        {
            Reconstruir(lectura.Filas);
        }
        foreach (AjustesSeccion seccion in Secciones) seccion.Recontar();

        foreach (FilaMultimedia fila in lectura.FilasMultimedia) Mmcss.Opcion(fila.Indice)?.Actualizar(fila.Estado, fila.Pregunta);
        Mmcss.PonerValores(lectura.Reserva.Texto, lectura.Reserva.Aclaracion, lectura.Red.Texto, lectura.Red.Aclaracion);

        ActualizarResumen();
        ContarElegidos();
    }

    /// <summary>Crea las secciones y las tarjetas. Lo elegido se conserva por título, si se puede seguir incluyendo.</summary>
    private void Reconstruir(IReadOnlyList<Fila> filas)
    {
        var elegidos = new HashSet<string>(_tarjetas.Where(t => t.Incluido).Select(t => t.Titulo), StringComparer.Ordinal);
        _tarjetas.Clear();
        Secciones.Clear();
        foreach (Zona zona in Enum.GetValues<Zona>())
        {
            List<Fila> deLaSeccion = filas.Where(fila => fila.Seccion == zona).ToList();
            if (deLaSeccion.Count == 0) continue;

            var seccion = new AjustesSeccion(TituloDe(zona), DescripcionDe(zona), IconoDe(zona));
            List<IGrouping<int, Fila>> modulos = deLaSeccion.GroupBy(fila => fila.Estado.Ajuste.Modulo).ToList();
            foreach (IGrouping<int, Fila> modulo in modulos)
            {
                var grupo = new AjustesGrupo(
                    modulo.First().NombreModulo, AjustesTextos.IconoDelModulo(modulo.Key), conCabecera: modulos.Count > 1);
                foreach (Fila fila in modulo)
                {
                    var tarjeta = new AjustesTarjeta(fila.Estado.Ajuste, AlCambiarIncluido, DeshacerAsync);
                    tarjeta.Actualizar(fila.Estado, fila.Pregunta);
                    tarjeta.PonerSinAvisar(elegidos.Contains(tarjeta.Titulo));
                    grupo.Tarjetas.Add(tarjeta);
                    _tarjetas.Add(tarjeta);
                }
                seccion.Grupos.Add(grupo);
            }
            Secciones.Add(seccion);
        }
    }

    private static string TituloDe(Zona zona) => zona switch
    {
        Zona.Seguro => "Seguro",
        Zona.Gaming => "Gaming",
        _ => "Opcional",
    };

    private static string DescripcionDe(Zona zona) => zona switch
    {
        Zona.Seguro => "Los ajustes del perfil Seguro (el perfil Gaming también los lleva). Quitan publicidad, sugerencias, " +
            "datos de uso y trabajo de fondo que casi nadie necesita. Son los de menos riesgo.",
        Zona.Gaming => "Solo están en el perfil Gaming. Buscan que el equipo responda antes, a cambio de gastar más energía o " +
            "de quitar funciones que algunas personas usan. No esperes milagros: en muchos equipos la diferencia es pequeña.",
        _ => "Ajustes que en unos equipos ayudan y en otros empeoran. No están en ningún perfil. Lee qué ganas y qué pierdes " +
            "antes de incluirlos: en la vista previa saldrán sin marcar y con su aviso.",
    };

    private static WpfUi.SymbolRegular IconoDe(Zona zona) => zona switch
    {
        Zona.Seguro => WpfUi.SymbolRegular.ShieldCheckmark24,
        Zona.Gaming => WpfUi.SymbolRegular.Games24,
        _ => WpfUi.SymbolRegular.Warning24,
    };

    private void ActualizarResumen()
    {
        Resumen.Clear();
        SumarCifra(EstadoAjuste.YaAplicado, "ya aplicado", "ya aplicados");
        SumarCifra(EstadoAjuste.Pendiente, "pendiente", "pendientes");
        SumarCifra(EstadoAjuste.AMedias, "a medias", "a medias");
        SumarCifra(EstadoAjuste.ProtegidoPorWindows, "protegido por Windows", "protegidos por Windows");
        SumarCifra(EstadoAjuste.NoSeOfrece, "no se ofrece aquí", "no se ofrecen aquí");
        SumarCifra(EstadoAjuste.NoDisponibleAqui, "no disponible aquí", "no disponibles aquí");
        SumarCifra(EstadoAjuste.NoSeSabe, "sin poder leer", "sin poder leer");
    }

    private void SumarCifra(EstadoAjuste estado, string uno, string varios)
    {
        int cuantos = _tarjetas.Count(tarjeta => tarjeta.Estado == estado);
        if (cuantos > 0) Resumen.Add(new AjustesCifra(AjustesTextos.Contar(cuantos, uno, varios), AjustesTextos.Insignia(estado).Clave));
    }

    /// <summary>La persona ha cambiado «Incluir» en una tarjeta.</summary>
    private void AlCambiarIncluido(AjustesTarjeta tarjeta)
    {
        if (tarjeta.Incluido)
        {
            // Nunca dos ajustes que cambian lo mismo en un plan: se queda el último que se ha elegido.
            List<AjustesTarjeta> chocan = _tarjetas
                .Where(otra => !ReferenceEquals(otra, tarjeta) && otra.Incluido && otra.Ids.Overlaps(tarjeta.Ids))
                .ToList();
            foreach (AjustesTarjeta otra in chocan)
            {
                otra.PonerSinAvisar(false);
                ServiciosUi.Avisar(
                    "No pueden ir juntos",
                    $"«{otra.Titulo}» cambia lo mismo que «{tarjeta.Titulo}», así que lo he quitado de la selección.",
                    WpfUi.ControlAppearance.Caution,
                    WpfUi.SymbolRegular.Info24);
            }
        }
        ContarElegidos();
    }

    private void ContarElegidos()
    {
        Elegidos = _tarjetas.Count(tarjeta => tarjeta.Incluido);
        Avisar(nameof(TextoElegidos));
        Avisar(nameof(TextoAplicar));
        Comando.Revisar();
    }

    private void Quitar()
    {
        foreach (AjustesTarjeta tarjeta in _tarjetas) tarjeta.PonerSinAvisar(false);
        ContarElegidos();
    }

    /// <summary>«Aplicar selección (N)»: la vista previa con lo elegido. Los cambios solo se hacen si la persona dice que sí.</summary>
    private async Task AplicarSeleccionAsync()
    {
        try
        {
            if (_equipo is not Equipo equipo || VentanaPrincipal.Actual is not { } principal) return;
            var titulos = new HashSet<string>(_tarjetas.Where(t => t.Incluido).Select(t => t.Titulo), StringComparer.Ordinal);
            if (titulos.Count == 0) return;
            await VentanaOperacion.MostrarPlanAsync(principal, NombreSeleccion, () =>
            {
                // Recién sacados del catálogo y en su orden: solo los elegidos.
                List<Ajuste> seleccion = Catalogo.Ajustes(equipo).Where(ajuste => titulos.Contains(ajuste.Titulo)).ToList();
                return Motor.Preparar(NombreSeleccion, seleccion, [], equipo);
            }, yaElegido: true);
        }
        catch (Exception error)
        {
            Fallo("No se ha podido abrir la vista previa", error);
        }
    }

    /// <summary>Un botón de opción de Multimedia: una sola opción, como las opciones O3 y O4 de la consola.</summary>
    private async Task AplicarMultimediaAsync(int indice)
    {
        try
        {
            if (_equipo is not Equipo equipo || VentanaPrincipal.Actual is not { } principal) return;
            string nombre = indice < 2 ? ModuloMultimedia.GrupoReserva : ModuloMultimedia.GrupoRed;
            await VentanaOperacion.MostrarPlanAsync(principal, nombre, () =>
            {
                Operacion operacion = Operaciones.Multimedia(indice);
                return Motor.Preparar(operacion.Nombre, operacion.Ajustes, operacion.Acciones, equipo);
            }, yaElegido: true);
        }
        catch (Exception error)
        {
            Fallo("No se ha podido abrir la vista previa", error);
        }
    }

    /// <summary>La configuración rápida: reserva del 20 % y red sin límite, una opción de cada valor.</summary>
    private async Task AplicarMultimediaRapidaAsync()
    {
        try
        {
            if (_equipo is not Equipo equipo || VentanaPrincipal.Actual is not { } principal) return;
            await VentanaOperacion.MostrarPlanAsync(principal, ModuloMultimedia.NombreRapida, () =>
            {
                Operacion operacion = Operaciones.MultimediaRapida();
                return Motor.Preparar(operacion.Nombre, operacion.Ajustes, operacion.Acciones, equipo);
            }, yaElegido: true);
        }
        catch (Exception error)
        {
            Fallo("No se ha podido abrir la vista previa", error);
        }
    }

    /// <summary>«Deshacer (H)» de una tarjeta: se deshace su grupo entero, como en la opción H.</summary>
    private Task DeshacerAsync(AjustesTarjeta tarjeta)
    {
        List<string> juntos = _tarjetas
            .Where(otra => !ReferenceEquals(otra, tarjeta) && otra.Grupo == tarjeta.Grupo)
            .Select(otra => "«" + otra.Titulo + "»")
            .ToList();
        string texto = $"«{tarjeta.Titulo}» vuelve a como estaba antes de que este programa lo cambiara, con lo que guarda el respaldo.";
        if (juntos.Count > 0)
            texto += $" Se deshace a la vez que {string.Join(" y ", juntos)}, porque van en el mismo grupo y por separado podrían dar problemas.";
        if (tarjeta.Reinicio) texto += " Puede que haga falta reiniciar o volver a iniciar sesión para que se note.";
        return DeshacerGrupoAsync(tarjeta.Grupo, "¿Deshacer este ajuste?", texto);
    }

    /// <summary>«Deshacer (H)» de Multimedia: las dos opciones de un valor se deshacen juntas.</summary>
    private Task DeshacerMultimediaAsync(bool reserva)
    {
        string grupo = reserva ? ModuloMultimedia.GrupoReserva : ModuloMultimedia.GrupoRed;
        string texto = (reserva ? "La reserva de procesador (SystemResponsiveness)" : "El límite de red (NetworkThrottlingIndex)") +
            " vuelve a como estaba antes de que este programa lo cambiara, con lo que guarda el respaldo. Hace efecto al " +
            "reiniciar el equipo.";
        return DeshacerGrupoAsync(grupo, "¿Deshacer este cambio?", texto);
    }

    /// <summary>Pregunta y, solo si la persona dice que sí, deshace ese grupo en la ventana de operación.</summary>
    private async Task DeshacerGrupoAsync(string grupo, string titulo, string texto)
    {
        try
        {
            if (_equipo is not Equipo equipo || VentanaPrincipal.Actual is not { } principal) return;
            if (Motor.Simulacion) texto += " " + AvisoSimulacion;
            if (!await ServiciosUi.PreguntarAsync(titulo, texto, "Deshacer", "Cancelar")) return;
            await VentanaOperacion.MostrarAsync(principal, "DESHACER: " + grupo,
                () => Reversion.Deshacer(equipo, new HashSet<string> { grupo }));
        }
        catch (Exception error)
        {
            Fallo("No se ha podido deshacer", error);
        }
    }

    private static void Fallo(string titulo, Exception error)
    {
        Bitacora.Escribir($"Ajustes: {titulo}: {error}");
        ServiciosUi.Avisar(titulo, error.Message, WpfUi.ControlAppearance.Danger, WpfUi.SymbolRegular.ErrorCircle24);
    }
}
