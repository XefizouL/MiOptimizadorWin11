using MiOptimizadorWin11.Modulos;
using MiOptimizadorWin11.Nucleo;

namespace MiOptimizadorWin11.Pruebas;

/// <summary>
/// Los textos que ve la persona: cada ajuste dice qué ganas, qué pierdes y dónde lo explica Microsoft, ninguno nombra
/// juegos concretos, la explicación de VBS sale igual que antes aunque ahora la ventana pueda leerla por apartados, y las
/// apps que se van a quitar salen con el nombre que conoce la persona.
/// </summary>
public sealed class PruebasTextos : PruebaSimulada
{
    private const string IdWidgets = "registro:" + Dsh + "|AllowNewsAndInterests";

    /// <summary>Los juegos que nombraba la pregunta de MPO hasta la versión 1.1.0. El programa no nombra ninguno.</summary>
    private static readonly string[] JuegosDeAntes = ["Valorant", "CS2", "Warzone", "Cyberpunk"];

    [Fact]
    public void Cada_ajuste_dice_que_ganas_que_pierdes_y_de_donde_sale()
    {
        foreach (Equipo equipo in Equipos())
        {
            List<Ajuste> ajustes = Todos(equipo);

            List<string> incompletos = ajustes
                .Where(ajuste => string.IsNullOrWhiteSpace(ajuste.Ganas)
                    || string.IsNullOrWhiteSpace(ajuste.Pierdes)
                    || string.IsNullOrWhiteSpace(ajuste.Fuente))
                .Select(ajuste => ajuste.Titulo)
                .ToList();
            Assert.Empty(incompletos);

            // Y no se escapa ninguno: todo lo que el programa sabe cambiar sale de esa lista.
            List<string> sinRevisar = Catalogo.Conocidos(equipo)
                .SelectMany(grupo => grupo)
                .Where(conocido => !ajustes.Exists(ajuste => (ajuste.Grupo ?? ajuste.Titulo) == conocido.Titulo
                    && ajuste.Cambios.Any(cambio => cambio.Id == conocido.Cambio.Id)))
                .Select(conocido => $"{conocido.Titulo} · {conocido.Cambio.Id}")
                .ToList();
            Assert.Empty(sinRevisar);
        }
    }

    [Fact]
    public void Ningun_texto_nombra_juegos_concretos()
    {
        foreach (Equipo equipo in Equipos())
        {
            List<string> conJuegos = Todos(equipo)
                .SelectMany(ajuste => Textos(ajuste, equipo))
                .Where(texto => JuegosDeAntes.Any(juego => texto.Contains(juego, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            Assert.Empty(conJuegos);
        }
    }

    [Fact]
    public void Ningun_texto_promete_mas_FPS_ni_cero_telemetria()
    {
        foreach (Equipo equipo in Equipos())
        {
            List<Ajuste> ajustes = Todos(equipo);

            List<string> promesas = ajustes
                .Select(ajuste => ajuste.Ganas ?? "")
                .Where(ganas => ganas.Contains("FPS", StringComparison.OrdinalIgnoreCase)
                    || ganas.Contains("fotogramas", StringComparison.OrdinalIgnoreCase))
                .ToList();
            Assert.Empty(promesas);

            List<string> ceroTelemetria = ajustes
                .SelectMany(ajuste => Textos(ajuste, equipo))
                .Where(texto => texto.Contains("cero telemetría", StringComparison.OrdinalIgnoreCase))
                .ToList();
            Assert.Empty(ceroTelemetria);
        }
    }

    [Fact]
    public void Las_tres_opciones_de_MPO_se_deshacen_juntas()
    {
        Assert.All(Modulo5Juegos.OpcionesMpo(), opcion => Assert.Equal(Modulo5Juegos.SolucionMpo, opcion.Grupo));
    }

    [Fact]
    public void La_explicacion_de_VBS_sale_igual_que_en_la_version_anterior()
    {
        var pantalla = new PantallaGrabada();
        var equipo = new Equipo { EstadoVbs = 2, IntegridadDeMemoria = true };

        using (Consola.Usar(pantalla)) Modulo5Juegos.ExplicarVbs(equipo);

        // Lo que escribía la versión 1.1.0, llamada a llamada.
        string[] antes =
        [
            "Titulo|SEGURIDAD VBS E INTEGRIDAD DE MEMORIA (solo información)",
            "Campo|Seguridad VBS|en marcha",
            "Campo|Integridad de memoria|activada",
            "Seccion|Qué son",
            "Parrafo|4|VBS crea una zona aislada dentro de Windows donde los virus no llegan. La Integridad de memoria " +
                "(HVCI) usa esa zona para impedir que se carguen controladores manipulados.",
            "Seccion|Si la dejas activada",
            "Parrafo|4|Tienes mejor protección. En juegos puede quitar algunos fotogramas: en las pruebas publicadas, " +
                "alrededor de un 5 % de media y entre un 10 % y un 15 % en los peores casos. Se nota más en procesadores antiguos.",
            "Parrafo|4|Desde octubre de 2026, las actualizaciones de Windows la van encendiendo solas en más equipos. " +
                "Si tus juegos van peor desde entonces, puede ser por esto.",
            "Seccion|Si la desactivas",
            "Parrafo|4|Puedes ganar algo de rendimiento, pero a un virus con permisos le resulta más fácil controlar el " +
                "equipo. Además, algunos sistemas antitrampas la piden para dejarte jugar.",
            "Seccion|Dónde se cambia",
            "Parrafo|4|Seguridad de Windows > Seguridad del dispositivo > Detalles de aislamiento del núcleo > " +
                "Integridad de memoria. Después hay que reiniciar. Este programa no lo toca: es decisión tuya.",
        ];
        Assert.Equal(antes, pantalla.Llamadas);

        // La ventana lee los mismos textos por apartados.
        Assert.Equal("Titulo|" + Modulo5Juegos.TituloVbs, antes[0]);
        IEnumerable<string> porApartados = Modulo5Juegos.SeccionesVbs().SelectMany(seccion =>
            seccion.Parrafos.Select(parrafo => "Parrafo|4|" + parrafo).Prepend("Seccion|" + seccion.Titulo));
        Assert.Equal(antes.Skip(3), porApartados);
    }

    [Fact]
    public void Los_Widgets_avisan_cuando_Windows_los_protege()
    {
        Ajuste ajuste = Catalogo.Ajustes(DeMesa()).Single(a => a.Cambios.Any(cambio => cambio.Id == IdWidgets));
        Cambio widgets = Assert.Single(ajuste.Cambios);
        Assert.Null(widgets.Proteccion(widgets.Capturar())); // Sin UCPD, Windows deja cambiarlos.

        Windows.PonerServicio("UCPD", new EstadoServicio(Inicio: 1, Retrasado: false, EnMarcha: true));
        string? proteccion = widgets.Proteccion(widgets.Capturar());
        Assert.NotNull(proteccion);
        Assert.Contains("UCPD", proteccion);
        Assert.Equal(ajuste.Bloqueo(DeMesa()), proteccion); // El mismo aviso en la consola y en la ventana.

        Windows.PonerValor(Dsh, "AllowNewsAndInterests", 0); // Ya estaban apagados: no hay nada que proteger.
        Assert.Null(widgets.Proteccion(widgets.Capturar()));
    }

    [Fact]
    public void Quitar_apps_dice_el_nombre_que_conoces_y_entre_parentesis_el_de_Windows()
    {
        static AppInstalada App(string nombre, bool paraCuentasNuevas = false) =>
            new(nombre, nombre + "_1.0.0.0_x64__8wekyb3d8bbwe", paraCuentasNuevas, Protegida: false);

        // Como las puede dar Windows: desordenadas, con la copia para las cuentas nuevas y con otras mayúsculas.
        List<string> detalle = Modulo2Bloatware.Detalle(
        [
            App("Microsoft.WindowsFeedbackHub"),
            App("Microsoft.BingNews"),
            App("microsoft.bingnews", paraCuentasNuevas: true),
            App("Microsoft.AppQueNoEstaEnLaLista"),
        ]);

        // En el orden de la pregunta y una sola vez cada una. Si saliera alguna que no está en la lista, se enseña también,
        // con el nombre que le da Windows: nunca se quita nada sin enseñarlo antes.
        Assert.Equal(
            ["Noticias (Microsoft.BingNews)", "Centro de opiniones (Microsoft.WindowsFeedbackHub)", "Microsoft.AppQueNoEstaEnLaLista"],
            detalle);

        // Los nombres conocidos son los mismos de la pregunta: salen de la misma lista.
        Accion quitar = Modulo2Bloatware.Limpiezas()[0];
        Assert.Equal("Quitar apps sobrantes", quitar.Titulo);
        Assert.All(Modulo2Bloatware.AppsOpcionales.Where(app => app.Paquete != "Microsoft.GetHelp"),
            app => Assert.Contains(app.Nombre, quitar.Pregunta, StringComparison.Ordinal));

        // Con el Windows simulado, que solo tiene Noticias.
        Assert.Equal(["Noticias (Microsoft.BingNews)"], quitar.Preparar());
        Assert.Empty(Modulo2Bloatware.Limpiezas()[1].Preparar()); // Obtener ayuda no está.
    }

    /// <summary>Un equipo de mesa y un portátil: algunos textos cambian según el equipo.</summary>
    private static Equipo[] Equipos() => [DeMesa(), Portatil()];

    /// <summary>Todo lo que el programa puede cambiar desde sus menús y su ventana: módulos, MPO y Multimedia.</summary>
    private static List<Ajuste> Todos(Equipo equipo) =>
        [.. Catalogo.Ajustes(equipo), .. Modulo5Juegos.OpcionesMpo(), .. Multimedia.Opciones()];

    /// <summary>Todos los textos de un ajuste que puede llegar a leer la persona en ese equipo.</summary>
    private static IEnumerable<string> Textos(Ajuste ajuste, Equipo equipo)
    {
        string?[] textos =
        [
            ajuste.Titulo, ajuste.Explicacion, ajuste.Pregunta(equipo), ajuste.Bloqueo(equipo),
            ajuste.Ganas, ajuste.Pierdes, ajuste.Fuente,
        ];
        return textos.OfType<string>();
    }

    /// <summary>Apunta cada cosa que se enseña, con su tipo, para comparar sin depender del ancho de la consola.</summary>
    private sealed class PantallaGrabada : IPantalla
    {
        public List<string> Llamadas { get; } = [];

        public void Titulo(string texto) => Llamadas.Add("Titulo|" + texto);

        public void Seccion(string texto) => Llamadas.Add("Seccion|" + texto);

        public void Linea(string texto, ConsoleColor? color) => Llamadas.Add("Linea|" + texto);

        public void Parrafo(string texto, int sangria, ConsoleColor? color) => Llamadas.Add($"Parrafo|{sangria}|{texto}");

        public void Escribir(string texto, ConsoleColor? color) => Llamadas.Add("Escribir|" + texto);

        public void Campo(string nombre, string valor, ConsoleColor? color) => Llamadas.Add($"Campo|{nombre}|{valor}");

        public void Opcion(string tecla, string texto) => Llamadas.Add($"Opcion|{tecla}|{texto}");

        public void Bien(string texto) => Llamadas.Add("Bien|" + texto);

        public void Aviso(string texto) => Llamadas.Add("Aviso|" + texto);

        public void Error(string texto) => Llamadas.Add("Error|" + texto);

        public string? LeerOpcion(string mensaje) => null;

        public bool Confirmar(string pregunta, bool sinNadie) => false;

        public void Pausa()
        {
        }
    }
}
