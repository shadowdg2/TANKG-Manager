using System.Globalization;
using System.Text.RegularExpressions;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;

namespace TANKGManager.Tests.Core;

/// <summary>
/// Os testes que trocam o idioma rodam isolados (sem paralelismo), porque o idioma é global:
/// sem isso, outro teste rodando ao mesmo tempo poderia ver textos em inglês.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LocalizationCollection
{
    public const string Name = "Localization";
}

[Collection(LocalizationCollection.Name)]
public sealed class LocalizationTests : IDisposable
{
    public void Dispose() => Loc.SetLanguage(Loc.SourceLanguage);

    public static TheoryData<string> Languages()
    {
        var data = new TheoryData<string>();
        foreach (var language in Loc.SupportedLanguages) data.Add(language.Code);
        return data;
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryLanguage_HasExactlyTheSameKeysAsPortuguese(string language)
    {
        var source = Loc.AllTables[Loc.SourceLanguage].Keys.ToHashSet();
        var target = Loc.AllTables[language].Keys.ToHashSet();

        Assert.Empty(source.Except(target)); // traduções faltando
        Assert.Empty(target.Except(source)); // chaves sobrando (erro de digitação)
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryTranslation_KeepsTheSamePlaceholdersAndIsNotEmpty(string language)
    {
        static string Placeholders(string text) =>
            string.Join(",", Regex.Matches(text, @"\{(\d+)\}").Select(m => m.Value).Distinct().Order());

        foreach (var (key, sourceText) in Loc.AllTables[Loc.SourceLanguage])
        {
            var text = Loc.AllTables[language][key];
            Assert.False(string.IsNullOrWhiteSpace(text), $"{language}:{key} vazio");
            Assert.True(Placeholders(sourceText) == Placeholders(text), $"{language}:{key} com parâmetros diferentes");
        }
    }

    [Fact]
    public void BitPerfectOutput_KeepsTheSamePrefixInEveryLanguage()
    {
        // O player reconhece o modo bit-perfect por esse prefixo.
        foreach (var language in Loc.SupportedLanguages)
            Assert.StartsWith("Bit-perfect", Loc.AllTables[language.Code]["Output_BitPerfect"]);
    }

    [Theory]
    [InlineData(null, "pt-BR", "pt")]
    [InlineData(null, "es-MX", "es")]
    [InlineData(null, "de-AT", "de")]
    [InlineData(null, "ja-JP", "en")]  // idioma do sistema não suportado → inglês
    [InlineData("fr", "pt-BR", "fr")]  // escolha salva vence o sistema
    [InlineData("EN", "pt-BR", "en")]
    [InlineData("xx", "es-ES", "es")]  // escolha inválida → sistema
    public void ResolveLanguage_PrefersSavedChoiceThenSystemThenEnglish(string? saved, string system, string expected)
    {
        Assert.Equal(expected, Loc.ResolveLanguage(saved, CultureInfo.GetCultureInfo(system)));
    }

    [Fact]
    public void SetLanguage_SwitchesTextsAndNotifiesTheInterface()
    {
        var notified = new List<string?>();
        Loc.Strings.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        var changed = 0;
        void OnChanged(object? s, EventArgs e) => changed++;
        Loc.LanguageChanged += OnChanged;
        try
        {
            Assert.Equal("Todas as Músicas", Loc.Strings["Nav_AllSongs"]);

            Loc.SetLanguage("en");

            Assert.Equal("All Songs", Loc.Strings["Nav_AllSongs"]);
            Assert.Equal("Playing: Numb", Loc.T("Player_Playing", "Numb"));
            Assert.Equal("Rehearsal", Loc.SyncModeName(SyncMode.Rehearsal));
            Assert.Contains("Item[]", notified);
            Assert.Equal(1, changed);

            Loc.SetLanguage("en"); // mesmo idioma: nada a avisar
            Assert.Equal(1, changed);
        }
        finally
        {
            Loc.LanguageChanged -= OnChanged;
        }
    }

    [Fact]
    public void UnknownKey_ReturnsTheKeyItself()
    {
        Assert.Equal("Chave_Inexistente", Loc.T("Chave_Inexistente"));
    }

    [Fact]
    public void Numbers_FollowTheLanguageCulture()
    {
        Assert.Equal("44,1", 44.1.ToString(Loc.Culture));
        Loc.SetLanguage("en");
        Assert.Equal("44.1", 44.1.ToString(Loc.Culture));
    }
}
