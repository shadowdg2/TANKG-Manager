using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using TANKGManager.Core.Utils;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.App.Controls;

/// <summary>
/// Controle visual do Timeline Editor.
///
/// O code-behind só faz o que é específico de WPF: ler o mouse/teclado, converter a posição
/// do mouse em milissegundos (via <see cref="TimelineMath"/>) e repassar ao
/// <see cref="TimelineEditorViewModel"/>. Nenhuma regra de negócio vive aqui.
/// </summary>
public partial class TimelineEditorControl : UserControl
{
    /// <summary>Distância mínima (px) para um clique virar arrasto, evitando movimentos acidentais.</summary>
    private const double DragThresholdPx = 3;

    private TimelineMarkerViewModel? _dragMarker;
    private double _dragStartX;
    private bool _isDragging;

    private TimelineEditorViewModel? ViewModel => DataContext as TimelineEditorViewModel;

    public TimelineEditorControl()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        TimelineArea.SizeChanged += (_, _) => RedrawRuler();
    }

    #region Clique na trilha vazia → novo marcador

    private async void Track_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        if (ViewModel is not { HasTrack: true } vm) return;

        var ms = ToMilliseconds(e.GetPosition(TimelineArea).X);
        await vm.AddEventAtTimestampAsync(ms);
    }

    #endregion

    #region Marcador: seleção e arrasto

    private void Marker_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Impede que o clique "vaze" para a trilha (o que criaria um novo marcador).
        e.Handled = true;
        Focus();

        if (sender is not FrameworkElement { DataContext: TimelineMarkerViewModel marker } element) return;

        ViewModel?.SelectEvent(marker.Id);

        _dragMarker = marker;
        _dragStartX = e.GetPosition(TimelineArea).X;
        _isDragging = false;
        element.CaptureMouse();
    }

    private void Marker_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragMarker is null || ViewModel is not { } vm) return;

        var x = e.GetPosition(TimelineArea).X;
        if (!_isDragging && Math.Abs(x - _dragStartX) < DragThresholdPx) return;

        _isDragging = true;
        vm.PreviewMove(_dragMarker.Id, ToMilliseconds(x));
    }

    private async void Marker_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var marker = _dragMarker;
        var wasDragging = _isDragging;
        var x = e.GetPosition(TimelineArea).X;

        // Zera o estado ANTES de soltar o mouse: ReleaseMouseCapture dispara LostMouseCapture.
        ResetDragState();
        (sender as UIElement)?.ReleaseMouseCapture();

        if (marker is null || !wasDragging || ViewModel is not { } vm) return;

        // Persistência só acontece aqui, ao soltar o botão.
        await vm.CommitMoveAsync(marker.Id, ToMilliseconds(x));
    }

    private void Marker_LostMouseCapture(object sender, MouseEventArgs e)
    {
        // Captura perdida no meio do arrasto (Alt+Tab, Esc, outra janela): descarta a pré-visualização.
        if (_dragMarker is { } marker && _isDragging)
            ViewModel?.CancelPreview(marker.Id);

        ResetDragState();
    }

    private void ResetDragState()
    {
        _dragMarker = null;
        _isDragging = false;
    }

    #endregion

    #region Teclado

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Dentro do campo de tempo/listas, Delete/Esc/setas são edição normal do próprio campo.
        if (e.OriginalSource is TextBox or ComboBox or ComboBoxItem) return;
        if (ViewModel is not { } vm) return;

        switch (e.Key)
        {
            // Ajuste fino pelo teclado: ←/→ = 10 ms, Shift = 100 ms, Ctrl = 1 s
            case Key.Left or Key.Right when _dragMarker is null && vm.NudgeCommand.CanExecute(null):
            {
                var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 1000L
                         : Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 100L
                         : 10L;
                vm.NudgeCommand.Execute(e.Key == Key.Left ? -step : step);
                e.Handled = true;
                break;
            }

            case Key.Delete when vm.DeleteSelectedEventCommand.CanExecute(null):
                vm.DeleteSelectedEventCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Escape when _dragMarker is not null:
                Mouse.Captured?.ReleaseMouseCapture(); // dispara LostMouseCapture → cancela
                e.Handled = true;
                break;

            case Key.Escape:
                vm.SelectEvent(null);
                e.Handled = true;
                break;
        }
    }

    #endregion

    #region Régua

    /// <summary>Só visual: o botão "Mapas" abre o próprio menu com clique esquerdo.</summary>
    private void MapMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button) return;
        menu.DataContext = button.DataContext;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is INotifyPropertyChanged oldVm)
            oldVm.PropertyChanged -= OnViewModelPropertyChanged;
        if (e.NewValue is INotifyPropertyChanged newVm)
            newVm.PropertyChanged += OnViewModelPropertyChanged;

        RedrawRuler();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TimelineEditorViewModel.TotalDurationMs))
            RedrawRuler();
    }

    private static readonly Brush TickBrush = CreateFrozenBrush(0x55, 0x55, 0x55);
    private static readonly Brush TickLabelBrush = CreateFrozenBrush(0x8A, 0x8A, 0x8A);

    private void RedrawRuler()
    {
        RulerCanvas.Children.Clear();

        var total = ViewModel?.TotalDurationMs ?? 0;
        var width = TimelineArea.ActualWidth;
        var interval = TimelineMath.GetTickIntervalMs(total, width, minPixelsBetweenTicks: 70);
        if (interval <= 0) return;

        for (long t = 0; t <= total; t += interval)
        {
            var x = TimelineMath.MsToPixels(t, total, width);

            RulerCanvas.Children.Add(new Line
            {
                X1 = x, X2 = x, Y1 = 12, Y2 = 18,
                Stroke = TickBrush,
                StrokeThickness = 1
            });

            var label = new TextBlock
            {
                Text = TimelineMath.FormatRulerLabel(t),
                Foreground = TickLabelBrush,
                FontSize = 10
            };
            Canvas.SetLeft(label, x + 3);
            Canvas.SetTop(label, 0);
            RulerCanvas.Children.Add(label);
        }
    }

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    #endregion

    private long ToMilliseconds(double x) =>
        TimelineMath.PixelsToMs(x, ViewModel?.TotalDurationMs ?? 0, TimelineArea.ActualWidth);
}
