namespace TANKGManager.Core.Models;

/// <summary>
/// Metadados extraídos de um arquivo de áudio.
/// </summary>
public sealed record AudioMetadata(
    string Title,
    string Artist,
    string Album,
    int? TrackNumber,
    long DurationMs);
