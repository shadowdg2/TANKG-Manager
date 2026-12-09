using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using TANKGManager.Core.Models;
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
        SettingsViewModel.Player?.RefreshOutputDevices(); // lista atual de saídas de áudio (seção Áudio)
        new SettingsWindow(SettingsViewModel) { Owner = this }.ShowDialog();
    }

    #region Arrastar para reordenar a Setlist

    // O code-behind só lê o mouse; o cálculo da posição fica em ListReorderMath (Core)
    // e a gravação da nova ordem em LibraryViewModel.MoveTrackInSetlistToIndexAsync.
    private const string TrackDragFormat = "TANKG.TrackItem";
    private Point _dragStartPoint;
    private TrackItemViewModel? _dragCandidate;

    private bool CanReorder => DataContext is LibraryViewModel { IsSetlistSelected: true };

    // Rolagem automática: perto da borda de cima/baixo (ou além dela), a lista rola sozinha.
    private const double AutoScrollEdgeZone = 60;  // px de cada borda que ativam a rolagem
    private const double AutoScrollMaxStep = 22;   // px por passo (~730 px/s)
    private DispatcherTimer? _autoScrollTimer;
    private Point? _dragPointInScroll;             // último ponto do mouse, relativo à área visível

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
        StartAutoScroll();
        try
        {
            DragDrop.DoDragDrop(FlatTrackList, new DataObject(TrackDragFormat, item), DragDropEffects.Move);
        }
        finally
        {
            StopAutoScroll();
            DropIndicator.Visibility = Visibility.Collapsed;
        }
    }

    private void StartAutoScroll()
    {
        _dragPointInScroll = null;
        _autoScrollTimer ??= CreateAutoScrollTimer();
        _autoScrollTimer.Start();
    }

    private void StopAutoScroll()
    {
        _autoScrollTimer?.Stop();
        _dragPointInScroll = null;
    }

    private DispatcherTimer CreateAutoScrollTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) =>
        {
            if (_dragPointInScroll is not { } point) return;

            var step = ListReorderMath.GetAutoScrollStep(point.Y, FlatTrackScroll.ViewportHeight, AutoScrollEdgeZone, AutoScrollMaxStep);
            if (step == 0) return;

            var before = FlatTrackScroll.VerticalOffset;
            FlatTrackScroll.ScrollToVerticalOffset(before + step);
            FlatTrackScroll.UpdateLayout();
            if (FlatTrackScroll.VerticalOffset == before) return; // já está no começo/fim

            // O conteúdo andou embaixo do mouse parado: reposiciona a linha de destino.
            var inList = FlatTrackScroll.TranslatePoint(point, FlatTrackList);
            UpdateDropIndicator(inList.Y);
        };
        return timer;
    }

    // Acompanha o mouse na janela inteira: passar da borda da lista (sobre o cabeçalho ou o
    // player) continua rolando na velocidade máxima.
    private void Window_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (_autoScrollTimer?.IsEnabled == true && e.Data.GetDataPresent(TrackDragFormat))
            _dragPointInScroll = e.GetPosition(FlatTrackScroll);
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
        UpdateDropIndicator(e.GetPosition(FlatTrackList).Y);
        e.Handled = true;
    }

    private void UpdateDropIndicator(double mouseYInList)
    {
        var rows = GetRowBounds();
        var insertion = ListReorderMath.GetInsertionIndex(mouseYInList, rows);

        var y = rows.Count == 0 ? 0
              : insertion < rows.Count ? rows[insertion].Top
              : rows[^1].Top + rows[^1].Height;
        Canvas.SetTop(DropIndicator, y - 2);
        DropIndicator.Width = FlatTrackList.ActualWidth;
        DropIndicator.Visibility = Visibility.Visible;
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

        // O Slider (IsMoveToPointEnabled) marca o clique na barra como "tratado" ao pular para o ponto,
        // e aí um PreviewMouseDown comum nunca dispara: o seek não começava e a barra voltava para a
        // posição atual. Com handledEventsToo os dois lados do clique sempre chegam aqui.
        PlaybackSlider.AddHandler(PreviewMouseDownEvent, new MouseButtonEventHandler(PlaybackSlider_PreviewMouseDown), handledEventsToo: true);
        PlaybackSlider.AddHandler(PreviewMouseUpEvent, new MouseButtonEventHandler(PlaybackSlider_PreviewMouseUp), handledEventsToo: true);
        PreviewDragOver += Window_PreviewDragOver;
        PreviewKeyDown += Window_PreviewKeyDown;

        _progressTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _progressTimer.Tick += OnProgressTimerTick;
        _progressTimer.Start();
    }


    /// <summary>
    /// Atalhos de mídia (8A): só traduz a tecla; o que cada atalho faz fica no PlayerViewModel.
    /// Não vale enquanto se digita numa caixa de texto; dentro da timeline, as setas continuam
    /// sendo o ajuste fino dela.
    /// </summary>
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not LibraryViewModel { PlayerViewModel: { } player }) return;
        if (e.OriginalSource is TextBox or ComboBox or ComboBoxItem or PasswordBox) return;

        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        var inTimeline = e.OriginalSource is DependencyObject source && TimelineEditor.IsAncestorOf(source);
        MediaShortcut? shortcut = e.Key switch
        {
            Key.MediaPlayPause => MediaShortcut.PlayPause,
            Key.MediaNextTrack => MediaShortcut.Next,
            Key.MediaPreviousTrack => MediaShortcut.Previous,
            Key.Space when Keyboard.Modifiers == ModifierKeys.None => MediaShortcut.PlayPause,
            Key.Up when ctrl => MediaShortcut.VolumeUp,
            Key.Down when ctrl => MediaShortcut.VolumeDown,
            Key.Right when ctrl && !inTimeline => MediaShortcut.Next,
            Key.Left when ctrl && !inTimeline => MediaShortcut.Previous,
            _ => null
        };

        if (shortcut is { } s && player.ExecuteShortcut(s))
            e.Handled = true;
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
