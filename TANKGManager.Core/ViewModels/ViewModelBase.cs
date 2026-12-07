using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace TANKGManager.Core.ViewModels;

/// <summary>
/// Base leve para ViewModels com suporte a INotifyPropertyChanged.
/// </summary>
public abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>Pede à interface para reler todas as propriedades (ex.: depois de trocar o idioma).</summary>
    public void RefreshAllBindings() => OnPropertyChanged(string.Empty);

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
