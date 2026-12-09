using System.ComponentModel;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;

namespace TANKGManager.Core.ViewModels;

/// <summary>
/// Botão "Alinhar automaticamente" da faixa Backing (etapa 7E): analisa em segundo plano, mostra
/// o progresso e a confiança, aplica o offset só se a confiança for boa (senão pergunta), avisa
/// se a backing deriva (sugerindo o mapa da backing) e permite desfazer.
/// Os botões de ajuste manual do offset continuam funcionando como antes.
/// </summary>
public sealed class BackingAlignmentViewModel : ViewModelBase
{
    private readonly PlayerViewModel _player;
    private readonly IBackingAlignmentService _service;
    private readonly IUserInteractionService _interaction;
    private CancellationTokenSource? _cts;
    private bool _isBusy;
    private int _progressPercent;
    private string _statusText = string.Empty;
    private (Guid TrackId, long PreviousOffsetMs)? _undo;

    public AsyncRelayCommand AlignCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand UndoCommand { get; }

    public BackingAlignmentViewModel(PlayerViewModel player, IBackingAlignmentService service, IUserInteractionService interaction)
    {
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _interaction = interaction ?? throw new ArgumentNullException(nameof(interaction));

        AlignCommand = new AsyncRelayCommand(AlignAsync, () => !IsBusy && _player.HasBacking);
        CancelCommand = new RelayCommand(_ => _cts?.Cancel(), _ => IsBusy);
        UndoCommand = new RelayCommand(_ => Undo(), _ => CanUndo);

        _player.PropertyChanged += OnPlayerPropertyChanged;
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(IsIdle));
            AlignCommand.RaiseCanExecuteChanged();
            CancelCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsIdle => !IsBusy;

    public int ProgressPercent
    {
        get => _progressPercent;
        private set => SetProperty(ref _progressPercent, value);
    }

    /// <summary>Resultado ou andamento, mostrado ao lado do botão.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Há um alinhamento automático desta música que pode ser desfeito.</summary>
    public bool CanUndo => _undo is { } undo && undo.TrackId == _player.CurrentTrack?.Id;

    public async Task AlignAsync()
    {
        if (IsBusy || _player.CurrentTrack is not { } track || _player.CurrentBacking is not { } backing)
            return;
        if (track.IsOffline || backing.IsOffline)
        {
            StatusText = Loc.T("Align_Offline");
            return;
        }

        var cts = new CancellationTokenSource();
        _cts = cts;
        IsBusy = true;
        ProgressPercent = 0;
        StatusText = Loc.T("Align_Analyzing", 0);
        var progress = new Progress<double>(p =>
        {
            if (!ReferenceEquals(_cts, cts)) return;
            ProgressPercent = (int)Math.Round(Math.Clamp(p, 0, 1) * 100);
            StatusText = Loc.T("Align_Analyzing", ProgressPercent);
        });

        try
        {
            var result = await _service.AnalyzeAsync(track.FilePath, backing.FilePath, progress, cts.Token);
            if (_player.CurrentTrack?.Id != track.Id)
                return; // a música mudou durante a análise: o resultado não vale para a nova
            ApplyResult(track, result);
        }
        catch (OperationCanceledException)
        {
            StatusText = Loc.T("Align_Canceled");
        }
        catch (InvalidOperationException ex)
        {
            StatusText = Loc.T("Align_Failed");
            _interaction.ShowError(Loc.T("Align_ErrorTitle"), ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_cts, cts)) _cts = null;
            cts.Dispose();
            IsBusy = false;
        }
    }

    private void ApplyResult(Track track, BackingAlignmentResult result)
    {
        var suggested = PlayerViewModel.FormatOffset(result.OffsetMs);
        var confidence = (int)Math.Round(result.Confidence * 100);

        // Confiança baixa: não aplica sozinho.
        if (!result.IsReliable &&
            !_interaction.Confirm(Loc.T("Dlg_AlignLowTitle"), Loc.T("Dlg_AlignLowText", suggested, confidence)))
        {
            StatusText = Loc.T("Align_NotApplied", suggested, confidence);
            return;
        }

        _undo = (track.Id, _player.BackingOffsetMs);
        _player.BackingOffsetMs = result.OffsetMs;
        StatusText = Loc.T("Align_Applied", suggested, confidence);
        RaiseUndoChanged();

        if (result.HasDrift)
        {
            var lines = string.Join(Environment.NewLine, result.ReliableSegments.Select(s =>
                $"• {FormatTime(s.OriginalPositionMs)} → {PlayerViewModel.FormatOffset(s.OffsetMs)}"));
            _interaction.ShowInfo(Loc.T("Dlg_AlignDriftTitle"),
                Loc.T("Dlg_AlignDriftText", PlayerViewModel.FormatOffset(result.DriftMs), lines));
        }
    }

    /// <summary>Volta ao offset de antes do alinhamento automático.</summary>
    public void Undo()
    {
        if (!CanUndo || _undo is not { } undo) return;
        _player.BackingOffsetMs = undo.PreviousOffsetMs;
        _undo = null;
        StatusText = Loc.T("Align_Undone", PlayerViewModel.FormatOffset(undo.PreviousOffsetMs));
        RaiseUndoChanged();
    }

    private void RaiseUndoChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        UndoCommand.RaiseCanExecuteChanged();
    }

    private void OnPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PlayerViewModel.CurrentTrack):
                // Outra música: cancela a análise e esquece o desfazer e a mensagem da anterior.
                _cts?.Cancel();
                _undo = null;
                StatusText = string.Empty;
                RaiseUndoChanged();
                AlignCommand.RaiseCanExecuteChanged();
                break;
            case nameof(PlayerViewModel.HasBacking):
                AlignCommand.RaiseCanExecuteChanged();
                break;
        }
    }

    private static string FormatTime(long ms)
    {
        var time = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return $"{(int)time.TotalMinutes}:{time.Seconds:00}";
    }
}
