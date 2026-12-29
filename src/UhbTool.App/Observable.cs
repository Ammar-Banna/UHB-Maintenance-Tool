using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace UhbTool.App;

/// <summary>Something the interface shows and follows.</summary>
public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Tells every binding to read again.</summary>
    public void ChangedAll() => PropertyChanged?.Invoke(this, new(null));

    protected void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Changed(name);
        return true;
    }
}
