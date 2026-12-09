using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.Localization;

namespace TANKGManager.Infrastructure.Library;

/// <summary>
/// Serviço responsável por verificar mídia offline, relocalizar arquivos e remover faixas com segurança.
/// </summary>
public sealed class LibraryIntegrityService : ILibraryIntegrityService
{
    private readonly ITrackRepository _trackRepository;
    private readonly IFileHasher _fileHasher;
    private readonly IBackingTrackRepository? _backingTrackRepository;

    /// <param name="backingTrackRepository">
    /// Opcional: sem ele a verificação cobre só as músicas (comportamento anterior às backing tracks).
    /// </param>
    public LibraryIntegrityService(
        ITrackRepository trackRepository,
        IFileHasher fileHasher,
        IBackingTrackRepository? backingTrackRepository = null)
    {
        _trackRepository = trackRepository ?? throw new ArgumentNullException(nameof(trackRepository));
        _fileHasher = fileHasher ?? throw new ArgumentNullException(nameof(fileHasher));
        _backingTrackRepository = backingTrackRepository;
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
                track.AddedAt,
                track.Tuning,
                track.Bpm,
                track.CountInMode);

            await _trackRepository.UpdateAsync(updated, cancellationToken).ConfigureAwait(false);

            if (shouldBeOffline)
                markedOffline++;
            else
                restoredOnline++;
        }

        var backing = await VerifyBackingTracksAsync(cancellationToken).ConfigureAwait(false);

        return new LibraryIntegrityReport(
            TotalTracksChecked: tracks.Count,
            MarkedOfflineCount: markedOffline,
            RestoredOnlineCount: restoredOnline,
            TotalOfflineCount: totalOffline,
            BackingTracksChecked: backing.Checked,
            BackingMarkedOfflineCount: backing.MarkedOffline,
            BackingRestoredOnlineCount: backing.RestoredOnline,
            BackingOfflineCount: backing.TotalOffline);
    }

    private async Task<(int Checked, int MarkedOffline, int RestoredOnline, int TotalOffline)> VerifyBackingTracksAsync(
        CancellationToken cancellationToken)
    {
        if (_backingTrackRepository is null)
            return (0, 0, 0, 0);

        var backingTracks = await _backingTrackRepository.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var markedOffline = 0;
        var restoredOnline = 0;
        var totalOffline = 0;

        foreach (var backing in backingTracks)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var shouldBeOffline = !File.Exists(backing.FilePath);
            if (shouldBeOffline)
                totalOffline++;

            if (shouldBeOffline == backing.IsOffline)
                continue;

            await _backingTrackRepository.UpdateAsync(backing.WithOffline(shouldBeOffline), cancellationToken).ConfigureAwait(false);

            if (shouldBeOffline)
                markedOffline++;
            else
                restoredOnline++;
        }

        return (backingTracks.Count, markedOffline, restoredOnline, totalOffline);
    }

    public async Task<BackingTrack> RelinkBackingTrackAsync(Guid backingTrackId, string newFilePath, CancellationToken cancellationToken = default)
    {
        if (_backingTrackRepository is null)
            throw new InvalidOperationException("O serviço foi criado sem o repositório de backing tracks.");
        if (backingTrackId == Guid.Empty)
            throw new ArgumentException("O Id da backing track não pode ser vazio.", nameof(backingTrackId));
        if (string.IsNullOrWhiteSpace(newFilePath))
            throw new ArgumentException("O novo caminho do arquivo é obrigatório.", nameof(newFilePath));

        var existing = await _backingTrackRepository.GetByIdAsync(backingTrackId, cancellationToken).ConfigureAwait(false)
            ?? throw new EntityNotFoundException($"Backing track '{backingTrackId}' não encontrada.");

        var fullPath = Path.GetFullPath(newFilePath);
        ValidateBackingFile(fullPath);

        var relinked = existing.WithFilePath(fullPath);
        await _backingTrackRepository.UpdateAsync(relinked, cancellationToken).ConfigureAwait(false);
        return relinked;
    }

    /// <summary>
    /// Confere se o arquivo pode ser usado como backing track: existe e tem formato aceito.
    /// .webm/.opus recebem uma mensagem própria sugerindo converter para MP3.
    /// </summary>
    public static void ValidateBackingFile(string fullPath)
    {
        if (!File.Exists(fullPath))
            throw new AudioFileAccessException(Loc.T("Err_NewFileNotFound", fullPath));

        var extension = Path.GetExtension(fullPath);
        if (SupportedAudioFormats.RequiresConversion(fullPath))
            throw new UnsupportedAudioFormatException(Loc.T("Err_BackingNeedsConversion", extension));

        if (!SupportedAudioFormats.IsSupportedForBacking(fullPath))
            throw new UnsupportedAudioFormatException(Loc.T("Err_BackingExtensionNotSupported", extension));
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
            throw new AudioFileAccessException(Loc.T("Err_NewFileNotFound", fullPath));

        if (!SupportedAudioFormats.IsSupported(fullPath))
        {
            var extension = Path.GetExtension(fullPath);
            throw new UnsupportedAudioFormatException(
                Loc.T("Err_ExtensionNotSupported", extension));
        }

        var newHash = await _fileHasher.ComputeSha256Async(fullPath, cancellationToken).ConfigureAwait(false);

        var trackWithSamePath = await _trackRepository.GetByFilePathAsync(fullPath, cancellationToken).ConfigureAwait(false);
        if (trackWithSamePath is not null && trackWithSamePath.Id != trackId)
        {
            throw new DuplicateEntityException(
                Loc.T("Err_PathInUse", fullPath));
        }

        var trackWithSameHash = await _trackRepository.GetByFileHashAsync(newHash, cancellationToken).ConfigureAwait(false);
        if (trackWithSameHash is not null && trackWithSameHash.Id != trackId)
        {
            throw new DuplicateEntityException(
                Loc.T("Err_SameContent"));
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
            existing.AddedAt,
            existing.Tuning,
            existing.Bpm,
            existing.CountInMode);

        await _trackRepository.UpdateAsync(relinked, cancellationToken).ConfigureAwait(false);
        return relinked;
    }

    public async Task RemoveTrackAsync(Guid trackId, CancellationToken cancellationToken = default)
    {
        if (trackId == Guid.Empty)
            throw new ArgumentException("O Id da música não pode ser vazio.", nameof(trackId));

        // A cascata do banco (ON DELETE CASCADE) remove setlists, mapeamentos e vínculos de backing.
        // Nenhum arquivo é tocado no disco.
        await _trackRepository.DeleteAsync(trackId, cancellationToken).ConfigureAwait(false);
    }
}
