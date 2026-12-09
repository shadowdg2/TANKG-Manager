using System.Globalization;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;

namespace TANKGManager.Core.ViewModels;

/// <summary>Uma opção da contagem por música (Seguir o geral / Sempre / Nunca).</summary>
public sealed record CountInModeOption(CountInMode Mode, string DisplayName)
{
    public override string ToString() => DisplayName;
}

/// <summary>
/// Diálogo "BPM..." do botão direito na música (8B): digitar o BPM, detectar pelo áudio,
/// corrigir metade/dobro e escolher se a música conta antes do play. O diálogo só mostra;
/// as regras ficam aqui. Nada é gravado até o usuário confirmar (quem grava é a biblioteca).
/// </summary>
public sealed class BpmEditorViewModel : ViewModelBase
{
    private readonly Track _track;
    private readonly IBpmDetectionService? _detector;
    private CancellationTokenSource? _detectionCts;
    private string _bpmText;
    private CountInMode _countInMode;
    private bool _isDetecting;
    private double _detectionProgress;
    private string _message = string.Empty;

    public BpmEditorViewModel(Track track, IBpmDetectionService? detector)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        _detector = detector;
        _bpmText = track.Bpm is { } bpm ? FormatBpm(bpm) : string.Empty;
        _countInMode = track.CountInMode;

        DetectCommand = new AsyncRelayCommand(DetectAsync, () => CanDetect);
        HalveCommand = new RelayCommand(() => Scale(0.5), () => ParsedBpm is not null);
        DoubleCommand = new RelayCommand(() => Scale(2), () => ParsedBpm is not null);
        ClearCommand = new RelayCommand(() => BpmText = string.Empty, () => BpmText.Length > 0);
    }

    public string TrackTitle => _track.Title;

    /// <summary>Campo do BPM (aceita vírgula ou ponto). Vazio = música sem BPM (sem contagem).</summary>
    public string BpmText
    {
        get => _bpmText;
        set
        {
            if (!SetProperty(ref _bpmText, value ?? string.Empty)) return;
            Message = string.Empty;
            OnPropertyChanged(nameof(ParsedBpm));
            OnPropertyChanged(nameof(IsValid));
            OnPropertyChanged(nameof(BarDurationDisplay));
            HalveCommand.RaiseCanExecuteChanged();
            DoubleCommand.RaiseCanExecuteChanged();
            ClearCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>BPM digitado, já validado (30–300, uma casa decimal); null se vazio ou inválido.</summary>
    public double? ParsedBpm => TryParse(BpmText);

    /// <summary>Pode confirmar: campo vazio (sem BPM) ou um BPM válido.</summary>
    public bool IsValid => string.IsNullOrWhiteSpace(BpmText) || ParsedBpm is not null;

    /// <summary>Ex.: "1 compasso = 2,0 s" (ajuda a conferir o valor).</summary>
    public string BarDurationDisplay => ParsedBpm is { } bpm
        ? Loc.T("Bpm_BarDuration", (CountIn.BarDurationMs(bpm) / 1000).ToString("0.0", Loc.Culture))
        : string.Empty;

    public IReadOnlyList<CountInModeOption> CountInModeOptions =>
    [
        new(CountInMode.FollowGeneral, Loc.T("CountIn_FollowGeneral")),
        new(CountInMode.Always, Loc.T("CountIn_Always")),
        new(CountInMode.Never, Loc.T("CountIn_Never"))
    ];

    public CountInMode CountInMode
    {
        get => _countInMode;
        set => SetProperty(ref _countInMode, Enum.IsDefined(value) ? value : CountInMode.FollowGeneral);
    }

    public bool IsDetecting
    {
        get => _isDetecting;
        private set
        {
            if (!SetProperty(ref _isDetecting, value)) return;
            DetectCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>0 a 1, durante a detecção.</summary>
    public double DetectionProgress
    {
        get => _detectionProgress;
        private set => SetProperty(ref _detectionProgress, value);
    }

    /// <summary>Resultado da detecção, aviso de confiança baixa ou erro.</summary>
    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    /// <summary>A detecção precisa do serviço e do arquivo disponível.</summary>
    public bool CanDetect => _detector is not null && !_track.IsOffline && !IsDetecting;

    public AsyncRelayCommand DetectCommand { get; }
    public RelayCommand HalveCommand { get; }
    public RelayCommand DoubleCommand { get; }
    public RelayCommand ClearCommand { get; }

    /// <summary>Valor a gravar quando o usuário confirma (null = sem BPM).</summary>
    public double? ResultBpm => ParsedBpm;

    public async Task DetectAsync()
    {
        if (!CanDetect) return;

        _detectionCts = new CancellationTokenSource();
        IsDetecting = true;
        DetectionProgress = 0;
        Message = Loc.T("Bpm_Detecting");
        try
        {
            var progress = new Progress<double>(p => DetectionProgress = p);
            var result = await _detector!.DetectAsync(_track.FilePath, progress, _detectionCts.Token);
            BpmText = FormatBpm(result.Bpm);
            Message = result.IsReliable
                ? Loc.T("Bpm_Detected", FormatBpm(result.Bpm))
                : Loc.T("Bpm_DetectedLowConfidence", FormatBpm(result.Bpm));
        }
        catch (OperationCanceledException)
        {
            Message = string.Empty;
        }
        catch (Exception ex)
        {
            Message = Loc.T("Bpm_DetectFailed", ex.Message);
        }
        finally
        {
            _detectionCts.Dispose();
            _detectionCts = null;
            IsDetecting = false;
        }
    }

    /// <summary>Cancela a detecção em andamento (diálogo fechado ou cancelado).</summary>
    public void CancelDetection() => _detectionCts?.Cancel();

    /// <summary>Metade / dobro: corrige a detecção que pegou o andamento pela metade ou em dobro.</summary>
    private void Scale(double factor)
    {
        if (ParsedBpm is not { } bpm) return;
        var scaled = CountIn.NormalizeBpm(bpm * factor);
        if (scaled is null)
        {
            Message = Loc.T("Bpm_OutOfRange", FormatBpm(CountIn.MinBpm), FormatBpm(CountIn.MaxBpm));
            return;
        }
        BpmText = FormatBpm(scaled.Value);
    }

    private static string FormatBpm(double bpm) => bpm.ToString("0.#", Loc.Culture);

    /// <summary>Lê "128,5" ou "128.5" (qualquer idioma) e valida o intervalo.</summary>
    public static double? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var normalized = text.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? CountIn.NormalizeBpm(value)
            : null;
    }
}
