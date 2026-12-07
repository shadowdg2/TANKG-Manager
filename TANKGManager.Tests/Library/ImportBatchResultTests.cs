using TANKGManager.Core.Models;

namespace TANKGManager.Tests.Library;

public sealed class ImportBatchResultTests
{
    private static Track MakeTrack() =>
        new(Guid.NewGuid(), @"C:\m\a.mp3", "h", "T", "A", "B", 1, 1000, false, DateTimeOffset.UtcNow);

    [Fact]
    public void StatusSummary_DescribesEachCategory()
    {
        var result = new ImportBatchResult();
        result.Imported.Add(MakeTrack());
        Assert.Equal("1 música importada.", result.StatusSummary);
        Assert.False(result.HasProblems);

        result.Imported.Add(MakeTrack());
        result.Duplicates.Add(@"C:\m\dup.mp3");
        result.Failures.Add(new ImportFailure(@"C:\m\x.ogg", "formato"));
        result.Failures.Add(new ImportFailure(@"C:\m\y.ogg", "formato"));

        Assert.Equal("2 músicas importadas · 1 já existia · 2 com erro.", result.StatusSummary);
        Assert.True(result.HasProblems);
        Assert.Equal(5, result.TotalProcessed);
    }

    [Fact]
    public void DetailedReport_ListsFileNamesAndAbbreviatesLongLists()
    {
        var result = new ImportBatchResult();
        for (var i = 1; i <= ImportBatchResult.MaxListedFiles + 3; i++)
            result.Duplicates.Add($@"C:\musicas\faixa{i:00}.mp3");
        result.Failures.Add(new ImportFailure(@"C:\musicas\ruim.wav", "Arquivo corrompido"));

        var report = result.DetailedReport;

        Assert.Contains("faixa01.mp3", report);
        Assert.DoesNotContain(@"C:\musicas", report); // só o nome, não o caminho inteiro
        Assert.DoesNotContain($"faixa{ImportBatchResult.MaxListedFiles + 1:00}.mp3", report);
        Assert.Contains("… e mais 3", report);
        Assert.Contains("ruim.wav — Arquivo corrompido", report);
    }
}
