using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MiOptimizadorWin11.Ventana.Modelos;

/// <summary>
/// Base de los modelos de las páginas (las clases con los datos que enseña cada página). Cuando cambia un dato, avisa a la
/// página para que lo vuelva a dibujar.
/// </summary>
public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Cambia el campo y avisa, solo si el valor es distinto.</summary>
    /// <returns>true si ha cambiado.</returns>
    protected bool Poner<T>(ref T campo, T valor, [CallerMemberName] string? nombre = null)
    {
        if (EqualityComparer<T>.Default.Equals(campo, valor)) return false;
        campo = valor;
        if (nombre is not null) Avisar(nombre);
        return true;
    }

    /// <summary>Avisa de que ha cambiado un dato (también los calculados a partir de otros).</summary>
    protected void Avisar(string nombre) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nombre));
}
