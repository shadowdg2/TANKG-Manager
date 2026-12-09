namespace TANKGManager.Core.Models;

/// <summary>
/// Representa uma playlist interna (Setlist) criada pelo usuário.
/// </summary>
public sealed class Setlist
{
    public Guid Id { get; }
    public string Name { get; }
    public DateTimeOffset CreatedAt { get; }

    /// <summary>
    /// Como começam, nesta setlist, as músicas com backing em que o usuário ainda não escolheu
    /// Original/Backing. Nulo = segue a opção geral das Configurações.
    /// </summary>
    public AudioSourceMode? BackingStartMode { get; }

    /// <summary>
    /// Opcional: nome do mapa de presets que esta setlist usa (ex.: "Base"). Músicas que não têm um
    /// mapa com esse nome usam o próprio mapa escolhido. Nulo = cada música usa o seu.
    /// </summary>
    public string? PresetMapName { get; }

    public Setlist(Guid id, string name, DateTimeOffset createdAt, AudioSourceMode? backingStartMode = null, string? presetMapName = null)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("O Id da setlist não pode ser vazio.", nameof(id));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("O nome da setlist é obrigatório.", nameof(name));
        if (backingStartMode is { } mode && !Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(backingStartMode), "Modo de áudio inválido.");

        Id = id;
        Name = name.Trim();
        CreatedAt = createdAt;
        BackingStartMode = backingStartMode;
        PresetMapName = PresetMap.NormalizeName(presetMapName);
    }

    public Setlist WithName(string name) => new(Id, name, CreatedAt, BackingStartMode, PresetMapName);

    public Setlist WithBackingStartMode(AudioSourceMode? mode) => new(Id, Name, CreatedAt, mode, PresetMapName);

    public Setlist WithPresetMapName(string? presetMapName) => new(Id, Name, CreatedAt, BackingStartMode, presetMapName);
}
