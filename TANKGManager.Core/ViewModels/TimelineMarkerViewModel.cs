using TANKGManager.Core.Models;
using TANKGManager.Core.Utils;
using TANKGManager.Core.Localization;

namespace TANKGManager.Core.ViewModels;

/// <summary>
/// Representação visual de um <see cref="MappingEvent"/> na linha do tempo.
/// O <see cref="MappingEvent"/> é imutável; este wrapper guarda apenas o estado de tela
/// (posição exibida durante o arrasto, seleção e destaque do evento ativo).
/// </summary>
public sealed class TimelineMarkerViewModel : ViewModelBase
{
    private long _displayTimestampMs;
    private bool _isSelected;
    private bool _isActive;

    public MappingEvent Event { get; }

    public Guid Id => Event.Id;

    /// <summary>Código curto do preset (ex.: "1A", "4B", "9D").</summary>
    public string PresetCode => TimelineMath.FormatPresetCode(Event.Bank, Event.Position);

    /// <summary>
    /// Timestamp usado para desenhar o marcador. Igual a <see cref="MappingEvent.TimestampMs"/>,
    /// exceto durante um arrasto, quando acompanha o mouse sem persistir nada.
    /// </summary>
    public long DisplayTimestampMs
    {
        get => _displayTimestampMs;
        set
        {
            if (SetProperty(ref _displayTimestampMs, value))
                OnPropertyChanged(nameof(ToolTipText));
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>Verdadeiro quando este é o evento ativo no SyncEngine (preset atual da pedaleira).</summary>
    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    public string ToolTipText =>
        Loc.T("Marker_Tooltip", PresetCode, Event.ProgramNumber, TimelineMath.FormatTimestamp(DisplayTimestampMs));

    public TimelineMarkerViewModel(MappingEvent mappingEvent)
    {
        Event = mappingEvent ?? throw new ArgumentNullException(nameof(mappingEvent));
        _displayTimestampMs = mappingEvent.TimestampMs;
    }
}
