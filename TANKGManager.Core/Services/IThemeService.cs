namespace TANKGManager.Core.Services;

/// <summary>Aplica o tema visual (cor de destaque) na interface.</summary>
public interface IThemeService
{
    /// <summary>Aplica a cor de destaque (formato "#RRGGBB") em toda a interface, imediatamente.</summary>
    void ApplyAccentColor(string hex);
}
