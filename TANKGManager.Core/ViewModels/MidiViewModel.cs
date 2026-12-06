using System.Collections.ObjectModel;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.Core.ViewModels;

public sealed class MidiViewModel : ViewModelBase, IDisposable
{
    private readonly IMidiService _midiService;
    private MidiOutputDevice? _selectedDevice;
    private int _midiChannel = 1;
    private int _selectedBank = 1;
    private int _selectedPosition = 1;
    private string _statusMessage = "MIDI pronto.";
    private bool _disposed;

    public ObservableCollection<MidiOutputDevice> OutputDevices { get; } = [];

    public MidiOutputDevice? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (SetProperty(ref _selectedDevice, value))
            {
                ConnectCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public int MidiChannel
    {
        get => _midiChannel;
        set
        {
            if (SetProperty(ref _midiChannel, Math.Clamp(value, 1, 16)))
            {
                _midiService.MidiChannel = _midiChannel;
            }
        }
    }

    public int SelectedBank
    {
        get => _selectedBank;
        set => SetProperty(ref _selectedBank, Math.Clamp(value, 1, 9));
    }

    public int SelectedPosition
    {
        get => _selectedPosition;
        set => SetProperty(ref _selectedPosition, Math.Clamp(value, 1, 4));
    }

    public int CalculatedProgramNumber => (_selectedBank - 1) * 4 + (_selectedPosition - 1);
    public string PositionLabel => (char)('A' + _selectedPosition - 1) + "";

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsConnected => _midiService.IsConnected;

    public RelayCommand RefreshDevicesCommand { get; }
    public RelayCommand ConnectCommand { get; }
    public RelayCommand DisconnectCommand { get; }
    public RelayCommand SendTestPresetCommand { get; }

    public MidiViewModel(IMidiService midiService)
    {
        _midiService = midiService ?? throw new ArgumentNullException(nameof(midiService));
        _midiService.MidiError += OnMidiError;
        _midiService.ConnectionStateChanged += OnConnectionStateChanged;

        RefreshDevicesCommand = new RelayCommand(RefreshDevices);
        ConnectCommand = new RelayCommand(Connect, () => SelectedDevice is not null && !IsConnected);
        DisconnectCommand = new RelayCommand(Disconnect, () => IsConnected);
        SendTestPresetCommand = new RelayCommand(SendTestPreset, () => IsConnected);
    }

    public void RefreshDevices()
    {
        OutputDevices.Clear();
        var devices = _midiService.GetOutputDevices();
        if (devices == null) return;
        
        foreach (var device in devices)
        {
            OutputDevices.Add(device);
        }
        StatusMessage = "Dispositivos atualizados.";
    }

    private void Connect()
    {
        if (SelectedDevice is null) return;
        _midiService.Connect(SelectedDevice.DeviceIndex);
        
        // Atualiza o status de execução dos comandos após a conexão
        // O event handler OnMidiError/IsConnected change irá atualizar o estado
        StatusMessage = IsConnected ? $"Conectado a {SelectedDevice.Name}" : "Falha ao conectar.";
        OnPropertyChanged(nameof(IsConnected));
        ConnectCommand.RaiseCanExecuteChanged();
        DisconnectCommand.RaiseCanExecuteChanged();
        SendTestPresetCommand.RaiseCanExecuteChanged();
    }

    private void Disconnect()
    {
        _midiService.Disconnect();
        StatusMessage = "Desconectado.";
        OnPropertyChanged(nameof(IsConnected));
        ConnectCommand.RaiseCanExecuteChanged();
        DisconnectCommand.RaiseCanExecuteChanged();
        SendTestPresetCommand.RaiseCanExecuteChanged();
    }

    private void SendTestPreset()
    {
        _midiService.SendProgramChange(SelectedBank, SelectedPosition);
        StatusMessage = $"Enviado PC {CalculatedProgramNumber} (Banco {SelectedBank}, Pos {PositionLabel}).";
    }

    private void OnMidiError(object? sender, string error)
    {
        StatusMessage = $"Erro MIDI: {error}";
        OnPropertyChanged(nameof(IsConnected));
    }

    private void OnConnectionStateChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(IsConnected));
        ConnectCommand.RaiseCanExecuteChanged();
        DisconnectCommand.RaiseCanExecuteChanged();
        SendTestPresetCommand.RaiseCanExecuteChanged();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _midiService.MidiError -= OnMidiError;
        _midiService.ConnectionStateChanged -= OnConnectionStateChanged;
        _midiService.Dispose();
        _disposed = true;
    }
}
