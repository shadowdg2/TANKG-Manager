using System.Globalization;
using Moq;
using TANKGManager.Core.Localization;
using TANKGManager.Tests.Core;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.Utils;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.Tests.ViewModels;

[Collection(LocalizationCollection.Name)]
public sealed class SettingsViewModelTests : IDisposable
{
    public void Dispose() => Loc.SetLanguage(Loc.SourceLanguage);

    private readonly Mock<IAppSettingsRepository> _repository = new();
    private readonly Mock<IThemeService> _theme = new();
    private readonly Mock<IAudioEngine> _engine = new();
    private readonly List<string> _applied = [];
    private AppSettings _stored = new("#8B5CF6", Volume: 0.4, MidiDeviceName: "TANK-G");

    public SettingsViewModelTests()
    {
        _theme.Setup(t => t.ApplyAccentColor(It.IsAny<string>())).Callback<string>(_applied.Add);
        _engine.SetupProperty(e => e.ExclusiveMode);
        _repository.Setup(r => r.LoadAsync()).ReturnsAsync(() => _stored);
        _repository.Setup(r => r.UpdateAsync(It.IsAny<Func<AppSettings, AppSettings>>()))
                   .Returns((Func<AppSettings, AppSettings> update) => Task.FromResult(_stored = update(_stored)));
    }

    private SettingsViewModel CreateSut(string systemCulture = "pt-BR") =>
        new(_repository.Object, _theme.Object, _engine.Object, CultureInfo.GetCultureInfo(systemCulture));

    [Fact]
    public async Task BackingStartMode_IsLoadedSavedAndAnnounced()
    {
        _stored = _stored with { BackingStartMode = AudioSourceMode.Original };
        var announced = new List<AudioSourceMode>();
        var sut = CreateSut();
        sut.SettingsApplied += (_, s) => announced.Add(s.BackingStartMode);

        await sut.InitializeAsync();
        Assert.Equal(AudioSourceMode.Original, sut.BackingStartMode);
        Assert.Equal([AudioSourceMode.Original], announced);
        Assert.Equal(2, sut.BackingStartOptions.Count);

        sut.BackingStartMode = AudioSourceMode.Backing;
        Assert.True(sut.HasUnsavedChanges);
        await sut.SaveAsync();

        Assert.Equal(AudioSourceMode.Backing, _stored.BackingStartMode);
        Assert.Equal(AudioSourceMode.Backing, announced.Last());

        // Cancelar volta ao salvo.
        sut.BackingStartMode = AudioSourceMode.Original;
        sut.Cancel();
        Assert.Equal(AudioSourceMode.Backing, sut.BackingStartMode);
    }

    [Fact]
    public void Constructor_StartsWithDefaultGreenWithoutApplyingTheme()
    {
        var sut = CreateSut();
        Assert.Equal(ColorMath.DefaultAccentHex, sut.AccentHex);
        Assert.Empty(_applied);
    }

    [Fact]
    public async Task InitializeAsync_LoadsSavedColorAndAppliesIt()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();

        Assert.Equal("#8B5CF6", sut.AccentHex);
        Assert.Equal("#8B5CF6", sut.HexText);
        Assert.Equal("#8B5CF6", _applied.Last());
        Assert.False(sut.HasUnsavedChanges);
    }

    [Fact]
    public async Task ChangingHue_AppliesLivePreviewAndUpdatesHexText()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();

        sut.Saturation = 1;
        sut.Value = 1;
        sut.Hue = 0;

        Assert.Equal("#FF0000", sut.AccentHex);
        Assert.Equal("#FF0000", sut.HexText);
        Assert.Equal("#FF0000", _applied.Last());
        Assert.True(sut.HasUnsavedChanges);
    }

    [Fact]
    public async Task TypingValidHex_UpdatesWheel_InvalidHexIsIgnored()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();

        sut.HexText = "#0000F";   // incompleto: ignorado
        Assert.Equal("#8B5CF6", sut.AccentHex);

        sut.HexText = "#0000FF";
        Assert.Equal("#0000FF", sut.AccentHex);
        Assert.Equal(240, sut.Hue, 6);
        Assert.Equal(1, sut.Saturation, 6);
        Assert.Equal("#0000FF", sut.HexText);
    }

    [Fact]
    public async Task SelectPreset_And_Reset_ChangeTheColor()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();

        sut.SelectPresetCommand.Execute("#FFC107");
        Assert.Equal("#FFC107", sut.AccentHex);
        Assert.Equal("#000000", sut.AccentForegroundHex);

        sut.ResetCommand.Execute(null);
        Assert.Equal(ColorMath.DefaultAccentHex, sut.AccentHex);
    }

    [Fact]
    public async Task Save_PersistsColorAndRequestsClose()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();
        var closed = false;
        sut.CloseRequested += (_, _) => closed = true;

        sut.SelectPresetCommand.Execute("#E91E63");
        await sut.SaveAsync();

        Assert.Equal("#E91E63", _stored.AccentColorHex);
        Assert.Equal(0.4, _stored.Volume);           // outros campos preservados
        Assert.Equal("TANK-G", _stored.MidiDeviceName);
        Assert.False(sut.HasUnsavedChanges);
        Assert.True(closed);
    }

    [Fact]
    public async Task Save_Failure_ShowsMessageAndKeepsWindowOpen()
    {
        _repository.Setup(r => r.UpdateAsync(It.IsAny<Func<AppSettings, AppSettings>>())).ThrowsAsync(new IOException("disco cheio"));
        var sut = CreateSut();
        await sut.InitializeAsync();
        var closed = false;
        sut.CloseRequested += (_, _) => closed = true;

        sut.SelectPresetCommand.Execute("#E91E63");
        await sut.SaveAsync();

        Assert.Contains("disco cheio", sut.StatusMessage);
        Assert.True(sut.HasUnsavedChanges);
        Assert.False(closed);
    }

    [Fact]
    public async Task Cancel_RevertsPreviewToSavedColor()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();
        var closed = false;
        sut.CloseRequested += (_, _) => closed = true;

        sut.SelectPresetCommand.Execute("#F44336");
        Assert.Equal("#F44336", _applied.Last());

        sut.CancelCommand.Execute(null);

        Assert.Equal("#8B5CF6", sut.AccentHex);
        Assert.Equal("#8B5CF6", _applied.Last());
        Assert.True(closed);
        Assert.Equal("#8B5CF6", _stored.AccentColorHex);
    }

    [Fact]
    public async Task RevertUnsavedChanges_RestoresWithoutClosing()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();
        var closed = false;
        sut.CloseRequested += (_, _) => closed = true;

        sut.SelectPresetCommand.Execute("#00BCD4");
        sut.RevertUnsavedChanges();

        Assert.Equal("#8B5CF6", sut.AccentHex);
        Assert.False(closed);
    }

    [Fact]
    public async Task BitPerfect_AppliedOnlyOnSave_AndPersisted()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();
        Assert.False(sut.IsBitPerfectEnabled);
        Assert.False(_engine.Object.ExclusiveMode);

        sut.IsBitPerfectEnabled = true;
        Assert.True(sut.HasUnsavedChanges);
        Assert.False(_engine.Object.ExclusiveMode); // ainda não salvou

        await sut.SaveAsync();
        Assert.True(_engine.Object.ExclusiveMode);
        Assert.True(_stored.ExclusiveMode);
        Assert.False(sut.HasUnsavedChanges);
    }

    [Fact]
    public async Task BitPerfect_SavedPreferenceIsAppliedAtStartup_AndCancelReverts()
    {
        _stored = _stored with { ExclusiveMode = true };
        var sut = CreateSut();
        await sut.InitializeAsync();

        Assert.True(sut.IsBitPerfectEnabled);
        Assert.True(_engine.Object.ExclusiveMode);

        sut.IsBitPerfectEnabled = false;
        sut.CancelCommand.Execute(null);
        Assert.True(sut.IsBitPerfectEnabled);
        Assert.True(_engine.Object.ExclusiveMode);
    }

    [Fact]
    public async Task InitializeAsync_LoadsSavedLanguage_EmptyMeansSystem()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();
        Assert.Equal(string.Empty, sut.SelectedLanguageCode);

        _stored = _stored with { Language = "es" };
        await sut.InitializeAsync();
        Assert.Equal("es", sut.SelectedLanguageCode);
        Assert.False(sut.HasUnsavedChanges);
    }

    [Fact]
    public void LanguageOptions_StartWithSystemThenEachLanguageInItsOwnName()
    {
        var options = CreateSut().LanguageOptions;

        Assert.Equal(string.Empty, options[0].Code);
        Assert.Equal(Loc.SupportedLanguages.Count + 1, options.Count);
        Assert.Contains(options, o => o.Code == "en" && o.DisplayName == "English");
        Assert.Contains(options, o => o.Code == "de" && o.DisplayName == "Deutsch");
    }

    [Fact]
    public async Task Save_WithLanguage_PersistsAndSwitchesAppLanguage()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();

        sut.SelectedLanguageCode = "en";
        Assert.True(sut.HasUnsavedChanges);
        await sut.SaveAsync();

        Assert.Equal("en", _stored.Language);
        Assert.Equal("en", Loc.CurrentLanguage);
        Assert.Equal("Settings saved.", sut.StatusMessage); // a confirmação já sai no idioma novo
    }

    [Fact]
    public async Task Save_WithSystemOption_StoresNullAndFollowsSystemCulture()
    {
        _stored = _stored with { Language = "en" };
        var sut = CreateSut(systemCulture: "fr-FR");
        await sut.InitializeAsync();

        sut.SelectedLanguageCode = string.Empty;
        await sut.SaveAsync();

        Assert.Null(_stored.Language);
        Assert.Equal("fr", Loc.CurrentLanguage);
    }

    [Fact]
    public async Task Cancel_RevertsLanguageChoice()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();

        sut.SelectedLanguageCode = "de";
        sut.Cancel();

        Assert.Equal(string.Empty, sut.SelectedLanguageCode);
        Assert.Equal(Loc.SourceLanguage, Loc.CurrentLanguage);
    }

    [Fact]
    public async Task Theme_IsAppliedOnStart_PreviewedLive_SavedAndCancelled()
    {
        _stored = _stored with { Theme = AppTheme.Light };
        var themes = new List<AppTheme>();
        _theme.Setup(t => t.ApplyTheme(It.IsAny<AppTheme>())).Callback<AppTheme>(themes.Add);
        var sut = CreateSut();

        await sut.InitializeAsync();
        Assert.Equal(AppTheme.Light, sut.Theme);
        Assert.Equal([AppTheme.Light], themes); // aplicado ao abrir o app
        Assert.Equal(3, sut.ThemeOptions.Count);
        Assert.False(sut.HasUnsavedChanges);

        // Prévia ao vivo: aplica na hora, mas só grava ao Salvar.
        sut.Theme = AppTheme.System;
        Assert.Equal(AppTheme.System, themes.Last());
        Assert.True(sut.HasUnsavedChanges);
        Assert.Equal(AppTheme.Light, _stored.Theme);

        await sut.SaveAsync();
        Assert.Equal(AppTheme.System, _stored.Theme);
        Assert.False(sut.HasUnsavedChanges);

        // Cancelar volta ao tema salvo e o reaplica.
        sut.Theme = AppTheme.Dark;
        sut.Cancel();
        Assert.Equal(AppTheme.System, sut.Theme);
        Assert.Equal(AppTheme.System, themes.Last());
    }

    [Fact]
    public async Task Theme_IsAppliedBeforeTheAccentColor()
    {
        var order = new List<string>();
        _theme.Setup(t => t.ApplyTheme(It.IsAny<AppTheme>())).Callback(() => order.Add("theme"));
        _theme.Setup(t => t.ApplyAccentColor(It.IsAny<string>())).Callback(() => order.Add("accent"));

        await CreateSut().InitializeAsync();

        Assert.Equal("theme", order.First()); // o tom apagado da cor depende do fundo
    }

    [Fact]
    public void Theme_InvalidValue_BecomesDark()
    {
        var sut = CreateSut();
        sut.Theme = AppTheme.Light;

        sut.Theme = (AppTheme)77;

        Assert.Equal(AppTheme.Dark, sut.Theme);
    }

    [Fact]
    public async Task CountIn_IsLoadedSavedAnnouncedAndCancelled()
    {
        _stored = _stored with { CountIn = new CountInOptions(Enabled: true, OnResume: false) };
        var announced = new List<CountInOptions>();
        var sut = CreateSut();
        sut.SettingsApplied += (_, s) => announced.Add(s.CountInOrDefault);

        await sut.InitializeAsync();
        Assert.True(sut.CountInEnabled);
        Assert.False(sut.CountInOnResume);
        Assert.False(sut.HasUnsavedChanges);

        sut.CountInOnAutoAdvance = false;
        Assert.True(sut.HasUnsavedChanges);
        await sut.SaveAsync();
        Assert.Equal(new CountInOptions(true, true, false, false), _stored.CountInOrDefault);
        Assert.Equal(_stored.CountInOrDefault, announced.Last());

        sut.CountInEnabled = false;
        sut.Cancel();
        Assert.True(sut.CountInEnabled);
        Assert.False(sut.HasUnsavedChanges);
    }

    [Fact]
    public async Task ShowBpm_IsSavedAndCancelled()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();
        Assert.True(sut.ShowBpm);

        sut.ShowBpm = false;
        Assert.True(sut.HasUnsavedChanges);
        await sut.SaveAsync();
        Assert.False(_stored.ShowBpm);

        sut.ShowBpm = true;
        sut.Cancel();
        Assert.False(sut.ShowBpm);
    }

    [Fact]
    public async Task PlayerClickSwitch_SavesOnlyTheGeneralSwitchRightAway()
    {
        _stored = _stored with { CountIn = new CountInOptions(Enabled: false, OnResume: false) };
        var announced = new List<CountInOptions>();
        var sut = CreateSut();
        await sut.InitializeAsync();
        sut.SettingsApplied += (_, s) => announced.Add(s.CountInOrDefault);

        await sut.SetCountInEnabledAsync(true);

        Assert.Equal(new CountInOptions(Enabled: true, OnResume: false), _stored.CountInOrDefault);
        Assert.True(sut.CountInEnabled);
        Assert.False(sut.HasUnsavedChanges);
        Assert.True(announced.Single().Enabled);
    }
}
