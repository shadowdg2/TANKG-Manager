namespace TANKGManager.Core.Models;

/// <summary>Como as músicas de um grupo (ex.: um álbum) estão afinadas.</summary>
public enum TuningSummaryKind
{
    /// <summary>Nenhuma música tem afinação definida.</summary>
    None = 0,
    /// <summary>Todas as músicas com afinação usam a mesma (as sem afinação não contam).</summary>
    Single = 1,
    /// <summary>Há músicas com afinações diferentes ("Variável").</summary>
    Variable = 2
}

public readonly record struct TuningSummary(TuningSummaryKind Kind, string? Tuning);

/// <summary>Categoria de afinações prontas (ex.: "6 cordas — drop").</summary>
public sealed record TuningGroup(string NameKey, IReadOnlyList<string> Tunings);

/// <summary>
/// Afinação da guitarra de uma música (E Standard, Drop D...). Texto livre, opcional; os nomes
/// das afinações são universais e não são traduzidos.
/// </summary>
public static class GuitarTuning
{
    public const int MaxLength = 40;

    /// <summary>
    /// Afinações prontas, em categorias (o diálogo mostra uma categoria de cada vez para não poluir).
    /// <see cref="TuningGroup.NameKey"/> é a chave de tradução do nome da categoria. As de 7 cordas
    /// levam "(7)" para não se confundirem com as de 6 cordas de mesmo nome.
    /// </summary>
    public static IReadOnlyList<TuningGroup> Groups { get; } =
    [
        new("Tuning_GroupStandard6",
        [
            "E Standard", "Eb Standard", "D Standard", "C# Standard", "C Standard",
            "B Standard", "A# Standard", "A Standard", "G# Standard", "G Standard"
        ]),
        new("Tuning_GroupDrop6",
        [
            "Drop D", "Drop C#", "Drop C", "Drop B", "Drop A#", "Drop A", "Drop G#", "Drop G"
        ]),
        new("Tuning_GroupOpen",
        [
            "Open E", "Open D", "Open G", "Open C", "Open A", "DADGAD"
        ]),
        new("Tuning_Group7",
        [
            "B Standard (7)", "A# Standard (7)", "A Standard (7)", "G# Standard (7)", "G Standard (7)",
            "Drop A (7)", "Drop G# (7)", "Drop G (7)", "Drop F# (7)", "Drop F (7)"
        ])
    ];

    /// <summary>Todas as afinações prontas, na ordem das categorias.</summary>
    public static IReadOnlyList<string> Presets { get; } = Groups.SelectMany(g => g.Tunings).ToList();

    /// <summary>Categoria de uma afinação pronta; null = personalizada (ou nenhuma).</summary>
    public static TuningGroup? FindGroup(string? tuning)
    {
        var normalized = Normalize(tuning);
        return normalized is null ? null : Groups.FirstOrDefault(g => g.Tunings.Contains(normalized));
    }

    public static bool IsPreset(string? tuning) => FindGroup(tuning) is not null;

    /// <summary>
    /// Limpa o texto digitado: espaços extras, vazio vira null (sem afinação) e uma afinação comum
    /// escrita com outras maiúsculas volta ao nome padrão ("drop d" → "Drop D").
    /// </summary>
    public static string? Normalize(string? tuning)
    {
        if (string.IsNullOrWhiteSpace(tuning))
            return null;

        var cleaned = string.Join(' ', tuning.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length > MaxLength)
            throw new ArgumentException($"A afinação pode ter no máximo {MaxLength} caracteres.", nameof(tuning));

        return Presets.FirstOrDefault(p => string.Equals(p, cleaned, StringComparison.OrdinalIgnoreCase)) ?? cleaned;
    }

    public static bool AreSame(string? a, string? b) => string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Resumo de um grupo: "Variável" quando há afinações diferentes; músicas sem afinação são
    /// ignoradas (um álbum com algumas em branco e o resto em Drop D é "Drop D").
    /// </summary>
    public static TuningSummary Summarize(IEnumerable<string?> tunings)
    {
        ArgumentNullException.ThrowIfNull(tunings);

        string? found = null;
        foreach (var tuning in tunings)
        {
            if (string.IsNullOrWhiteSpace(tuning)) continue;
            if (found is null) found = tuning;
            else if (!AreSame(found, tuning)) return new TuningSummary(TuningSummaryKind.Variable, null);
        }

        return found is null
            ? new TuningSummary(TuningSummaryKind.None, null)
            : new TuningSummary(TuningSummaryKind.Single, found);
    }

    /// <summary>Ordem para listas e filtros: as comuns na ordem de <see cref="Presets"/>, depois as personalizadas em ordem alfabética.</summary>
    public static IReadOnlyList<string> SortForDisplay(IEnumerable<string> tunings)
    {
        ArgumentNullException.ThrowIfNull(tunings);
        return tunings
            .Select(Normalize)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => Presets.Contains(t) ? IndexOfPreset(t) : int.MaxValue)
            .ThenBy(t => t, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static int IndexOfPreset(string tuning)
    {
        for (var i = 0; i < Presets.Count; i++)
            if (Presets[i] == tuning) return i;
        return int.MaxValue;
    }
}
