using System.Collections.ObjectModel;
using MiOptimizadorWin11.Modulos;
using WpfUi = Wpf.Ui.Controls;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>Una sección de la página de ajustes («Seguro», «Gaming» u «Opcional»), con sus ajustes agrupados por módulo.</summary>
public sealed class AjustesSeccion : Observable
{
    private string _resumen = "";

    internal AjustesSeccion(string titulo, string descripcion, WpfUi.SymbolRegular icono)
    {
        Titulo = titulo;
        Descripcion = descripcion;
        Icono = icono;
    }

    public string Titulo { get; }

    public string Descripcion { get; }

    public WpfUi.SymbolRegular Icono { get; }

    /// <summary>Los módulos del catálogo que tienen ajustes en esta sección, en el orden de la consola.</summary>
    public ObservableCollection<AjustesGrupo> Grupos { get; } = new();

    /// <summary>Por ejemplo, «Ya aplicados: 8 de 12 · Se pueden incluir: 4».</summary>
    public string Resumen { get => _resumen; private set => Poner(ref _resumen, value); }

    /// <summary>Vuelve a contar después de leer.</summary>
    internal void Recontar()
    {
        List<AjustesTarjeta> tarjetas = Grupos.SelectMany(grupo => grupo.Tarjetas).ToList();
        int aplicados = tarjetas.Count(tarjeta => tarjeta.Estado == EstadoAjuste.YaAplicado);
        int incluibles = tarjetas.Count(tarjeta => tarjeta.SePuedeIncluir);
        Resumen = $"Ya aplicados: {aplicados} de {tarjetas.Count}" + (incluibles > 0 ? $" · Se pueden incluir: {incluibles}" : "");
    }
}

/// <summary>Los ajustes de un mismo módulo del catálogo dentro de una sección.</summary>
public sealed class AjustesGrupo
{
    /// <param name="conCabecera">false si es el único grupo de su sección: entonces su nombre no hace falta.</param>
    internal AjustesGrupo(string titulo, WpfUi.SymbolRegular icono, bool conCabecera)
    {
        Titulo = titulo;
        Icono = icono;
        ConCabecera = conCabecera;
    }

    /// <summary>El nombre del módulo sin «MÓDULO N · », por ejemplo «Energía y respuesta».</summary>
    public string Titulo { get; }

    public WpfUi.SymbolRegular Icono { get; }

    public bool ConCabecera { get; }

    public ObservableCollection<AjustesTarjeta> Tarjetas { get; } = new();
}

/// <summary>Una cifra del resumen de arriba, con la misma insignia que su estado: «12 ya aplicados», «3 pendientes»…</summary>
public sealed class AjustesCifra
{
    internal AjustesCifra(string texto, string claveInsignia)
    {
        Texto = texto;
        ClaveInsignia = claveInsignia;
    }

    public string Texto { get; }

    /// <summary>La clave del estilo de la insignia en Recursos/Estilos.xaml.</summary>
    public string ClaveInsignia { get; }
}
