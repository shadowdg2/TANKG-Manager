using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

public interface IMidiService : IDisposable
{
    bool IsConnected { get; }
    MidiOutputDevice? ConnectedDevice { get; }
    int MidiChannel { get; set; }

    event EventHandler<string>? MidiError;
    event EventHandler? ConnectionStateChanged;

    IReadOnlyList<MidiOutputDevice> GetOutputDevices();
    void Connect(int deviceIndex);
    void Disconnect();
    void SendProgramChange(int bank, int position);
    void SendCommand(MidiCommand command);
}
