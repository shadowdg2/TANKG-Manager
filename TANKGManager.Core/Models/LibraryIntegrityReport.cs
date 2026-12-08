namespace TANKGManager.Core.Models;

/// <summary>
/// Resumo do resultado de uma varredura de integridade da biblioteca musical.
/// Os campos "Backing" contam as backing tracks vinculadas (zero quando não há nenhuma).
/// </summary>
public sealed record LibraryIntegrityReport(
    int TotalTracksChecked,
    int MarkedOfflineCount,
    int RestoredOnlineCount,
    int TotalOfflineCount,
    int BackingTracksChecked = 0,
    int BackingMarkedOfflineCount = 0,
    int BackingRestoredOnlineCount = 0,
    int BackingOfflineCount = 0);
