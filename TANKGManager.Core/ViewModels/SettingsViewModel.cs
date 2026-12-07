using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.Utils;

namespace TANKGManager.Core.ViewModels;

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

    public SettingsViewModel(IAppSettingsRepository settingsRepository, IThemeService themeService, IAudioEngine? audioEngine = null)
    {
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

    public bool HasUnsavedChanges =>
        !string.Equals(AccentHex, _savedSettings.AccentColorHex, StringComparison.OrdinalIgnoreCase) ||
        IsBitPerfectEnabled != _savedSettings.ExclusiveMode;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    #endregion

    /// <summary>Carrega a preferência salva e aplica a cor no app (chamado na inicialização).</summary>
    public async Task InitializeAsync()
    {
        _savedSettings = await _settingsRepository.LoadAsync();
        SetFromHex(_savedSettings.AccentColorHex);
        IsBitPerfectEnabled = _savedSettings.ExclusiveMode;
        if (_audioEngine is not null) _audioEngine.ExclusiveMode = _savedSettings.ExclusiveMode;
        OnPropertyChanged(nameof(HasUnsavedChanges));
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
            _savedSettings = await _settingsRepository.UpdateAsync(s => s with { AccentColorHex = accent, ExclusiveMode = exclusive });
            if (_audioEngine is not null) _audioEngine.ExclusiveMode = exclusive;
            OnPropertyChanged(nameof(HasUnsavedChanges));
            StatusMessage = "Configurações salvas.";
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Não foi possível salvar: {ex.Message}";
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
    }
}
