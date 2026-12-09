using System.Text.Json;
using System.Text.Json.Serialization;
using TANKGManager.Core.Localization;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Utils;

namespace TANKGManager.Infrastructure.Persistence;

/// <summary>
/// Preferências do usuário em um arquivo JSON simples (%LocalAppData%\TANKGManager\settings.json).
/// Arquivo ausente, corrompido ou com cor inválida → valores padrão (o app nunca deixa de abrir por isso).
/// </summary>
public sealed class JsonAppSettingsRepository : IAppSettingsRepository
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _filePath;

    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonAppSettingsRepository(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("O caminho do arquivo de configurações é obrigatório.", nameof(filePath));
        _filePath = filePath;
    }

    public async Task<AppSettings> LoadAsync()
    {
        try
        {
            if (!File.Exists(_filePath))
                return AppSettings.Default;

            await using var stream = File.OpenRead(_filePath);
            var dto = await JsonSerializer.DeserializeAsync<SettingsDto>(stream, Options);

            if (dto is null) return AppSettings.Default;

            // Cada campo é validado separadamente: um valor ruim não descarta os demais.
            var accent = dto.AccentColor is { } hex && ColorMath.TryParseHex(hex, out var rgb)
                ? ColorMath.ToHex(rgb)
                : AppSettings.Default.AccentColorHex;
            var volume = dto.Volume is { } v && double.IsFinite(v) ? Math.Clamp(v, 0, 1) : AppSettings.Default.Volume;
            var midi = string.IsNullOrWhiteSpace(dto.MidiDeviceName) ? null : dto.MidiDeviceName;

            var language = Loc.IsSupported(dto.Language) ? dto.Language!.ToLowerInvariant() : null;

            // Como começam as músicas com backing: só valores conhecidos; ausente ou inválido = Backing.
            var backingStart = dto.BackingStartMode is { } b && !int.TryParse(b, out _)
                               && Enum.TryParse<AudioSourceMode>(b, ignoreCase: true, out var mode) && Enum.IsDefined(mode)
                ? mode
                : AppSettings.Default.BackingStartMode;

            // Zoom dos álbuns: limitado ao intervalo do slider; ausente ou inválido = tamanho original.
            var albumZoom = dto.AlbumZoom is { } z ? AlbumGridLayout.ClampZoom(z) : AlbumGridLayout.DefaultZoom;

            // Tema: só valores conhecidos; ausente ou inválido = Escuro.
            var theme = dto.Theme is { } t && !int.TryParse(t, out _)
                        && Enum.TryParse<AppTheme>(t, ignoreCase: true, out var parsedTheme) && Enum.IsDefined(parsedTheme)
                ? parsedTheme
                : AppTheme.Dark;

            // Contagem antes do play: cada chave ausente usa o padrão (geral desligada, momentos marcados).
            var countIn = new CountInOptions(
                dto.CountInEnabled ?? CountInOptions.Default.Enabled,
                dto.CountInOnStart ?? CountInOptions.Default.OnStart,
                dto.CountInOnAutoAdvance ?? CountInOptions.Default.OnAutoAdvance,
                dto.CountInOnResume ?? CountInOptions.Default.OnResume);

            return new AppSettings(accent, volume, midi, dto.ExclusiveMode ?? false, language, backingStart, albumZoom, theme,
                countIn == CountInOptions.Default ? null : countIn, // padrão = null, como num AppSettings novo
                dto.ShowBpm ?? true);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return AppSettings.Default;
        }
    }

    public async Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> update)
    {
        ArgumentNullException.ThrowIfNull(update);

        await _gate.WaitAsync();
        try
        {
            var updated = update(await LoadAsync());
            await SaveCoreAsync(updated);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(AppSettings settings)
    {
        await _gate.WaitAsync();
        try { await SaveCoreAsync(settings); }
        finally { _gate.Release(); }
    }

    private async Task SaveCoreAsync(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        // Grava em arquivo temporário e substitui: uma queda no meio não corrompe o arquivo atual.
        var temp = _filePath + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, new SettingsDto
            {
                AccentColor = settings.AccentColorHex,
                Volume = Math.Round(settings.Volume, 4),
                MidiDeviceName = settings.MidiDeviceName,
                ExclusiveMode = settings.ExclusiveMode,
                Language = settings.Language,
                BackingStartMode = settings.BackingStartMode.ToString(),
                AlbumZoom = Math.Round(AlbumGridLayout.ClampZoom(settings.AlbumZoom), 3),
                Theme = AppThemes.Normalize(settings.Theme).ToString(),
                CountInEnabled = settings.CountInOrDefault.Enabled,
                CountInOnStart = settings.CountInOrDefault.OnStart,
                CountInOnAutoAdvance = settings.CountInOrDefault.OnAutoAdvance,
                CountInOnResume = settings.CountInOrDefault.OnResume,
                ShowBpm = settings.ShowBpm
            }, Options);
        }
        File.Move(temp, _filePath, overwrite: true);
    }

    private sealed class SettingsDto
    {
        public string? AccentColor { get; set; }
        public double? Volume { get; set; }
        public string? MidiDeviceName { get; set; }
        public bool? ExclusiveMode { get; set; }
        public string? Language { get; set; }
        public string? BackingStartMode { get; set; }
        public double? AlbumZoom { get; set; }
        public string? Theme { get; set; }
        [JsonConverter(typeof(LenientBoolConverter))]
        public bool? CountInEnabled { get; set; }
        [JsonConverter(typeof(LenientBoolConverter))]
        public bool? CountInOnStart { get; set; }
        [JsonConverter(typeof(LenientBoolConverter))]
        public bool? CountInOnAutoAdvance { get; set; }
        [JsonConverter(typeof(LenientBoolConverter))]
        public bool? CountInOnResume { get; set; }
        [JsonConverter(typeof(LenientBoolConverter))]
        public bool? ShowBpm { get; set; }
    }

    /// <summary>Opção liga/desliga: qualquer coisa que não seja true/false vira "não informado" (usa o padrão).</summary>
    private sealed class LenientBoolConverter : JsonConverter<bool?>
    {
        public override bool? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.True: return true;
                case JsonTokenType.False: return false;
                default:
                    reader.Skip();
                    return null;
            }
        }

        public override void Write(Utf8JsonWriter writer, bool? value, JsonSerializerOptions options)
        {
            if (value is { } v) writer.WriteBooleanValue(v);
            else writer.WriteNullValue();
        }
    }
}
