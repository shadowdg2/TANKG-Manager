using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.Utils;

namespace TANKGManager.App.Services;

/// <summary>
/// Aplica o visual no app inteiro trocando recursos de Application.Resources. Como as telas usam
/// {DynamicResource ...}, tudo se atualiza na hora, sem reabrir janelas.
/// <list type="bullet">
/// <item><b>Cor de destaque:</b> substitui os pincéis AccentBrush e derivados. Os cálculos
/// (hover, texto com contraste, tom apagado) ficam no <see cref="ColorMath"/> (Core).</item>
/// <item><b>Tema (8F):</b> troca o dicionário Themes/Dark.xaml pelo Themes/Light.xaml (mesmas chaves).
/// Em "Seguir o Windows", lê o modo dos aplicativos no Registro e acompanha as mudanças.</item>
/// </list>
/// </summary>
public sealed class WpfThemeService : IThemeService
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static readonly Uri DarkThemeUri = new("pack://application:,,,/Themes/Dark.xaml", UriKind.Absolute);
    private static readonly Uri LightThemeUri = new("pack://application:,,,/Themes/Light.xaml", UriKind.Absolute);

    private AppTheme _theme = AppTheme.Dark;
    private bool _isLight;
    private RgbColor? _accent;
    private bool _followingSystem;

    public void ApplyAccentColor(string hex)
    {
        if (!ColorMath.TryParseHex(hex, out var accent)) return;
        _accent = accent;

        var resources = Application.Current.Resources;
        var accentBrush = CreateBrush(accent);

        resources["AccentBrush"] = accentBrush;
        resources["AccentHoverBrush"] = CreateBrush(ColorMath.Adjust(accent, _isLight ? -0.12 : 0.12));
        resources["AccentForegroundBrush"] = CreateBrush(ColorMath.GetContrastingForeground(accent));
        resources["AccentMutedBrush"] = CreateBrush(ColorMath.Muted(accent, _isLight));
        resources["InputFocusBorderBrush"] = accentBrush;
    }

    public void ApplyTheme(AppTheme theme)
    {
        _theme = AppThemes.Normalize(theme);
        FollowSystemChanges(_theme == AppTheme.System);
        Refresh();
    }

    /// <summary>Troca o dicionário de cores, se o tema efetivo mudou, e recalcula os tons da cor de destaque.</summary>
    private void Refresh()
    {
        var isLight = AppThemes.IsLight(_theme, SystemUsesLightTheme());
        var merged = Application.Current.Resources.MergedDictionaries;
        var current = merged.FirstOrDefault(IsThemeDictionary);
        var wanted = isLight ? LightThemeUri : DarkThemeUri;

        if (current is null || current.Source != wanted)
        {
            var next = new ResourceDictionary { Source = wanted };
            if (current is null) merged.Add(next);
            else merged[merged.IndexOf(current)] = next;
        }

        _isLight = isLight;
        if (_accent is { } accent) ApplyAccentColor(ColorMath.ToHex(accent)); // hover e tom apagado dependem do fundo
    }

    private static bool IsThemeDictionary(ResourceDictionary d) =>
        d.Source is { } source && source.OriginalString.Contains("Themes/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Modo dos aplicativos no Windows (Configurações > Personalização > Cores). Sem leitura = Escuro.</summary>
    private static bool SystemUsesLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void FollowSystemChanges(bool follow)
    {
        if (follow == _followingSystem) return;
        _followingSystem = follow;
        if (follow) SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        else SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        // A troca Claro/Escuro do Windows chega como "General"; o evento vem de outra thread.
        if (e.Category != UserPreferenceCategory.General) return;
        Application.Current?.Dispatcher.BeginInvoke(() => { if (_theme == AppTheme.System) Refresh(); });
    }

    private static SolidColorBrush CreateBrush(RgbColor color)
    {
        var brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
        brush.Freeze(); // pincel imutável: mais leve e seguro para compartilhar
        return brush;
    }
}
