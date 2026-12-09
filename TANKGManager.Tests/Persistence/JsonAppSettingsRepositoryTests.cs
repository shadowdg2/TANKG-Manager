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
    [InlineData(0.6)]
    [InlineData(0.85)]
    [InlineData(1.3)]
    public async Task SaveThenLoad_RoundTripsAlbumZoom(double zoom)
    {
        var repo = new JsonAppSettingsRepository(FilePath);
        await repo.SaveAsync(new AppSettings("#8B5CF6", AlbumZoom: zoom));

        Assert.Equal(zoom, (await new JsonAppSettingsRepository(FilePath).LoadAsync()).AlbumZoom);
    }

    [Theory]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\" }", 1.0)]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\", \"AlbumZoom\": 0.01 }", 0.6)]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\", \"AlbumZoom\": 40 }", 1.3)]
    public async Task Load_MissingOrOutOfRangeAlbumZoom_IsDefaultOrClamped(string content, double expected)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, content);

        var loaded = await new JsonAppSettingsRepository(FilePath).LoadAsync();

        Assert.Equal(expected, loaded.AlbumZoom);
        Assert.Equal("#8B5CF6", loaded.AccentColorHex);
    }

    [Fact]
    public async Task UpdateAsync_AlbumZoom_KeepsTheOtherFields()
    {
        var repo = new JsonAppSettingsRepository(FilePath);
        await repo.SaveAsync(new AppSettings("#E91E63", Volume: 0.4, Language: "fr", BackingStartMode: AudioSourceMode.Original));

        await repo.UpdateAsync(s => s with { AlbumZoom = 0.7 });

        var loaded = await repo.LoadAsync();
        Assert.Equal(new AppSettings("#E91E63", 0.4, Language: "fr", BackingStartMode: AudioSourceMode.Original, AlbumZoom: 0.7), loaded);
    }

    [Fact]
    public async Task SaveThenLoad_RoundTripsBackingStartMode()
    {
        // Correção: a opção "Músicas com backing track começam em" voltava para Backing ao reabrir o app.
        var repo = new JsonAppSettingsRepository(FilePath);
        await repo.SaveAsync(new AppSettings("#8B5CF6", BackingStartMode: AudioSourceMode.Original));

        Assert.Equal(AudioSourceMode.Original, (await new JsonAppSettingsRepository(FilePath).LoadAsync()).BackingStartMode);
    }

    [Theory]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\" }")]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\", \"BackingStartMode\": \"talvez\" }")]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\", \"BackingStartMode\": \"1\" }")]
    public async Task Load_MissingOrInvalidBackingStartMode_IsBacking(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, content);

        Assert.Equal(AudioSourceMode.Backing, (await new JsonAppSettingsRepository(FilePath).LoadAsync()).BackingStartMode);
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

    [Theory]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.System)]
    public async Task SaveThenLoad_RoundTripsTheme(AppTheme theme)
    {
        var repo = new JsonAppSettingsRepository(FilePath);
        await repo.SaveAsync(new AppSettings("#8B5CF6", Theme: theme));

        Assert.Equal(theme, (await new JsonAppSettingsRepository(FilePath).LoadAsync()).Theme);
    }

    [Theory]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\" }")]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\", \"Theme\": \"neon\" }")]
    [InlineData("{ \"AccentColor\": \"#8B5CF6\", \"Theme\": \"1\" }")]
    public async Task Load_MissingOrInvalidTheme_IsDark(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, content);

        Assert.Equal(AppTheme.Dark, (await new JsonAppSettingsRepository(FilePath).LoadAsync()).Theme);
    }

    [Fact]
    public async Task CountIn_DefaultsOff_AndRoundTrips()
    {
        var repo = new JsonAppSettingsRepository(FilePath);
        await repo.SaveAsync(new AppSettings("#8B5CF6"));
        var defaults = await new JsonAppSettingsRepository(FilePath).LoadAsync();
        Assert.Equal(CountInOptions.Default, defaults.CountInOrDefault);
        Assert.False(defaults.CountInOrDefault.Enabled);
        Assert.Equal(new AppSettings("#8B5CF6"), defaults); // padrão = igual a um AppSettings novo

        var custom = new CountInOptions(Enabled: true, OnStart: true, OnAutoAdvance: false, OnResume: false);
        await repo.SaveAsync(new AppSettings("#8B5CF6", CountIn: custom));
        Assert.Equal(custom, (await new JsonAppSettingsRepository(FilePath).LoadAsync()).CountInOrDefault);
    }

    [Fact]
    public async Task CountIn_BadFields_FallBackToDefaultsIndividually()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath,
            "{ \"AccentColor\": \"#8B5CF6\", \"CountInEnabled\": true, \"CountInOnResume\": \"sim\" }");

        var loaded = (await new JsonAppSettingsRepository(FilePath).LoadAsync()).CountInOrDefault;

        Assert.True(loaded.Enabled);
        Assert.True(loaded.OnResume);
        Assert.True(loaded.OnStart);
    }

    [Fact]
    public async Task ShowBpm_DefaultsOn_AndRoundTrips()
    {
        var repo = new JsonAppSettingsRepository(FilePath);
        await repo.SaveAsync(new AppSettings("#8B5CF6"));
        Assert.True((await new JsonAppSettingsRepository(FilePath).LoadAsync()).ShowBpm);

        await repo.SaveAsync(new AppSettings("#8B5CF6", ShowBpm: false));
        Assert.False((await new JsonAppSettingsRepository(FilePath).LoadAsync()).ShowBpm);
    }
}
