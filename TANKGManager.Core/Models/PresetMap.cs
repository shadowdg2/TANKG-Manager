namespace TANKGManager.Core.Models;

/// <summary>
/// Um mapa (linha do tempo) de presets de uma música, por exemplo "Base" ou "Solo".
/// Cada música tem um ou mais mapas; o marcado como ativo é o que a sincronização envia
/// para a pedaleira (a setlist pode pedir outro pelo nome).
///
/// Um mapa pode seguir o tempo da BACKING (<see cref="FollowsBacking"/>): seus tempos são os do
/// arquivo da backing, e ele só toca com a chave do player em Backing. Para isso cada música
/// guarda duas escolhas: <see cref="IsActive"/> (chave em Original; sempre um mapa normal) e
/// <see cref="IsActiveForBacking"/> (chave em Backing; qualquer mapa — sem escolha, vale o ativo).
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

    /// <summary>Tempos no tempo do arquivo da backing (e não da original).</summary>
    public bool FollowsBacking { get; }

    /// <summary>Mapa escolhido para tocar quando a chave está em Backing.</summary>
    public bool IsActiveForBacking { get; }

    public PresetMap(Guid id, Guid trackId, string name, int sortOrder, bool isActive, bool followsBacking = false, bool isActiveForBacking = false)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("O Id do mapa não pode ser vazio.", nameof(id));
        if (trackId == Guid.Empty)
            throw new ArgumentException("O Id da música não pode ser vazio.", nameof(trackId));

        Id = id;
        TrackId = trackId;
        Name = NormalizeName(name) ?? throw new ArgumentException("O nome do mapa é obrigatório.", nameof(name));
        SortOrder = sortOrder;
        IsActive = isActive && !followsBacking;
        FollowsBacking = followsBacking;
        IsActiveForBacking = isActiveForBacking;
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
    public static PresetMap? ChooseForPlayback(IReadOnlyList<PresetMap> maps, string? preferredName) =>
        ChooseForPlayback(maps, preferredName, AudioSourceMode.Original);

    /// <summary>
    /// Mapas que podem tocar com a chave em <paramref name="source"/>: em Original só os normais;
    /// em Backing todos (os normais seguem a backing pelo offset, como antes).
    /// </summary>
    public static IReadOnlyList<PresetMap> CandidatesFor(IReadOnlyList<PresetMap> maps, AudioSourceMode source)
    {
        ArgumentNullException.ThrowIfNull(maps);
        return source == AudioSourceMode.Backing ? maps : maps.Where(m => !m.FollowsBacking).ToList();
    }

    /// <summary>
    /// Mapa que deve tocar com a chave em <paramref name="source"/>: o de nome pedido pela setlist
    /// (em Backing, um mapa da backing com esse nome vem antes); senão a escolha da música para essa
    /// chave; senão o ativo; senão o primeiro.
    /// </summary>
    public static PresetMap? ChooseForPlayback(IReadOnlyList<PresetMap> maps, string? preferredName, AudioSourceMode source)
    {
        var candidates = CandidatesFor(maps, source);
        if (preferredName is not null)
        {
            var named = candidates.Where(m => IsSameName(m.Name, preferredName))
                .OrderByDescending(m => m.FollowsBacking && source == AudioSourceMode.Backing)
                .FirstOrDefault();
            if (named is not null)
                return named;
        }

        if (source == AudioSourceMode.Backing && candidates.FirstOrDefault(m => m.IsActiveForBacking) is { } forBacking)
            return forBacking;
        return candidates.FirstOrDefault(m => m.IsActive) ?? candidates.FirstOrDefault();
    }
}
