using TANKGManager.Core.Localization;

namespace TANKGManager.Core.Models;

/// <summary>Uma música que não pôde ser importada, com o motivo legível.</summary>
public sealed record ImportFailure(string FilePath, string Reason)
{
    public string FileName => Path.GetFileName(FilePath);
}

/// <summary>
/// Resultado de uma importação em lote: o que entrou, o que já existia e o que falhou.
/// Gera o resumo exibido ao usuário no fim (uma única mensagem, em vez de um aviso por arquivo).
/// </summary>
public sealed class ImportBatchResult
{
    /// <summary>Quantos nomes de arquivo listar no resumo antes de abreviar com "e mais N".</summary>
    public const int MaxListedFiles = 8;

    public List<Track> Imported { get; } = [];
    public List<string> Duplicates { get; } = [];
    public List<ImportFailure> Failures { get; } = [];

    public int TotalProcessed => Imported.Count + Duplicates.Count + Failures.Count;
    public bool HasProblems => Duplicates.Count > 0 || Failures.Count > 0;

    /// <summary>Resumo curto para a barra de status.</summary>
    public string StatusSummary
    {
        get
        {
            var parts = new List<string> { Imported.Count == 1 ? Loc.T("Import_OneImported") : Loc.T("Import_ManyImported", Imported.Count) };
            if (Duplicates.Count > 0)
                parts.Add(Duplicates.Count == 1 ? Loc.T("Import_OneDuplicate") : Loc.T("Import_ManyDuplicates", Duplicates.Count));
            if (Failures.Count > 0)
                parts.Add(Failures.Count == 1 ? Loc.T("Import_OneFailed") : Loc.T("Import_ManyFailed", Failures.Count));
            return string.Join(" · ", parts) + ".";
        }
    }

    /// <summary>Relatório detalhado (para a janela de aviso quando algo não entrou).</summary>
    public string DetailedReport
    {
        get
        {
            var lines = new List<string> { StatusSummary };

            if (Duplicates.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add(Loc.T("Import_AlreadyInLibrary"));
                lines.AddRange(Abbreviate(Duplicates.Select(Path.GetFileName).Select(n => $"  • {n}")));
            }

            if (Failures.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add(Loc.T("Import_CouldNotImport"));
                lines.AddRange(Abbreviate(Failures.Select(f => $"  • {f.FileName} — {f.Reason}")));
            }

            return string.Join(Environment.NewLine, lines);
        }
    }

    private static IEnumerable<string> Abbreviate(IEnumerable<string> lines)
    {
        var list = lines.ToList();
        foreach (var line in list.Take(MaxListedFiles))
            yield return line;
        if (list.Count > MaxListedFiles)
            yield return "  " + Loc.T("Import_AndMore", list.Count - MaxListedFiles);
    }
}
