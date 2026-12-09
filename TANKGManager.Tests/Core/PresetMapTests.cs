using TANKGManager.Core.Models;

namespace TANKGManager.Tests.Core;

public sealed class PresetMapTests
{
    private static readonly Guid Track = Guid.NewGuid();

    private static PresetMap Map(string name, bool active = false, int order = 0) =>
        new(Guid.NewGuid(), Track, name, order, active);

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("  Solo   da   ponte ", "Solo da ponte")]
    public void NormalizeName_CleansSpaces(string? input, string? expected)
    {
        Assert.Equal(expected, PresetMap.NormalizeName(input));
    }

    [Fact]
    public void NormalizeName_RejectsTooLong_AndConstructorRequiresName()
    {
        Assert.Equal(40, PresetMap.NormalizeName(new string('x', 40))!.Length);
        Assert.Throws<ArgumentException>(() => PresetMap.NormalizeName(new string('x', 41)));
        Assert.Throws<ArgumentException>(() => Map("  "));
        Assert.True(PresetMap.IsSameName(" base ", "BASE"));
        Assert.False(PresetMap.IsSameName("Base", "Solo"));
    }

    [Fact]
    public void ChooseForPlayback_SetlistNameWins_ThenActive_ThenFirst()
    {
        var main = Map("Principal", order: 0);
        var baseMap = Map("Base", active: true, order: 1);
        var solo = Map("Solo", order: 2);
        IReadOnlyList<PresetMap> maps = [main, baseMap, solo];

        Assert.Same(solo, PresetMap.ChooseForPlayback(maps, "solo"));       // pedido pela setlist
        Assert.Same(baseMap, PresetMap.ChooseForPlayback(maps, "Teclado"));  // música não tem: usa o ativo
        Assert.Same(baseMap, PresetMap.ChooseForPlayback(maps, null));
        Assert.Same(main, PresetMap.ChooseForPlayback([main, solo], null));  // nenhum ativo: o primeiro
        Assert.Null(PresetMap.ChooseForPlayback([], "Base"));
    }

    [Fact]
    public void Setlist_KeepsPresetMapNameAcrossCopies()
    {
        var setlist = new Setlist(Guid.NewGuid(), "Show", DateTimeOffset.UtcNow, AudioSourceMode.Original, "  Base ");
        Assert.Equal("Base", setlist.PresetMapName);
        Assert.Equal("Base", setlist.WithName("Outro").PresetMapName);
        Assert.Equal("Base", setlist.WithBackingStartMode(null).PresetMapName);
        Assert.Null(setlist.WithPresetMapName(" ").PresetMapName);
        Assert.Equal(AudioSourceMode.Original, setlist.WithPresetMapName("Solo").BackingStartMode);
    }

    [Fact]
    public void MappingEvent_CopyToMap_GetsNewIdAndKeepsPreset()
    {
        var mapId = Guid.NewGuid();
        var ev = new MappingEvent(Guid.NewGuid(), Track, 1_000, MidiActionType.ProgramChange, 3, 2);
        Assert.Null(ev.MapId);

        var copy = ev.CopyToMap(mapId);
        Assert.NotEqual(ev.Id, copy.Id);
        Assert.Equal(mapId, copy.MapId);
        Assert.Equal((3, 2, 1_000L), (copy.Bank!.Value, copy.Position!.Value, copy.TimestampMs));
        Assert.Equal(ev.Id, ev.WithMapId(mapId).Id);
    }
}
