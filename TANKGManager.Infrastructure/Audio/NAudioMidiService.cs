using System.Runtime.Versioning;
using NAudio.Midi;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.Localization;

namespace TANKGManager.Infrastructure.Audio;

[SupportedOSPlatform("windows")]
public sealed class NAudioMidiService : IMidiService
{
    private readonly object _syncLock = new();
    private MidiOut? _midiOut;
    private int _midiChannel = 1;
    private bool _disposed;

    public bool IsConnected => _midiOut is not null;
    public MidiOutputDevice? ConnectedDevice { get; private set; }
    public int MidiChannel
    {
        get => _midiChannel;
        set => _midiChannel = Math.Clamp(value, 1, 16);
    }

    public event EventHandler<string>? MidiError;
    public event EventHandler? ConnectionStateChanged;

    public IReadOnlyList<MidiOutputDevice> GetOutputDevices()
    {
        var devices = new List<MidiOutputDevice>();
        for (int i = 0; i < MidiOut.NumberOfDevices; i++)
        {
            devices.Add(new MidiOutputDevice(i, MidiOut.DeviceInfo(i).ProductName));
        }
        return devices;
    }

    public void Connect(int deviceIndex)
    {
        lock (_syncLock)
        {
            DisconnectLocked();
            try
            {
                _midiOut = new MidiOut(deviceIndex);
                ConnectedDevice = GetOutputDevices().FirstOrDefault(d => d.DeviceIndex == deviceIndex);
                ConnectionStateChanged?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                MidiError?.Invoke(this, Loc.T("Midi_ConnectError", ex.Message));
                ConnectionStateChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public void Disconnect()
    {
        lock (_syncLock)
        {
            DisconnectLocked();
            ConnectionStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void DisconnectLocked()
    {
        _midiOut?.Dispose();
        _midiOut = null;
        ConnectedDevice = null;
    }

    public void SendProgramChange(int bank, int position)
    {
        int programNumber = (bank - 1) * 4 + (position - 1);
        SendCommand(new MidiCommand(_midiChannel, programNumber));
    }

    public void SendCommand(MidiCommand command)
    {
        lock (_syncLock)
        {
            if (_midiOut is null) return;
            try
            {
                _midiOut.Send(MidiMessageBuilder.ProgramChange(command.Channel, command.ProgramNumber));
            }
            catch (Exception ex)
            {
                MidiError?.Invoke(this, Loc.T("Midi_SendError", ex.Message));
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        lock (_syncLock)
        {
            DisconnectLocked();
        }
        _disposed = true;
    }
}
