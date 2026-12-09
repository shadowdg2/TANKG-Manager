namespace TANKGManager.Core.Models;

/// <summary>
/// Um mapa (linha do tempo) de presets de uma música, por exemplo "Base" ou "Solo".
/// Cada música tem um ou mais mapas; o marcado como ativo é o que a sincronização envia
/// para a pedaleira (a setlist pode pedir outro pelo nome).
/// </summary>
public sealed class PresetMap
{
    /// <summary>Tamanho máximo do nome.</summary>
    public const int MaxNameLength = 40;

    public Guid Id { get; }
    public Guid TrackId { get; }
    public string Name { get; }
    public int SortOrder { get; }
    public bool IsActive { get; }

    public PresetMap(Guid id, Guid trackId, string name, int sortOrder, bool isActive)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("O Id do mapa não pode ser vazio.", nameof(id));
        if (trackId == Guid.Empty)
            throw new ArgumentException("O Id da música não pode ser vazio.", nameof(trackId));

        Id = id;
        TrackId = trackId;
        Name = NormalizeName(name) ?? throw new ArgumentException("O nome do mapa é obrigatório.", nameof(name));
        SortOrder = sortOrder;
        IsActive = isActive;
    }

    /// <summary>
    /// Limpa o nome digitado (tira espaços das pontas e espaços repetidos). Vazio = null.
    /// Lança <see cref="ArgumentException"/> se passar de <see cref="MaxNameLength"/> caracteres.
    /// </summary>
    public static string? NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var cleaned = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length > MaxNameLength)
            throw new ArgumentException($"O nome do mapa deve ter no máximo {MaxNameLength} caracteres.", nameof(name));
        return cleaned;
    }

    /// <summary>Compara nomes de mapa sem diferenciar maiúsculas e espaços extras.</summary>
    public static bool IsSameName(string? a, string? b)
    {
        string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return string.Equals(Clean(a), Clean(b), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Mapa que deve tocar: o de nome <paramref name="preferredName"/> (escolha da setlist), se a
    /// música tiver um; senão o ativo da música; senão o primeiro.
    /// </summary>
    public static PresetMap? ChooseForPlayback(IReadOnlyList<PresetMap> maps, string? preferredName)
    {
        ArgumentNullException.ThrowIfNull(maps);
        if (preferredName is not null && maps.FirstOrDefault(m => IsSameName(m.Name, preferredName)) is { } byName)
            return byName;
        return maps.FirstOrDefault(m => m.IsActive) ?? maps.FirstOrDefault();
    }
}
