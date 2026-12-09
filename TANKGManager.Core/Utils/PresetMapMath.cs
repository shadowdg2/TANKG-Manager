using TANKGManager.Core.Models;

namespace TANKGManager.Core.Utils;

/// <summary>Contas dos mapas de presets que seguem a backing.</summary>
public static class PresetMapMath
{
    /// <summary>
    /// Copia os eventos de um mapa da original para o tempo da backing: o mesmo momento da música
    /// está em (tempo original + offset) na backing. O preset de 00:00 continua em 00:00 (é o preset
    /// de entrada). Eventos que cairiam antes do começo da backing viram um só em 00:00: o último
    /// deles, que é o preset que estaria valendo quando a backing começa.
    /// Os eventos devolvidos têm Ids novos e pertencem a <paramref name="newMapId"/>.
    /// </summary>
    public static IReadOnlyList<MappingEvent> ShiftToBackingTime(IEnumerable<MappingEvent> events, long offsetMs, Guid newMapId)
    {
        ArgumentNullException.ThrowIfNull(events);

        var ordered = events.OrderBy(e => e.TimestampMs).ToList();
        var result = new List<MappingEvent>();
        MappingEvent? atStart = null;

        foreach (var ev in ordered)
        {
            var shifted = ev.TimestampMs == 0 ? 0 : ev.TimestampMs + offsetMs;
            if (shifted <= 0)
            {
                atStart = ev; // o mais recente que cai no começo vence
                continue;
            }
            result.Add(new MappingEvent(Guid.NewGuid(), ev.TrackId, shifted, ev.ActionType, ev.Bank, ev.Position, newMapId));
        }

        if (atStart is not null)
            result.Insert(0, new MappingEvent(Guid.NewGuid(), atStart.TrackId, 0, atStart.ActionType, atStart.Bank, atStart.Position, newMapId));

        return result;
    }

    /// <summary>Posição no tempo de um mapa: na backing = original + offset (nunca antes de 00:00).</summary>
    public static long ToMapTime(long originalPositionMs, bool followsBacking, long backingOffsetMs) =>
        followsBacking ? Math.Max(0, originalPositionMs + backingOffsetMs) : originalPositionMs;
}
