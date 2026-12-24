using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

// Las piezas que enseña la página «Medir y revisar»: filas de la tabla, ajustes que han cambiado y grupos del historial.
// Todas heredan de Observable aunque no cambien: así WPF no se queda enganchado a ellas cuando se vuelven a leer.

/// <summary>Si un dato ha ido a mejor o a peor entre la medida de antes y la de ahora.</summary>
public enum MedirYRevisarTendencia
{
    /// <summary>No hay con qué comparar.</summary>
    SinDatos,

    /// <summary>La diferencia es tan pequeña que puede ser casualidad.</summary>
    Parecido,

    Mejor,

    Peor,
}

/// <summary>Qué pasará con una cosa guardada en la copia si se deshace.</summary>
public enum MedirYRevisarDestino
{
    /// <summary>Vuelve a como estaba.</summary>
    Vuelve,

    /// <summary>No hay nada que devolver: solo se borra de la copia.</summary>
    SeOlvida,

    /// <summary>No se puede devolver desde aquí (por ejemplo, es de otra cuenta de Windows).</summary>
    NoSePuede,

    /// <summary>No se ha podido leer cómo está ahora.</summary>
    NoSeSabe,
}

/// <summary>Una fila de la tabla «Antes y después», con los números ya escritos.</summary>
public sealed class MedirYRevisarFila : Observable
{
    internal MedirYRevisarFila(string nombre, string explicacion, WpfUi.SymbolRegular icono, string antes, string ahora,
        string diferencia, WpfUi.SymbolRegular iconoFlecha, bool hayFlecha, MedirYRevisarTendencia tendencia, string textoTendencia)
    {
        Nombre = nombre;
        Explicacion = explicacion;
        Icono = icono;
        Antes = antes;
        Ahora = ahora;
        Diferencia = diferencia;
        IconoFlecha = iconoFlecha;
        HayFlecha = hayFlecha;
        Tendencia = tendencia;
        TextoTendencia = textoTendencia;
    }

    /// <summary>Lo que se mide, por ejemplo «RAM de los programas».</summary>
    public string Nombre { get; }

    /// <summary>Qué es ese dato, en pocas palabras.</summary>
    public string Explicacion { get; }

    public WpfUi.SymbolRegular Icono { get; }

    /// <summary>El valor de antes con su unidad, o «—» si no hay.</summary>
    public string Antes { get; }

    /// <summary>El valor de ahora con su unidad, o «—» si no hay.</summary>
    public string Ahora { get; }

    /// <summary>Ahora menos antes, con signo y unidad, o «—».</summary>
    public string Diferencia { get; }

    /// <summary>Flecha hacia arriba si ha subido, hacia abajo si ha bajado, o una raya si no ha cambiado.</summary>
    public WpfUi.SymbolRegular IconoFlecha { get; }

    public bool HayFlecha { get; }

    public MedirYRevisarTendencia Tendencia { get; }

    /// <summary>«Mejor», «Peor», «Parecido», «Sin arranque nuevo» o vacío.</summary>
    public string TextoTendencia { get; }

    public bool HayMarca => TextoTendencia.Length > 0;
}

/// <summary>Una de las cosas técnicas de un ajuste que ya no está como la dejó el programa.</summary>
public sealed class MedirYRevisarCambioPerdido : Observable
{
    internal MedirYRevisarCambioPerdido(string ubicacion, string ahora, string loDejaste)
    {
        Ubicacion = ubicacion;
        Ahora = ahora;
        LoDejaste = loDejaste;
    }

    /// <summary>Dónde está (por ejemplo, una clave del Registro o un servicio).</summary>
    public string Ubicacion { get; }

    /// <summary>Cómo está ahora.</summary>
    public string Ahora { get; }

    /// <summary>Cómo lo dejó el programa.</summary>
    public string LoDejaste { get; }
}

/// <summary>Un ajuste que ha cambiado desde que se aplicó, con su casilla para volver a ponerlo.</summary>
public sealed class MedirYRevisarPerdido : Observable
{
    private readonly Action _alCambiar;
    private bool _elegido = true;
    private bool _expandido;

    internal MedirYRevisarPerdido(string titulo, IReadOnlyList<string> ids, IReadOnlyList<MedirYRevisarCambioPerdido> cambios,
        WpfUi.SymbolRegular icono, bool hayQueReiniciar, bool noConsta, Action alCambiar)
    {
        Titulo = titulo;
        Ids = ids;
        Cambios = cambios;
        Icono = icono;
        HayQueReiniciar = hayQueReiniciar;
        NoConsta = noConsta;
        _alCambiar = alCambiar;
        TextoCuantos = cambios.Count == 1 ? "1 cosa ha cambiado" : $"{cambios.Count} cosas han cambiado";
    }

    /// <summary>El ajuste, como lo agrupa la opción U de la consola.</summary>
    public string Titulo { get; }

    public WpfUi.SymbolRegular Icono { get; }

    /// <summary>Lo que ha cambiado de este ajuste: dónde, cómo está ahora y cómo lo dejaste.</summary>
    public IReadOnlyList<MedirYRevisarCambioPerdido> Cambios { get; }

    /// <summary>Por ejemplo, «2 cosas han cambiado».</summary>
    public string TextoCuantos { get; }

    /// <summary>Hace falta reiniciar para que vuelva a hacer efecto.</summary>
    public bool HayQueReiniciar { get; }

    /// <summary>No consta que el cambio se llegara a hacer (respaldos de la versión 1.0 o una operación cerrada a mitad).</summary>
    public bool NoConsta { get; }

    /// <summary>true si la persona quiere volver a ponerlo. Empieza marcado, como el «sí» de la opción U.</summary>
    public bool Elegido
    {
        get => _elegido;
        set
        {
            if (Poner(ref _elegido, value)) _alCambiar();
        }
    }

    /// <summary>Si se ve el detalle. Cuando son pocos, empiezan abiertos: así se ve lo que se va a volver a poner.</summary>
    public bool Expandido { get => _expandido; set => Poner(ref _expandido, value); }

    /// <summary>Los identificadores de sus cambios: lo que se pasa al motor para volver a ponerlos.</summary>
    internal IReadOnlyList<string> Ids { get; }
}

/// <summary>Una cosa guardada en la copia de seguridad, explicada para personas.</summary>
public sealed class MedirYRevisarEntrada : Observable
{
    internal MedirYRevisarEntrada(string ubicacion, string destino, string textoFecha, MedirYRevisarDestino tipo,
        WpfUi.SymbolRegular icono)
    {
        Ubicacion = ubicacion;
        Destino = destino;
        TextoFecha = textoFecha;
        Tipo = tipo;
        Icono = icono;
    }

    public string Ubicacion { get; }

    /// <summary>Qué pasará si se deshace: «Volverá a: …», «No se puede: …» o por qué solo se olvida.</summary>
    public string Destino { get; }

    /// <summary>Cuándo se guardó cómo estaba.</summary>
    public string TextoFecha { get; }

    public MedirYRevisarDestino Tipo { get; }

    public WpfUi.SymbolRegular Icono { get; }
}

/// <summary>Lo que deshace de una vez «Deshacer (H)»: un ajuste, una app de inicio o una cosa suelta.</summary>
public sealed class MedirYRevisarGrupo : Observable
{
    internal MedirYRevisarGrupo(string titulo, string textoResumen, string textoAviso, WpfUi.SymbolRegular icono,
        IReadOnlyList<MedirYRevisarEntrada> entradas, Func<MedirYRevisarGrupo, Task> deshacer, Func<bool> puedeDeshacer)
    {
        Titulo = titulo;
        TextoResumen = textoResumen;
        TextoAviso = textoAviso;
        Icono = icono;
        Entradas = entradas;
        Deshacer = new ComandoAsync(() => deshacer(this), puedeDeshacer);
    }

    /// <summary>El nombre que enseña la opción H. Es también lo que se pasa al motor para deshacerlo.</summary>
    public string Titulo { get; }

    /// <summary>Por ejemplo, «Guardado el 12/12/2026 a las 10:20 · 3 cosas guardadas».</summary>
    public string TextoResumen { get; }

    /// <summary>Lo que no se puede deshacer de este grupo, o vacío.</summary>
    public string TextoAviso { get; }

    public bool HayAviso => TextoAviso.Length > 0;

    public WpfUi.SymbolRegular Icono { get; }

    public IReadOnlyList<MedirYRevisarEntrada> Entradas { get; }

    /// <summary>Pregunta y, si la persona dice que sí, lo deshace en la ventana de operación.</summary>
    public ComandoAsync Deshacer { get; }

    /// <summary>Para los lectores de pantalla: todos los botones dicen «Deshacer (H)».</summary>
    public string NombreDelBoton => "Deshacer " + Titulo;

    internal int CuantasVuelven => Entradas.Count(entrada => entrada.Tipo == MedirYRevisarDestino.Vuelve);

    internal int CuantasNoSePueden =>
        Entradas.Count(entrada => entrada.Tipo is MedirYRevisarDestino.NoSePuede or MedirYRevisarDestino.NoSeSabe);

    internal int CuantasSeOlvidan => Entradas.Count(entrada => entrada.Tipo == MedirYRevisarDestino.SeOlvida);
}
