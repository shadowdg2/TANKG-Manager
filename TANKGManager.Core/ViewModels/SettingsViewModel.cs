using System.Globalization;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.Utils;

namespace TANKGManager.Core.ViewModels;

/// <summary>Uma opção de início das músicas com backing track (Configurações).</summary>
public sealed record BackingStartOption(AudioSourceMode Mode, string DisplayName)
{
    public override string ToString() => DisplayName;
}

/// <summary>Uma opção de tema (Escuro / Claro / Seguir o Windows).</summary>
public sealed record ThemeOption(AppTheme Theme, string DisplayName)
{
    public override string ToString() => DisplayName;
}

/// <summary>Uma opção da lista de idiomas. Código vazio = seguir o idioma do sistema.</summary>
public sealed record LanguageOption(string Code, string DisplayName)
{
    /// <summary>Nome lido por leitores de tela e mostrado se não houver modelo de exibição.</summary>
    public override string ToString() => DisplayName;
}

/// <summary>
/// Tela de Configurações: escolha da cor de destaque por roda de cores (Matiz/Saturação),
/// controle de brilho, código hexadecimal e cores sugeridas.
///
/// A cor é aplicada AO VIVO enquanto o usuário escolhe (pré-visualização no app inteiro).
/// "Salvar" grava a preferência; "Cancelar" (ou fechar a janela) volta à cor salva.
/// </summary>
public sealed class SettingsViewModel : ViewModelBase
{
    private readonly IAppSettingsRepository _settingsRepository;
    private readonly IThemeService _themeService;
    private readonly IAudioEngine? _audioEngine;
    private bool _isBitPerfectEnabled;
    private readonly CultureInfo _systemCulture;
    private string _selectedLanguageCode = string.Empty;
    private AudioSourceMode _backingStartMode = AudioSourceMode.Backing;
    private AppTheme _theme = AppTheme.Dark;
    private bool _countInEnabled;
    private bool _countInOnStart = true;
    private bool _countInOnAutoAdvance = true;
    private bool _countInOnResume = true;

    private AppSettings _savedSettings = AppSettings.Default;
    private double _hue;
    private double _saturation;
    private double _value;
    private string _hexText = ColorMath.DefaultAccentHex;
    private string _statusMessage = string.Empty;
    private bool _isUpdating;

    /// <summary>Cores sugeridas (atalhos), incluindo o verde padrão.</summary>
    public IReadOnlyList<string> PresetColors { get; } =
    [
        ColorMath.DefaultAccentHex, // verde (padrão)
        "#1E90FF", // azul
        "#8B5CF6", // roxo
        "#E91E63", // rosa
        "#F44336", // vermelho
        "#FF7A00", // laranja
        "#FFC107", // âmbar
        "#00BCD4"  // ciano
    ];

    public RelayCommand SelectPresetCommand { get; }
    public RelayCommand ResetCommand { get; }
    public AsyncRelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }

    /// <summary>Pedido para a janela fechar (após Salvar ou Cancelar).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Preferências gravadas (ao iniciar e a cada Salvar), para o app aplicar o que não é do tema.</summary>
    public event EventHandler<AppSettings>? SettingsApplied;

    /// <summary>
    /// Player, para o seletor de saída de áudio na seção Áudio. A troca de dispositivo vale na hora
    /// (como era no player) e não depende de Salvar/Cancelar.
    /// </summary>
    public PlayerViewModel? Player { get; set; }

    public SettingsViewModel(
        IAppSettingsRepository settingsRepository,
        IThemeService themeService,
        IAudioEngine? audioEngine = null,
        CultureInfo? systemCulture = null)
    {
        _systemCulture = systemCulture ?? CultureInfo.CurrentUICulture;
        _audioEngine = audioEngine;
        _settingsRepository = settingsRepository ?? throw new ArgumentNullException(nameof(settingsRepository));
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));

        SelectPresetCommand = new RelayCommand(p => { if (p is string hex) SetFromHex(hex); });
        ResetCommand = new RelayCommand(() => SetFromHex(ColorMath.DefaultAccentHex));
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        CancelCommand = new RelayCommand(Cancel);

        SetFromHex(ColorMath.DefaultAccentHex, apply: false);
    }

    #region Propriedades da cor

    /// <summary>Matiz 0..360° (ângulo na roda).</summary>
    public double Hue
    {
        get => _hue;
        set { if (SetProperty(ref _hue, Math.Clamp(value, 0, 360))) OnHsvChanged(); }
    }

    /// <summary>Saturação 0..1 (distância do centro da roda).</summary>
    public double Saturation
    {
        get => _saturation;
        set { if (SetProperty(ref _saturation, Math.Clamp(value, 0, 1))) OnHsvChanged(); }
    }

    /// <summary>Brilho 0..1 (controle deslizante).</summary>
    public double Value
    {
        get => _value;
        set { if (SetProperty(ref _value, Math.Clamp(value, 0, 1))) OnHsvChanged(); }
    }

    /// <summary>Cor atual normalizada "#RRGGBB".</summary>
    public string AccentHex => ColorMath.ToHex(ColorMath.HsvToRgb(new HsvColor(Hue, Saturation, Value)));

    /// <summary>Cor do texto sobre a cor de destaque (preto ou branco, o de maior contraste).</summary>
    public string AccentForegroundHex =>
        ColorMath.ToHex(ColorMath.GetContrastingForeground(ColorMath.HsvToRgb(new HsvColor(Hue, Saturation, Value))));

    /// <summary>Campo editável do código hexadecimal. Valores inválidos são ignorados até ficarem válidos.</summary>
    public string HexText
    {
        get => _hexText;
        set
        {
            if (!SetProperty(ref _hexText, value) || _isUpdating) return;
            if (ColorMath.TryParseHex(value, out _))
                SetFromHex(value, updateText: false);
        }
    }

    /// <summary>
    /// Reprodução bit-perfect (WASAPI exclusivo, como no foobar2000). Vale ao clicar em Salvar.
    /// </summary>
    public bool IsBitPerfectEnabled
    {
        get => _isBitPerfectEnabled;
        set
        {
            if (SetProperty(ref _isBitPerfectEnabled, value))
                OnPropertyChanged(nameof(HasUnsavedChanges));
        }
    }

    /// <summary>
    /// Idiomas oferecidos: "Automático (idioma do sistema)" e cada idioma pelo próprio nome
    /// (assim a pessoa reconhece o seu, mesmo com o app em outra língua).
    /// </summary>
    public IReadOnlyList<LanguageOption> LanguageOptions =>
    [
        new(string.Empty, Loc.T("Settings_LanguageSystem")),
        .. Loc.SupportedLanguages.Select(l => new LanguageOption(l.Code, l.NativeName))
    ];

    /// <summary>Código do idioma escolhido ("" = sistema). Vale ao clicar em Salvar.</summary>
    public string SelectedLanguageCode
    {
        get => _selectedLanguageCode;
        set
        {
            if (SetProperty(ref _selectedLanguageCode, value ?? string.Empty))
                OnPropertyChanged(nameof(HasUnsavedChanges));
        }
    }

    /// <summary>Opções de início das músicas com backing track: Backing ou Original.</summary>
    public IReadOnlyList<BackingStartOption> BackingStartOptions =>
    [
        new(AudioSourceMode.Backing, Loc.T("Settings_BackingStartBacking")),
        new(AudioSourceMode.Original, Loc.T("Settings_BackingStartOriginal"))
    ];

    /// <summary>
    /// Como começam as músicas com backing quando o usuário não escolheu nada nelas.
    /// Trocar a chave numa música grava a escolha só para ela. Vale ao clicar em Salvar.
    /// </summary>
    public AudioSourceMode BackingStartMode
    {
        get => _backingStartMode;
        set
        {
            if (SetProperty(ref _backingStartMode, value))
                OnPropertyChanged(nameof(HasUnsavedChanges));
        }
    }

    /// <summary>Opções de tema: Escuro, Claro e Seguir o Windows.</summary>
    public IReadOnlyList<ThemeOption> ThemeOptions =>
    [
        new(AppTheme.Dark, Loc.T("Settings_ThemeDark")),
        new(AppTheme.Light, Loc.T("Settings_ThemeLight")),
        new(AppTheme.System, Loc.T("Settings_ThemeSystem"))
    ];

    /// <summary>
    /// Tema escolhido. Como a cor de destaque, é aplicado AO VIVO (pré-visualização);
    /// "Salvar" grava, "Cancelar" (ou fechar a janela) volta ao tema salvo.
    /// </summary>
    public AppTheme Theme
    {
        get => _theme;
        set
        {
            if (!SetProperty(ref _theme, AppThemes.Normalize(value))) return;
            OnPropertyChanged(nameof(HasUnsavedChanges));
            _themeService.ApplyTheme(_theme);
        }
    }

    /// <summary>Chave geral da contagem de um compasso antes do play (músicas com BPM). Vale ao Salvar.</summary>
    public bool CountInEnabled
    {
        get => _countInEnabled;
        set { if (SetProperty(ref _countInEnabled, value)) OnPropertyChanged(nameof(HasUnsavedChanges)); }
    }

    /// <summary>Contar ao dar play numa música que começa do 00:00.</summary>
    public bool CountInOnStart
    {
        get => _countInOnStart;
        set { if (SetProperty(ref _countInOnStart, value)) OnPropertyChanged(nameof(HasUnsavedChanges)); }
    }

    /// <summary>Contar quando a próxima música da fila (setlist, álbum...) começa sozinha.</summary>
    public bool CountInOnAutoAdvance
    {
        get => _countInOnAutoAdvance;
        set { if (SetProperty(ref _countInOnAutoAdvance, value)) OnPropertyChanged(nameof(HasUnsavedChanges)); }
    }

    /// <summary>Contar ao retomar uma música pausada no meio.</summary>
    public bool CountInOnResume
    {
        get => _countInOnResume;
        set { if (SetProperty(ref _countInOnResume, value)) OnPropertyChanged(nameof(HasUnsavedChanges)); }
    }

    private bool _showBpm = true;

    /// <summary>Mostrar o BPM ao lado da duração. Vale ao Salvar.</summary>
    public bool ShowBpm
    {
        get => _showBpm;
        set { if (SetProperty(ref _showBpm, value)) OnPropertyChanged(nameof(HasUnsavedChanges)); }
    }

    /// <summary>
    /// Interruptor do clique no player: grava só a chave geral da contagem, na hora, sem mexer em
    /// outras alterações e sem fechar nada.
    /// </summary>
    public async Task SetCountInEnabledAsync(bool enabled)
    {
        try
        {
            _savedSettings = await _settingsRepository.UpdateAsync(s => s with { CountIn = s.CountInOrDefault with { Enabled = enabled } });
            CountInEnabled = enabled;
            SettingsApplied?.Invoke(this, _savedSettings);
        }
        catch (Exception ex)
        {
            StatusMessage = Loc.T("Settings_SaveFailed", ex.Message);
        }
    }

    private CountInOptions CurrentCountIn => new(CountInEnabled, CountInOnStart, CountInOnAutoAdvance, CountInOnResume);

    private void LoadCountIn(CountInOptions options)
    {
        CountInEnabled = options.Enabled;
        CountInOnStart = options.OnStart;
        CountInOnAutoAdvance = options.OnAutoAdvance;
        CountInOnResume = options.OnResume;
    }

    private static string ToCode(string? language) => language ?? string.Empty;
    private static string? FromCode(string code) => string.IsNullOrEmpty(code) ? null : code;

    public bool HasUnsavedChanges =>
        !string.Equals(AccentHex, _savedSettings.AccentColorHex, StringComparison.OrdinalIgnoreCase) ||
        IsBitPerfectEnabled != _savedSettings.ExclusiveMode ||
        ShowBpm != _savedSettings.ShowBpm ||
        SelectedLanguageCode != ToCode(_savedSettings.Language) ||
        BackingStartMode != _savedSettings.BackingStartMode ||
        Theme != AppThemes.Normalize(_savedSettings.Theme) ||
        CurrentCountIn != _savedSettings.CountInOrDefault;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    #endregion

    /// <summary>Limpa a mensagem da última vez (chamado ao abrir a janela de Configurações).</summary>
    public void ClearStatus() => StatusMessage = string.Empty;

    /// <summary>Carrega a preferência salva e aplica a cor no app (chamado na inicialização).</summary>
    public async Task InitializeAsync()
    {
        _savedSettings = await _settingsRepository.LoadAsync();
        // Tema antes da cor: o tom apagado da cor de destaque (forma de onda) depende do fundo.
        _theme = AppThemes.Normalize(_savedSettings.Theme);
        OnPropertyChanged(nameof(Theme));
        _themeService.ApplyTheme(_theme);
        SetFromHex(_savedSettings.AccentColorHex);
        IsBitPerfectEnabled = _savedSettings.ExclusiveMode;
        SelectedLanguageCode = ToCode(_savedSettings.Language);
        BackingStartMode = _savedSettings.BackingStartMode;
        LoadCountIn(_savedSettings.CountInOrDefault);
        ShowBpm = _savedSettings.ShowBpm;
        if (_audioEngine is not null) _audioEngine.ExclusiveMode = _savedSettings.ExclusiveMode;
        OnPropertyChanged(nameof(HasUnsavedChanges));
        SettingsApplied?.Invoke(this, _savedSettings);
    }

    /// <summary>Define a cor a partir de um código hexadecimal (atualiza roda, brilho e texto).</summary>
    public void SetFromHex(string hex, bool apply = true, bool updateText = true)
    {
        if (!ColorMath.TryParseHex(hex, out var rgb)) return;

        var hsv = ColorMath.RgbToHsv(rgb);
        _isUpdating = true;
        try
        {
            // Cinzas não têm matiz definido: mantém o ângulo atual para o seletor não "pular".
            if (hsv.S > 0) _hue = hsv.H;
            _saturation = hsv.S;
            _value = hsv.V;
            OnPropertyChanged(nameof(Hue));
            OnPropertyChanged(nameof(Saturation));
            OnPropertyChanged(nameof(Value));
            if (updateText) HexText = ColorMath.ToHex(rgb);
        }
        finally
        {
            _isUpdating = false;
        }

        RaiseColorChanged(apply);
    }

    private void OnHsvChanged()
    {
        if (_isUpdating) return;

        _isUpdating = true;
        try { HexText = AccentHex; }
        finally { _isUpdating = false; }

        RaiseColorChanged(apply: true);
    }

    private void RaiseColorChanged(bool apply)
    {
        OnPropertyChanged(nameof(AccentHex));
        OnPropertyChanged(nameof(AccentForegroundHex));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        if (apply) _themeService.ApplyAccentColor(AccentHex);
    }

    /// <summary>Grava a cor atual como preferência e pede para fechar a janela.</summary>
    public async Task SaveAsync()
    {
        try
        {
            var accent = AccentHex;
            var exclusive = IsBitPerfectEnabled;
            var language = FromCode(SelectedLanguageCode);
            var backingStart = BackingStartMode;
            var theme = Theme;
            var countIn = CurrentCountIn;
            var showBpm = ShowBpm;
            _savedSettings = await _settingsRepository.UpdateAsync(s => s with
            {
                AccentColorHex = accent,
                ExclusiveMode = exclusive,
                Language = language,
                BackingStartMode = backingStart,
                Theme = theme,
                CountIn = countIn,
                ShowBpm = showBpm
            });
            SettingsApplied?.Invoke(this, _savedSettings);
            if (_audioEngine is not null) _audioEngine.ExclusiveMode = exclusive;
            Loc.SetLanguage(Loc.ResolveLanguage(language, _systemCulture));
            OnPropertyChanged(nameof(HasUnsavedChanges));
            StatusMessage = Loc.T("Settings_Saved");
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            StatusMessage = Loc.T("Settings_SaveFailed", ex.Message);
        }
    }

    /// <summary>Descarta a pré-visualização e volta à cor salva.</summary>
    public void Cancel()
    {
        RevertUnsavedChanges();
        StatusMessage = string.Empty;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Volta à cor salva sem pedir para fechar (usado quando a janela é fechada pelo "X").</summary>
    public void RevertUnsavedChanges()
    {
        if (!string.Equals(AccentHex, _savedSettings.AccentColorHex, StringComparison.OrdinalIgnoreCase))
            SetFromHex(_savedSettings.AccentColorHex);
        IsBitPerfectEnabled = _savedSettings.ExclusiveMode;
        SelectedLanguageCode = ToCode(_savedSettings.Language);
        BackingStartMode = _savedSettings.BackingStartMode;
        LoadCountIn(_savedSettings.CountInOrDefault);
        ShowBpm = _savedSettings.ShowBpm;
        Theme = AppThemes.Normalize(_savedSettings.Theme); // reaplica o tema salvo se a prévia mudou
    }
}
