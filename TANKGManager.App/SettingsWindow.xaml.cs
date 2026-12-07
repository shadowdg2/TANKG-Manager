using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Navigation;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.App;

/// <summary>
/// Janela de Configurações. Toda a lógica (cor, salvar, cancelar) está no <see cref="SettingsViewModel"/>;
/// aqui só tratamos o fechamento da janela.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;
    private bool _closeRequestedByViewModel;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.CloseRequested += OnCloseRequested;

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionRun.Text = version is null ? "TANK-G Manager" : $"TANK-G Manager {version.Major}.{version.Minor}.{version.Build}";
    }

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        // Abre o link no navegador padrão do usuário.
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    private void OnCloseRequested(object? sender, EventArgs e)
    {
        _closeRequestedByViewModel = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Fechar pelo "X" equivale a Cancelar: descarta a pré-visualização não salva.
        if (!_closeRequestedByViewModel)
            _viewModel.RevertUnsavedChanges();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.CloseRequested -= OnCloseRequested;
        base.OnClosed(e);
    }
}
