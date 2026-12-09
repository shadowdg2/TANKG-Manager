namespace TANKGManager.Core.Models;

/// <summary>Tema visual escolhido nas Configurações (etapa 8F).</summary>
public enum AppTheme
{
    /// <summary>Escuro (o visual original do app).</summary>
    Dark = 0,

    /// <summary>Claro.</summary>
    Light = 1,

    /// <summary>Segue o modo de cor dos aplicativos no Windows (Claro ou Escuro).</summary>
    System = 2
}

/// <summary>Regras do tema, sem depender do WPF.</summary>
public static class AppThemes
{
    /// <summary>Valores desconhecidos (ex.: arquivo de configurações editado) viram Escuro.</summary>
    public static AppTheme Normalize(AppTheme theme) => Enum.IsDefined(theme) ? theme : AppTheme.Dark;

    /// <summary>
    /// O tema que de fato vai para a tela: Claro ou Escuro. "Seguir o Windows" usa
    /// <paramref name="systemUsesLightTheme"/> (o modo dos aplicativos no Windows).
    /// </summary>
    public static bool IsLight(AppTheme theme, bool systemUsesLightTheme) => Normalize(theme) switch
    {
        AppTheme.Light => true,
        AppTheme.System => systemUsesLightTheme,
        _ => false
    };
}
