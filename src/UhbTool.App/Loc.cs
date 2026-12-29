using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>The current language. Bindings made by <see cref="TExtension"/> follow it.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language { get; private set; } = "ar";
    public FlowDirection Flow => Language == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    public string this[string key] => Text.Get(key, Language);

    public static string Get(string key, params object[] args) => Text.Get(key, Instance.Language, args);
    public static string Get(Msg message) => message.In(Instance.Language);

    public static string List(IEnumerable<string> items) => Text.List(items, Instance.Language);

    public void Set(string language)
    {
        Language = language == "en" ? "en" : "ar";
        PropertyChanged?.Invoke(this, new(null));
    }
}

/// <summary>Used in layouts as {app:T key}.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) =>
        new Binding($"[{key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay }.ProvideValue(services);
}
