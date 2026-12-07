using NAudio.Midi;

namespace TANKGManager.Infrastructure.Audio;

/// <summary>
/// Monta mensagens MIDI curtas (short messages) prontas para <c>MidiOut.Send(int)</c>.
/// Separado do <see cref="NAudioMidiService"/> para poder ser testado sem hardware.
/// </summary>
public static class MidiMessageBuilder
{
    /// <summary>
    /// Program Change: status 0xC0 | (canal - 1), dado = número do programa (0..127).
    /// </summary>
    /// <param name="channel">Canal MIDI 1..16.</param>
    /// <param name="programNumber">Número do programa (0..35 na TANK-G).</param>
    public static int ProgramChange(int channel, int programNumber)
        => new PatchChangeEvent(0, channel, programNumber).GetAsShortMessage();
}
