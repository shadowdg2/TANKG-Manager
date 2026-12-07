using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.Tests.Midi;

public sealed class MidiAutoConnectTests
{
    private static readonly MidiOutputDevice Gs = new(0, "Microsoft GS Wavetable Synth");
    private static readonly MidiOutputDevice Tank = new(1, "VALETON TANK-G");
    private static readonly MidiOutputDevice Other = new(2, "USB MIDI Interface");

    [Fact]
    public void Choose_PrefersRememberedDevice()
    {
        Assert.Equal(Other, MidiViewModel.ChooseAutoConnectDevice([Gs, Tank, Other], "usb midi interface"));
    }

    [Fact]
    public void Choose_FallsBackToTankG_WhenRememberedIsMissing()
    {
        Assert.Equal(Tank, MidiViewModel.ChooseAutoConnectDevice([Gs, Other, Tank], "Interface antiga"));
        Assert.Equal(Tank, MidiViewModel.ChooseAutoConnectDevice([Gs, Other, Tank], null));
    }

    [Fact]
    public void Choose_UsesFirstRealDevice_AndNeverTheWindowsSynth()
    {
        Assert.Equal(Other, MidiViewModel.ChooseAutoConnectDevice([Gs, Other], null));
        Assert.Null(MidiViewModel.ChooseAutoConnectDevice([Gs], null));
        Assert.Null(MidiViewModel.ChooseAutoConnectDevice([], null));
    }

    [Fact]
    public void AutoConnect_ConnectsAndRaisesDeviceConnected()
    {
        var connected = false;
        var midi = new Mock<IMidiService>();
        midi.Setup(m => m.GetOutputDevices()).Returns([Gs, Tank]);
        midi.Setup(m => m.Connect(Tank.DeviceIndex)).Callback(() => connected = true);
        midi.SetupGet(m => m.IsConnected).Returns(() => connected);

        var vm = new MidiViewModel(midi.Object);
        string? remembered = null;
        vm.DeviceConnected += (_, name) => remembered = name;

        Assert.True(vm.AutoConnect(null));
        Assert.Equal(Tank, vm.SelectedDevice);
        Assert.Equal("VALETON TANK-G", remembered);
        midi.Verify(m => m.Connect(Gs.DeviceIndex), Times.Never);
    }

    [Fact]
    public void AutoConnect_NoDevice_ReturnsFalseWithHelpfulMessage()
    {
        var midi = new Mock<IMidiService>();
        midi.Setup(m => m.GetOutputDevices()).Returns([Gs]);

        var vm = new MidiViewModel(midi.Object);

        Assert.False(vm.AutoConnect("TANK-G"));
        Assert.Contains("Nenhuma interface MIDI", vm.StatusMessage);
        midi.Verify(m => m.Connect(It.IsAny<int>()), Times.Never);
    }
}
