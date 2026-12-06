namespace TANKGManager.Core.Models;

/// <summary>
/// Resumo do resultado de uma varredura de integridade da biblioteca musical.
/// </summary>
public sealed record LibraryIntegrityReport(
    int TotalTracksChecked,
    int MarkedOfflineCount,
    int RestoredOnlineCount,
    int TotalOfflineCount);
