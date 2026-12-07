using System.Collections.ObjectModel;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Core.Localization;

namespace TANKGManager.Core.ViewModels;

public sealed class MidiViewModel : ViewModelBase, IDisposable
{
    private readonly IMidiService _midiService;
    private MidiOutputDevice? _selectedDevice;
    private int _midiChannel = 1;
    private int _selectedBank = 1;
    private int _selectedPosition = 1;
    private string _statusMessage = Loc.T("Midi_Ready");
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

    /// <summary>
    /// Depois de uma troca de idioma: refaz a mensagem de estado no idioma novo
    /// (conectado, sem interface ou pronto) e relê os demais textos.
    /// </summary>
    public void RefreshLocalizedText()
    {
        StatusMessage = IsConnected && SelectedDevice is not null ? Loc.T("Midi_Connected", SelectedDevice.Name)
                      : OutputDevices.Count == 0 ? Loc.T("Midi_NoDevice")
                      : Loc.T("Midi_Ready");
        RefreshAllBindings();
    }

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
        StatusMessage = Loc.T("Midi_DevicesRefreshed");
    }

    /// <summary>Disparado após uma conexão bem-sucedida (o app memoriza o nome para a próxima abertura).</summary>
    public event EventHandler<string>? DeviceConnected;

    /// <summary>
    /// Conexão automática ao abrir o app: lista as interfaces e conecta na escolhida por
    /// <see cref="ChooseAutoConnectDevice"/>. Devolve true se conectou.
    /// </summary>
    public bool AutoConnect(string? preferredDeviceName)
    {
        if (IsConnected) return true;

        RefreshDevices();
        var device = ChooseAutoConnectDevice(OutputDevices.ToList(), preferredDeviceName);
        if (device is null)
        {
            StatusMessage = Loc.T("Midi_NoDevice");
            return false;
        }

        SelectedDevice = device;
        Connect();
        return IsConnected;
    }

    /// <summary>
    /// Regra de escolha da conexão automática:
    /// 1) a última interface usada (pelo nome); 2) uma com "TANK" ou "Valeton" no nome;
    /// 3) a primeira interface real. O sintetizador de software do Windows
    /// ("Microsoft GS Wavetable Synth") nunca é escolhido automaticamente.
    /// </summary>
    public static MidiOutputDevice? ChooseAutoConnectDevice(IReadOnlyList<MidiOutputDevice> devices, string? preferredDeviceName)
    {
        ArgumentNullException.ThrowIfNull(devices);

        var real = devices
            .Where(d => !d.Name.Contains("Microsoft GS Wavetable", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (!string.IsNullOrWhiteSpace(preferredDeviceName))
        {
            var remembered = real.FirstOrDefault(d => string.Equals(d.Name, preferredDeviceName, StringComparison.OrdinalIgnoreCase));
            if (remembered is not null) return remembered;
        }

        return real.FirstOrDefault(d => d.Name.Contains("TANK", StringComparison.OrdinalIgnoreCase)
                                     || d.Name.Contains("Valeton", StringComparison.OrdinalIgnoreCase))
            ?? real.FirstOrDefault();
    }

    private void Connect()
    {
        if (SelectedDevice is null) return;
        _midiService.Connect(SelectedDevice.DeviceIndex);
        
        // Atualiza o status de execução dos comandos após a conexão
        // O event handler OnMidiError/IsConnected change irá atualizar o estado
        StatusMessage = IsConnected ? Loc.T("Midi_Connected", SelectedDevice.Name) : Loc.T("Midi_ConnectFailed");
        if (IsConnected) DeviceConnected?.Invoke(this, SelectedDevice.Name);
        OnPropertyChanged(nameof(IsConnected));
        ConnectCommand.RaiseCanExecuteChanged();
        DisconnectCommand.RaiseCanExecuteChanged();
        SendTestPresetCommand.RaiseCanExecuteChanged();
    }

    private void Disconnect()
    {
        _midiService.Disconnect();
        StatusMessage = Loc.T("Midi_Disconnected");
        OnPropertyChanged(nameof(IsConnected));
        ConnectCommand.RaiseCanExecuteChanged();
        DisconnectCommand.RaiseCanExecuteChanged();
        SendTestPresetCommand.RaiseCanExecuteChanged();
    }

    private void SendTestPreset()
    {
        _midiService.SendProgramChange(SelectedBank, SelectedPosition);
        StatusMessage = Loc.T("Midi_Sent", CalculatedProgramNumber, SelectedBank, PositionLabel);
    }

    private void OnMidiError(object? sender, string error)
    {
        StatusMessage = Loc.T("Midi_Error", error);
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
