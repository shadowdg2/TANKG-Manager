using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.Tests.Midi;

public sealed class MidiViewModelTests
{
    private readonly Mock<IMidiService> _mockMidiService;
    private readonly MidiViewModel _sut;

    public MidiViewModelTests()
    {
        _mockMidiService = new Mock<IMidiService>();
        _sut = new MidiViewModel(_mockMidiService.Object);
    }

    [Fact]
    public void CalculatedProgramNumber_CalculatesCorrectly()
    {
        _sut.SelectedBank = 1;
        _sut.SelectedPosition = 1;
        Assert.Equal(0, _sut.CalculatedProgramNumber);

        _sut.SelectedBank = 9;
        _sut.SelectedPosition = 4;
        Assert.Equal(35, _sut.CalculatedProgramNumber);
    }

    [Fact]
    public void SendTestPreset_CallsService()
    {
        _mockMidiService.Setup(s => s.IsConnected).Returns(true);
        _sut.SelectedBank = 2;
        _sut.SelectedPosition = 2;

        _sut.SendTestPresetCommand.Execute(null);

        _mockMidiService.Verify(s => s.SendProgramChange(2, 2), Times.Once);
    }

    [Fact]
    public void ConnectionStateChanged_RaisesCanExecuteChanged()
    {
        // Arrange
        _mockMidiService.Setup(s => s.IsConnected).Returns(false);
        var connectCanExecuteCount = 0;
        var disconnectCanExecuteCount = 0;
        var sendCanExecuteCount = 0;
        
        _sut.ConnectCommand.CanExecuteChanged += (_, _) => connectCanExecuteCount++;
        _sut.DisconnectCommand.CanExecuteChanged += (_, _) => disconnectCanExecuteCount++;
        _sut.SendTestPresetCommand.CanExecuteChanged += (_, _) => sendCanExecuteCount++;

        // Act: Simular mudança de estado de conexão
        _mockMidiService.Raise(m => m.ConnectionStateChanged += null, EventArgs.Empty);

        // Assert
        Assert.Equal(1, connectCanExecuteCount);
        Assert.Equal(1, disconnectCanExecuteCount);
        Assert.Equal(1, sendCanExecuteCount);
    }

    [Fact]
    public void Connect_SetsStatusMessage_AndUpdatesConnectionState()
    {
        // Arrange
        var device = new MidiOutputDevice(0, "TANK-G MIDI");
        _sut.SelectedDevice = device;
        _mockMidiService.Setup(s => s.IsConnected).Returns(true);

        // Act
        _sut.ConnectCommand.Execute(null);

        // Assert
        _mockMidiService.Verify(s => s.Connect(0), Times.Once);
        Assert.Contains("Conectado", _sut.StatusMessage);
    }
}
