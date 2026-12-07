using TANKGManager.Core.Models;
using TANKGManager.Infrastructure.Persistence;

namespace TANKGManager.Tests.Persistence;

public sealed class JsonAppSettingsRepositoryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"tankg_settings_{Guid.NewGuid():N}");
    private string FilePath => Path.Combine(_dir, "sub", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Load_MissingFile_ReturnsDefault()
    {
        var repo = new JsonAppSettingsRepository(FilePath);
        Assert.Equal(AppSettings.Default, await repo.LoadAsync());
    }

    [Fact]
    public async Task SaveThenLoad_RoundTripsAccentColor()
    {
        var repo = new JsonAppSettingsRepository(FilePath);
        await repo.SaveAsync(new AppSettings("#8B5CF6"));

        Assert.True(File.Exists(FilePath));
        Assert.False(File.Exists(FilePath + ".tmp"));

        var loaded = await new JsonAppSettingsRepository(FilePath).LoadAsync();
        Assert.Equal("#8B5CF6", loaded.AccentColorHex);
    }

    [Theory]
    [InlineData("isto não é json")]
    [InlineData("{ \"AccentColor\": \"azul\" }")]
    [InlineData("{}")]
    public async Task Load_CorruptOrInvalidContent_FallsBackToDefault(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, content);

        var loaded = await new JsonAppSettingsRepository(FilePath).LoadAsync();
        Assert.Equal(AppSettings.Default, loaded);
    }

    [Fact]
    public async Task SaveThenLoad_RoundTripsAllFields()
    {
        var repo = new JsonAppSettingsRepository(FilePath);
        await repo.SaveAsync(new AppSettings("#00BCD4", Volume: 0.62, MidiDeviceName: "TANK-G MIDI", ExclusiveMode: true));

        var loaded = await new JsonAppSettingsRepository(FilePath).LoadAsync();
        Assert.Equal(new AppSettings("#00BCD4", 0.62, "TANK-G MIDI", true), loaded);
    }

    [Fact]
    public async Task UpdateAsync_ChangesOnlyTheGivenFieldAndKeepsTheOthers()
    {
        var repo = new JsonAppSettingsRepository(FilePath);
        await repo.SaveAsync(new AppSettings("#E91E63", Volume: 0.3, MidiDeviceName: "TANK-G"));

        // Duas partes do app gravando ao mesmo tempo (volume e MIDI) não se apagam.
        await Task.WhenAll(
            repo.UpdateAsync(s => s with { Volume = 0.9 }),
            repo.UpdateAsync(s => s with { MidiDeviceName = "Outra" }));

        var loaded = await repo.LoadAsync();
        Assert.Equal("#E91E63", loaded.AccentColorHex);
        Assert.Equal(0.9, loaded.Volume);
        Assert.Equal("Outra", loaded.MidiDeviceName);
    }

    [Fact]
    public async Task Load_OldFileWithOnlyAccentColor_UsesDefaultsForNewFields()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, "{ \"AccentColor\": \"#FFFFFF\" }");

        var loaded = await new JsonAppSettingsRepository(FilePath).LoadAsync();
        Assert.Equal(new AppSettings("#FFFFFF", 1.0, null, false), loaded);
    }

    [Fact]
    public async Task Load_InvalidVolume_IsClampedOrDefaulted()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, "{ \"AccentColor\": \"#FFFFFF\", \"Volume\": 7 }");
        Assert.Equal(1.0, (await new JsonAppSettingsRepository(FilePath).LoadAsync()).Volume);
    }

    [Fact]
    public async Task SaveThenLoad_RoundTripsLanguage()
    {
        var repo = new JsonAppSettingsRepository(FilePath);
        await repo.SaveAsync(new AppSettings("#8B5CF6", Language: "es"));

        Assert.Equal("es", (await repo.LoadAsync()).Language);
    }

    [Theory]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\", \"Language\": \"klingon\" }")]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\" }")]
    public async Task Load_UnknownOrMissingLanguage_MeansSystemLanguage(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, content);

        var loaded = await new JsonAppSettingsRepository(FilePath).LoadAsync();

        Assert.Null(loaded.Language);
        Assert.Equal("#8B5CF6", loaded.AccentColorHex); // um campo ruim não derruba os outros
    }
}
