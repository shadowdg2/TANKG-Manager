using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TANKGManager.Tests.Core;

/// <summary>
/// Etapa 8F: as telas usam cores por papel ({DynamicResource Chave}). Estes testes leem os XAML
/// do app como texto e garantem que nenhuma chave usada fique sem cor no tema, e que não voltem
/// cores fixas (#RRGGBB) para as telas — elas pertencem aos dicionários de tema.
/// </summary>
public sealed partial class ThemeResourcesTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string AppDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TANKGManager.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "TANKGManager.App");
    }

    private static IEnumerable<string> ScreenXamlFiles() =>
        Directory.EnumerateFiles(AppDir(), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}Themes{Path.DirectorySeparatorChar}"));

    private static HashSet<string> KeysOf(string file) =>
        XDocument.Load(file).Descendants()
            .Select(e => (string?)e.Attribute(X + "Key"))
            .OfType<string>()
            .ToHashSet();

    [GeneratedRegex(@"\{DynamicResource (\w+)\}")]
    private static partial Regex DynamicResourceRegex();

    [GeneratedRegex("\"#[0-9A-Fa-f]{6,8}\"")]
    private static partial Regex HexColorRegex();

    [Fact]
    public void EveryDynamicBrushUsedOnScreen_ExistsInTheDarkThemeOrApp()
    {
        var available = KeysOf(Path.Combine(AppDir(), "Themes", "Dark.xaml"));
        available.UnionWith(KeysOf(Path.Combine(AppDir(), "App.xaml")));

        var missing = ScreenXamlFiles()
            .SelectMany(f => DynamicResourceRegex().Matches(File.ReadAllText(f))
                .Select(m => (File: Path.GetFileName(f), Key: m.Groups[1].Value)))
            .Where(u => !available.Contains(u.Key))
            .Distinct()
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void Screens_HaveNoFixedColors_ExceptTheAccentDefaults()
    {
        var offenders = ScreenXamlFiles()
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (File: Path.GetFileName(f), Line: i + 1, Text: line)))
            .Where(l => HexColorRegex().IsMatch(l.Text))
            // App.xaml guarda só os valores iniciais da cor de destaque (trocados pelas Configurações).
            .Where(l => !(l.File == "App.xaml" && l.Text.Contains("<SolidColorBrush")))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void LightAndDarkThemes_HaveExactlyTheSameKeys()
    {
        var dark = KeysOf(Path.Combine(AppDir(), "Themes", "Dark.xaml"));
        var light = KeysOf(Path.Combine(AppDir(), "Themes", "Light.xaml"));

        Assert.Empty(dark.Except(light)); // faltando no Claro
        Assert.Empty(light.Except(dark)); // sobrando no Claro
    }
}
