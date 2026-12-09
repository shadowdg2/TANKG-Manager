using System.Windows;
using System.Windows.Input;

namespace TANKGManager.App.Controls;

/// <summary>
/// Barra de título própria (etapa 8E). O estilo <c>TankWindowStyle</c> (App.xaml) desenha o
/// cabeçalho com <see cref="System.Windows.Shell.WindowChrome"/> e liga esta propriedade, que só
/// cuida da parte de janela (nada de regra de negócio):
/// <list type="bullet">
/// <item>os comandos dos botões minimizar / maximizar-restaurar / fechar;</item>
/// <item>a margem quando a janela está maximizada: o Windows estende a janela além da tela pela
/// largura da borda de redimensionar, e sem essa margem o cabeçalho e as bordas ficariam cortados.</item>
/// </list>
/// Arrastar, duplo clique para maximizar, encaixe (Win + setas, arrastar para a borda) e
/// redimensionar pelas bordas continuam sendo do próprio Windows.
/// </summary>
public static class ThemedWindow
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(ThemedWindow), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    /// <summary>Margem do conteúdo: zero normalmente; a borda do sistema quando maximizada.</summary>
    public static readonly DependencyProperty FrameMarginProperty = DependencyProperty.RegisterAttached(
        "FrameMargin", typeof(Thickness), typeof(ThemedWindow), new PropertyMetadata(default(Thickness)));

    public static Thickness GetFrameMargin(DependencyObject d) => (Thickness)d.GetValue(FrameMarginProperty);
    public static void SetFrameMargin(DependencyObject d, Thickness value) => d.SetValue(FrameMarginProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window || e.NewValue is not true) return;

        window.CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand,
            (_, _) => SystemCommands.MinimizeWindow(window),
            (_, a) => a.CanExecute = window.ResizeMode != ResizeMode.NoResize));
        window.CommandBindings.Add(new CommandBinding(SystemCommands.MaximizeWindowCommand,
            (_, _) => SystemCommands.MaximizeWindow(window),
            (_, a) => a.CanExecute = CanResize(window)));
        window.CommandBindings.Add(new CommandBinding(SystemCommands.RestoreWindowCommand,
            (_, _) => SystemCommands.RestoreWindow(window),
            (_, a) => a.CanExecute = CanResize(window)));
        window.CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand,
            (_, _) => SystemCommands.CloseWindow(window)));

        // Janelas que se ajustam ao conteúdo (Configurações e diálogos): o WPF mede o tamanho
        // contando a moldura do Windows, que o WindowChrome removeu, e sobra uma faixa preta à
        // direita e embaixo. Refazer o ajuste depois da primeira exibição corrige a medida.
        window.ContentRendered += (_, _) =>
        {
            var mode = window.SizeToContent;
            if (mode == SizeToContent.Manual) return;
            window.SizeToContent = SizeToContent.Manual;
            window.SizeToContent = mode;
        };

        window.StateChanged += (_, _) => UpdateFrameMargin(window);
        UpdateFrameMargin(window);
    }

    private static bool CanResize(Window window) =>
        window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;

    private static void UpdateFrameMargin(Window window) =>
        SetFrameMargin(window, window.WindowState == WindowState.Maximized
            ? SystemParameters.WindowResizeBorderThickness
            : default);
}
