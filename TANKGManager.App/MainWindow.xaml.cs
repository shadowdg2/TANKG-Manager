using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using TANKGManager.Core.Utils;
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
        set
        {
            SyncMappingPanel.DataContext = value;
            // O Timeline Editor compartilha o mesmo SyncMappingViewModel (mesmos eventos/repositório/SyncEngine).
            TimelineEditor.DataContext = value?.Timeline;
        }
    }

    /// <summary>ViewModel da tela de Configurações (cor de destaque).</summary>
    public SettingsViewModel? SettingsViewModel { get; set; }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsViewModel is null) return;
        SettingsViewModel.ClearStatus();
        new SettingsWindow(SettingsViewModel) { Owner = this }.ShowDialog();
    }

    #region Arrastar para reordenar a Setlist

    // O code-behind só lê o mouse; o cálculo da posição fica em ListReorderMath (Core)
    // e a gravação da nova ordem em LibraryViewModel.MoveTrackInSetlistToIndexAsync.
    private const string TrackDragFormat = "TANKG.TrackItem";
    private Point _dragStartPoint;
    private TrackItemViewModel? _dragCandidate;

    private bool CanReorder => DataContext is LibraryViewModel { IsSetlistSelected: true };

    private void FlatTrackList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragCandidate = null;
        if (!CanReorder) return;

        // Cliques em botões (play, ↑, ↓, remover...) continuam funcionando normalmente.
        for (var d = e.OriginalSource as DependencyObject; d is not null && d != FlatTrackList; d = VisualTreeHelper.GetParent(d))
            if (d is ButtonBase) return;

        if ((e.OriginalSource as FrameworkElement)?.DataContext is TrackItemViewModel item)
        {
            _dragCandidate = item;
            _dragStartPoint = e.GetPosition(FlatTrackList);
        }
    }

    private void FlatTrackList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragCandidate is null || e.LeftButton != MouseButtonState.Pressed) return;

        var delta = e.GetPosition(FlatTrackList) - _dragStartPoint;
        if (Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance &&
            Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance) return;

        var item = _dragCandidate;
        _dragCandidate = null;
        DragDrop.DoDragDrop(FlatTrackList, new DataObject(TrackDragFormat, item), DragDropEffects.Move);
        DropIndicator.Visibility = Visibility.Collapsed;
    }

    private void FlatTrackList_DragOver(object sender, DragEventArgs e)
    {
        if (!CanReorder || !e.Data.GetDataPresent(TrackDragFormat))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = DragDropEffects.Move;
        var rows = GetRowBounds();
        var insertion = ListReorderMath.GetInsertionIndex(e.GetPosition(FlatTrackList).Y, rows);

        var y = rows.Count == 0 ? 0
              : insertion < rows.Count ? rows[insertion].Top
              : rows[^1].Top + rows[^1].Height;
        Canvas.SetTop(DropIndicator, y - 2);
        DropIndicator.Width = FlatTrackList.ActualWidth;
        DropIndicator.Visibility = Visibility.Visible;
        e.Handled = true;
    }

    private void FlatTrackList_DragLeave(object sender, DragEventArgs e) =>
        DropIndicator.Visibility = Visibility.Collapsed;

    private async void FlatTrackList_Drop(object sender, DragEventArgs e)
    {
        DropIndicator.Visibility = Visibility.Collapsed;
        if (DataContext is not LibraryViewModel vm || !vm.IsSetlistSelected) return;
        if (e.Data.GetData(TrackDragFormat) is not TrackItemViewModel item) return;

        var insertion = ListReorderMath.GetInsertionIndex(e.GetPosition(FlatTrackList).Y, GetRowBounds());
        var current = vm.DisplayedTracks.IndexOf(item);
        if (current < 0) return;

        await vm.MoveTrackInSetlistToIndexAsync(item, ListReorderMath.InsertionToTargetIndex(current, insertion));
    }

    /// <summary>Topo e altura de cada linha da lista, relativos à própria lista.</summary>
    private List<(double Top, double Height)> GetRowBounds()
    {
        var rows = new List<(double, double)>();
        for (var i = 0; i < FlatTrackList.Items.Count; i++)
        {
            if (FlatTrackList.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement row) continue;
            var top = row.TranslatePoint(new Point(0, 0), FlatTrackList).Y;
            rows.Add((top, row.ActualHeight));
        }
        return rows;
    }

    #endregion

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
