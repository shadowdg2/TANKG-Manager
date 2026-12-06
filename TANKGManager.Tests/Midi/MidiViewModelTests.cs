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
}
