using TANKGManager.Core.Models;

namespace TANKGManager.Tests.Core;

public sealed class GuitarTuningTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("drop d", "Drop D")]          // afinação comum volta ao nome padrão
    [InlineData("  DROP   C#  ", "Drop C#")]
    [InlineData("dadgad", "DADGAD")]
    [InlineData("Drop A#", "Drop A#")]        // personalizada: só limpa os espaços
    [InlineData(" Open   C6 ", "Open C6")]
    public void Normalize_CleansAndStandardizes(string? input, string? expected)
    {
        Assert.Equal(expected, GuitarTuning.Normalize(input));
    }

    [Fact]
    public void Normalize_RejectsTooLong()
    {
        Assert.Equal(40, GuitarTuning.Normalize(new string('x', 40))!.Length);
        Assert.Throws<ArgumentException>(() => GuitarTuning.Normalize(new string('x', 41)));
    }

    [Fact]
    public void Summarize_SingleVariableOrNone()
    {
        Assert.Equal(new TuningSummary(TuningSummaryKind.None, null), GuitarTuning.Summarize([null, null]));
        Assert.Equal(new TuningSummary(TuningSummaryKind.None, null), GuitarTuning.Summarize([]));

        // Músicas sem afinação não tornam o álbum "Variável".
        Assert.Equal(new TuningSummary(TuningSummaryKind.Single, "Drop D"), GuitarTuning.Summarize(["Drop D", null, "drop d"]));
        Assert.Equal(TuningSummaryKind.Variable, GuitarTuning.Summarize(["Drop D", "E Standard"]).Kind);
    }

    [Fact]
    public void SortForDisplay_CommonFirstThenCustomAlphabetical()
    {
        var sorted = GuitarTuning.SortForDisplay(["Open C6", "Drop C", "E Standard", "drop c", "Baritone B", "Drop D"]);
        Assert.Equal(["E Standard", "Drop D", "Drop C", "Baritone B", "Open C6"], sorted);
    }

    [Fact]
    public void Track_NormalizesTuning_AndWithTuningKeepsTheRest()
    {
        var track = new Track(Guid.NewGuid(), @"C:\M\a.mp3", "h", "Song", "Band", "Album", 3, 1_000, true, DateTimeOffset.UtcNow, "drop d");
        Assert.Equal("Drop D", track.Tuning);

        var changed = track.WithTuning("  ");
        Assert.Null(changed.Tuning);
        Assert.Equal(track.Id, changed.Id);
        Assert.Equal(track.TrackNumber, changed.TrackNumber);
        Assert.True(changed.IsOffline);
    }

    [Fact]
    public void Groups_GoDownToDropG_Have7String_AndNamesAreUnique()
    {
        Assert.Contains("Drop G", GuitarTuning.Presets);
        Assert.Contains("G Standard", GuitarTuning.Presets);
        Assert.Contains("B Standard (7)", GuitarTuning.Presets);
        Assert.Equal(GuitarTuning.Presets.Count, GuitarTuning.Presets.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        Assert.Equal("Tuning_GroupDrop6", GuitarTuning.FindGroup("drop g")!.NameKey);
        Assert.Equal("Tuning_Group7", GuitarTuning.FindGroup("Drop A (7)")!.NameKey);
        Assert.Null(GuitarTuning.FindGroup("Drop A# meio tom")); // personalizada
        Assert.Null(GuitarTuning.FindGroup(null));
        Assert.True(GuitarTuning.IsPreset("DADGAD"));
        Assert.False(GuitarTuning.IsPreset("Open C6"));
    }

    [Fact]
    public void Groups_HaveTranslatedNames()
    {
        foreach (var group in GuitarTuning.Groups)
            Assert.NotEqual(group.NameKey, TANKGManager.Core.Localization.Loc.T(group.NameKey));
    }
}
