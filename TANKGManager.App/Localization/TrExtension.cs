using System.Windows.Data;
using System.Windows.Markup;
using TANKGManager.Core.Localization;

namespace TANKGManager.App.Localization;

/// <summary>
/// Texto traduzido no XAML: <c>Text="{l:Tr Nav_Albums}"</c>.
/// É uma ligação (Binding) ao indexador de <see cref="Loc.Strings"/>; por isso o texto
/// se atualiza sozinho quando o idioma muda nas Configurações.
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension : MarkupExtension
{
    public TrExtension() { }

    public TrExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Loc.Strings, Mode = BindingMode.OneWay }
            .ProvideValue(serviceProvider);
}
