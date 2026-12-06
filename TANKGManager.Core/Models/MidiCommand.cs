namespace TANKGManager.Core.Models;

public sealed record MidiCommand(int Channel, int ProgramNumber, bool IsProgramChange = true)
{
    // Extensível para Control Change (CC) ou outros tipos no futuro
    public byte StatusByte => (byte)(0xC0 + (Channel - 1)); // Baseado em 1
}
