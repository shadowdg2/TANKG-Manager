using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>Aplica o tema visual (cor de destaque e tema Escuro/Claro) na interface.</summary>
public interface IThemeService
{
    /// <summary>Aplica a cor de destaque (formato "#RRGGBB") em toda a interface, imediatamente.</summary>
    void ApplyAccentColor(string hex);

    /// <summary>
    /// Aplica o tema (Escuro / Claro / Seguir o Windows) em toda a interface, imediatamente.
    /// Em "Seguir o Windows", acompanha sozinho as trocas de modo feitas no Windows.
    /// </summary>
    void ApplyTheme(AppTheme theme);
}
