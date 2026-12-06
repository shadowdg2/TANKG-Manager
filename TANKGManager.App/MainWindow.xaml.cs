using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.App;

/// <summary>
/// Janela principal da biblioteca musical.
/// </summary>
public partial class MainWindow : Window
{
    private readonly DispatcherTimer _progressTimer;

    public MidiViewModel? MidiViewModel
    {
        get => MidiPanel.DataContext as MidiViewModel;
        set => MidiPanel.DataContext = value;
    }

    public SyncMappingViewModel? SyncMappingViewModel
    {
        get => SyncMappingPanel.DataContext as SyncMappingViewModel;
        set => SyncMappingPanel.DataContext = value;
    }

    public MainWindow()
    {
        InitializeComponent();

        _progressTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _progressTimer.Tick += OnProgressTimerTick;
        _progressTimer.Start();
    }


    private void OnProgressTimerTick(object? sender, EventArgs e)
    {
        if (DataContext is LibraryViewModel libraryVm)
        {
            libraryVm.PlayerViewModel?.UpdateProgress();
            
            // Atualizar Sincronização
            SyncMappingViewModel?.UpdateSyncPosition();
        }
    }

    private void PlaybackSlider_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (DataContext is LibraryViewModel libraryVm)
        {
            libraryVm.PlayerViewModel?.BeginSeek();
        }
    }

    private void PlaybackSlider_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (sender is Slider slider && DataContext is LibraryViewModel libraryVm)
        {
            libraryVm.PlayerViewModel?.CommitSeek((long)slider.Value);
        }
    }

    private void PlaybackSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Garante que o ViewModel entre em modo seeking se o usuário clicar diretamente na barra
        if (DataContext is LibraryViewModel libraryVm)
        {
            libraryVm.PlayerViewModel?.BeginSeek();
        }
    }

    private void PlaybackSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        // Se o usuário clicar e soltar na barra (sem drag), commitamos a nova posição
        if (sender is Slider slider && DataContext is LibraryViewModel libraryVm && libraryVm.PlayerViewModel != null)
        {
            if (libraryVm.PlayerViewModel.IsSeeking)
            {
                libraryVm.PlayerViewModel.CommitSeek((long)slider.Value);
            }
        }
    }
}
