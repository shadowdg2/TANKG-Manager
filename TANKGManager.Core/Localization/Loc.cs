using System.ComponentModel;
using System.Globalization;

namespace TANKGManager.Core.Localization;

/// <summary>Um idioma disponível no app (código ISO de 2 letras + nome no próprio idioma).</summary>
public sealed record AppLanguage(string Code, string NativeName)
{
    public override string ToString() => NativeName;
}

/// <summary>
/// Traduções da interface. Todo texto visível passa por aqui: <c>Loc.T("Chave")</c> no código
/// e <c>{l:Tr Chave}</c> no XAML.
///
/// O idioma padrão é o do sistema (se suportado; senão, inglês). Trocar de idioma avisa a
/// interface (<see cref="LanguageChanged"/> e o indexador <see cref="Strings"/>), que se atualiza na hora.
/// Antes de <see cref="SetLanguage"/> ser chamado, vale o português (idioma original do projeto),
/// o que mantém os testes independentes do idioma da máquina.
/// </summary>
public static class Loc
{
    /// <summary>Idioma original do projeto: toda chave existe nele.</summary>
    public const string SourceLanguage = "pt";
    public const string FallbackLanguage = "en";

    public static IReadOnlyList<AppLanguage> SupportedLanguages { get; } =
    [
        new("pt", "Português"),
        new("en", "English"),
        new("es", "Español"),
        new("fr", "Français"),
        new("de", "Deutsch")
    ];

    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Tables = new()
    {
        ["pt"] = Translations.Pt,
        ["en"] = Translations.En,
        ["es"] = Translations.Es,
        ["fr"] = Translations.Fr,
        ["de"] = Translations.De
    };

    /// <summary>Código do idioma em uso ("pt", "en", ...).</summary>
    public static string CurrentLanguage { get; private set; } = SourceLanguage;

    /// <summary>Cultura usada para números (ex.: "44,1" em português, "44.1" em inglês).</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(CurrentLanguage == "pt" ? "pt-BR" : CurrentLanguage);

    /// <summary>Fonte para o XAML: <c>{Binding [Chave], Source={x:Static loc:Loc.Strings}}</c>.</summary>
    public static LocalizedStrings Strings { get; } = new();

    /// <summary>Disparado depois que o idioma muda (para recalcular textos montados no código).</summary>
    public static event EventHandler? LanguageChanged;

    /// <summary>Todas as tabelas (usado pelos testes de completude das traduções).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> AllTables => Tables;

    /// <summary>
    /// Decide o idioma: a escolha salva (se suportada) ou, sem escolha, o idioma do sistema;
    /// se o sistema usar um idioma não suportado, inglês.
    /// </summary>
    public static string ResolveLanguage(string? preferred, CultureInfo systemCulture)
    {
        if (IsSupported(preferred)) return preferred!.ToLowerInvariant();
        var system = systemCulture.TwoLetterISOLanguageName.ToLowerInvariant();
        return IsSupported(system) ? system : FallbackLanguage;
    }

    public static bool IsSupported(string? code) =>
        !string.IsNullOrWhiteSpace(code) && Tables.ContainsKey(code.ToLowerInvariant());

    public static void SetLanguage(string code)
    {
        var normalized = IsSupported(code) ? code.ToLowerInvariant() : FallbackLanguage;
        if (normalized == CurrentLanguage) return;
        CurrentLanguage = normalized;
        Strings.RaiseChanged();
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Texto da chave no idioma atual (cai para inglês, depois português, depois a própria chave).</summary>
    public static string T(string key)
    {
        if (Tables[CurrentLanguage].TryGetValue(key, out var text)) return text;
        if (Tables[FallbackLanguage].TryGetValue(key, out text)) return text;
        if (Tables[SourceLanguage].TryGetValue(key, out text)) return text;
        return key;
    }

    /// <summary>Texto com parâmetros: <c>Loc.T("Status_Imported", titulo, artista)</c>.</summary>
    public static string T(string key, params object?[] args) =>
        string.Format(Culture, T(key), args);

    /// <summary>Nome do modo de sincronização no idioma atual.</summary>
    public static string SyncModeName(Models.SyncMode mode) => T("SyncMode_" + mode);
}

/// <summary>Indexador observável usado pelo XAML; avisa todas as ligações quando o idioma muda.</summary>
public sealed class LocalizedStrings : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => Loc.T(key);

    internal void RaiseChanged() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
}
