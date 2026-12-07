using TANKGManager.Infrastructure.Audio;

namespace TANKGManager.Tests.Midi;

/// <summary>
/// Garante que a mensagem Program Change continua byte-a-byte idêntica à validada na TANK-G
/// (status 0xC0 | canal-1, dado = número do programa) após a troca da API obsoleta MidiMessage.
/// </summary>
public sealed class MidiMessageBuilderTests
{
    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 35)]
    [InlineData(10, 17)]
    [InlineData(16, 5)]
    public void ProgramChange_ProducesStandardShortMessage(int channel, int program)
    {
        var expected = (0xC0 | (channel - 1)) | (program << 8);

        Assert.Equal(expected, MidiMessageBuilder.ProgramChange(channel, program));
    }
}
