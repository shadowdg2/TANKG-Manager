using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;

namespace TANKGManager.Infrastructure.Import;

/// <summary>
/// Serviço responsável pela importação individual de arquivos de áudio suportados para a biblioteca.
/// </summary>
public sealed class TrackImportService : ITrackImportService
{
    private readonly ITrackRepository _trackRepository;
    private readonly IAudioMetadataReader _metadataReader;
    private readonly IFileHasher _fileHasher;

    public TrackImportService(
        ITrackRepository trackRepository,
        IAudioMetadataReader metadataReader,
        IFileHasher fileHasher)
    {
        _trackRepository = trackRepository ?? throw new ArgumentNullException(nameof(trackRepository));
        _metadataReader = metadataReader ?? throw new ArgumentNullException(nameof(metadataReader));
        _fileHasher = fileHasher ?? throw new ArgumentNullException(nameof(fileHasher));
    }

    public async Task<Track> ImportTrackAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("O caminho do arquivo é obrigatório.", nameof(filePath));

        var fullPath = Path.GetFullPath(filePath);
        if (!File.Exists(fullPath))
            throw new AudioFileAccessException($"Arquivo de áudio não encontrado: '{fullPath}'.");

        if (!SupportedAudioFormats.IsSupported(fullPath))
        {
            var extension = Path.GetExtension(fullPath);
            throw new UnsupportedAudioFormatException(
                $"Extensão '{extension}' não suportada. Formatos aceitos: .mp3, .wav, .flac.");
        }

        var fileHash = await _fileHasher.ComputeSha256Async(fullPath, cancellationToken).ConfigureAwait(false);
        var metadata = _metadataReader.ReadMetadata(fullPath);

        var track = new Track(
            id: Guid.NewGuid(),
            filePath: fullPath,
            fileHash: fileHash,
            title: metadata.Title,
            artist: metadata.Artist,
            album: metadata.Album,
            trackNumber: metadata.TrackNumber,
            durationMs: metadata.DurationMs,
            isOffline: false,
            addedAt: DateTimeOffset.UtcNow);

        return await _trackRepository.AddAsync(track, cancellationToken).ConfigureAwait(false);
    }
}
