using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;

namespace TANKGManager.Infrastructure.Library;

/// <summary>
/// Serviço responsável por verificar mídia offline, relocalizar arquivos e remover faixas com segurança.
/// </summary>
public sealed class LibraryIntegrityService : ILibraryIntegrityService
{
    private readonly ITrackRepository _trackRepository;
    private readonly IFileHasher _fileHasher;

    public LibraryIntegrityService(ITrackRepository trackRepository, IFileHasher fileHasher)
    {
        _trackRepository = trackRepository ?? throw new ArgumentNullException(nameof(trackRepository));
        _fileHasher = fileHasher ?? throw new ArgumentNullException(nameof(fileHasher));
    }

    public async Task<LibraryIntegrityReport> VerifyLibraryAsync(CancellationToken cancellationToken = default)
    {
        var tracks = await _trackRepository.GetAllAsync(cancellationToken).ConfigureAwait(false);

        var markedOffline = 0;
        var restoredOnline = 0;
        var totalOffline = 0;

        foreach (var track in tracks)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var shouldBeOffline = !File.Exists(track.FilePath);
            if (shouldBeOffline)
                totalOffline++;

            if (shouldBeOffline == track.IsOffline)
                continue;

            var updated = new Track(
                track.Id,
                track.FilePath,
                track.FileHash,
                track.Title,
                track.Artist,
                track.Album,
                track.TrackNumber,
                track.DurationMs,
                isOffline: shouldBeOffline,
                track.AddedAt);

            await _trackRepository.UpdateAsync(updated, cancellationToken).ConfigureAwait(false);

            if (shouldBeOffline)
                markedOffline++;
            else
                restoredOnline++;
        }

        return new LibraryIntegrityReport(
            TotalTracksChecked: tracks.Count,
            MarkedOfflineCount: markedOffline,
            RestoredOnlineCount: restoredOnline,
            TotalOfflineCount: totalOffline);
    }

    public async Task<Track> RelinkTrackAsync(Guid trackId, string newFilePath, CancellationToken cancellationToken = default)
    {
        if (trackId == Guid.Empty)
            throw new ArgumentException("O Id da música não pode ser vazio.", nameof(trackId));
        if (string.IsNullOrWhiteSpace(newFilePath))
            throw new ArgumentException("O novo caminho do arquivo é obrigatório.", nameof(newFilePath));

        var existing = await _trackRepository.GetByIdAsync(trackId, cancellationToken).ConfigureAwait(false)
            ?? throw new EntityNotFoundException($"Música '{trackId}' não encontrada na biblioteca.");

        var fullPath = Path.GetFullPath(newFilePath);
        if (!File.Exists(fullPath))
            throw new AudioFileAccessException($"Novo arquivo não encontrado: '{fullPath}'.");

        if (!SupportedAudioFormats.IsSupported(fullPath))
        {
            var extension = Path.GetExtension(fullPath);
            throw new UnsupportedAudioFormatException(
                $"Extensão '{extension}' não suportada. Formatos aceitos: .mp3, .wav, .flac.");
        }

        var newHash = await _fileHasher.ComputeSha256Async(fullPath, cancellationToken).ConfigureAwait(false);

        var trackWithSamePath = await _trackRepository.GetByFilePathAsync(fullPath, cancellationToken).ConfigureAwait(false);
        if (trackWithSamePath is not null && trackWithSamePath.Id != trackId)
        {
            throw new DuplicateEntityException(
                $"O caminho '{fullPath}' já está associado a outra música da biblioteca.");
        }

        var trackWithSameHash = await _trackRepository.GetByFileHashAsync(newHash, cancellationToken).ConfigureAwait(false);
        if (trackWithSameHash is not null && trackWithSameHash.Id != trackId)
        {
            throw new DuplicateEntityException(
                "O arquivo selecionado possui o mesmo conteúdo (hash) de outra música já existente na biblioteca.");
        }

        var relinked = new Track(
            existing.Id,
            fullPath,
            newHash,
            existing.Title,
            existing.Artist,
            existing.Album,
            existing.TrackNumber,
            existing.DurationMs,
            isOffline: false,
            existing.AddedAt);

        await _trackRepository.UpdateAsync(relinked, cancellationToken).ConfigureAwait(false);
        return relinked;
    }

    public async Task RemoveTrackAsync(Guid trackId, CancellationToken cancellationToken = default)
    {
        if (trackId == Guid.Empty)
            throw new ArgumentException("O Id da música não pode ser vazio.", nameof(trackId));

        await _trackRepository.DeleteAsync(trackId, cancellationToken).ConfigureAwait(false);
    }
}
