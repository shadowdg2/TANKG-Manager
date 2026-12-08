using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;

namespace TANKGManager.Infrastructure.Library;

/// <summary>
/// Vincula, troca e remove backing tracks. Uma por música por enquanto: usa sempre a mais antiga.
/// Só mexe no banco; os arquivos no disco nunca são apagados.
/// </summary>
public sealed class BackingTrackService : IBackingTrackService
{
    private readonly IBackingTrackRepository _backingRepository;
    private readonly ITrackRepository _trackRepository;
    private readonly Func<DateTimeOffset> _now;

    public BackingTrackService(IBackingTrackRepository backingRepository, ITrackRepository trackRepository, Func<DateTimeOffset>? now = null)
    {
        _backingRepository = backingRepository ?? throw new ArgumentNullException(nameof(backingRepository));
        _trackRepository = trackRepository ?? throw new ArgumentNullException(nameof(trackRepository));
        _now = now ?? (() => DateTimeOffset.Now);
    }

    /// <summary>
    /// A backing da música, com o estado offline conferido no disco agora (e corrigido no banco
    /// se mudou). Assim o menu oferece "Relocalizar" mesmo sem a verificação de integridade.
    /// </summary>
    public async Task<BackingTrack?> GetForTrackAsync(Guid trackId)
    {
        var stored = await GetStoredAsync(trackId).ConfigureAwait(false);
        if (stored is null)
            return null;

        var missing = !File.Exists(stored.FilePath);
        if (missing == stored.IsOffline)
            return stored;

        var refreshed = stored.WithOffline(missing);
        await _backingRepository.UpdateAsync(refreshed).ConfigureAwait(false);
        return refreshed;
    }

    private async Task<BackingTrack?> GetStoredAsync(Guid trackId)
    {
        var list = await _backingRepository.GetByTrackIdAsync(trackId).ConfigureAwait(false);
        return list.Count > 0 ? list[0] : null;
    }

    public async Task<IReadOnlyDictionary<Guid, BackingTrack>> GetAllByTrackAsync()
    {
        var all = await _backingRepository.GetAllAsync().ConfigureAwait(false);
        var result = new Dictionary<Guid, BackingTrack>();
        foreach (var backing in all)
            result.TryAdd(backing.TrackId, backing); // GetAllAsync já vem em ordem de AddedAt
        return result;
    }

    public async Task<BackingTrack> LinkAsync(Guid trackId, string filePath)
    {
        if (trackId == Guid.Empty)
            throw new ArgumentException("O Id da música não pode ser vazio.", nameof(trackId));
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("O caminho do arquivo é obrigatório.", nameof(filePath));

        var fullPath = Path.GetFullPath(filePath);
        LibraryIntegrityService.ValidateBackingFile(fullPath);

        _ = await _trackRepository.GetByIdAsync(trackId).ConfigureAwait(false)
            ?? throw new EntityNotFoundException($"Música '{trackId}' não encontrada na biblioteca.");

        var existing = await GetStoredAsync(trackId).ConfigureAwait(false);
        if (existing is null)
        {
            var created = BackingTrack.CreateNew(trackId, fullPath, _now());
            await _backingRepository.AddAsync(created).ConfigureAwait(false);
            return created;
        }

        // Relocalizar = o arquivo antigo não está mais no disco (conferido agora, não pela marca
        // gravada, que só muda depois da verificação de integridade). Nesse caso, e se for o mesmo
        // arquivo, o alinhamento é mantido. Trocar por outro arquivo que existe zera o offset.
        var isRelocation = existing.IsOffline || !File.Exists(existing.FilePath);
        var sameFile = string.Equals(existing.FilePath, fullPath, StringComparison.OrdinalIgnoreCase);

        var updated = sameFile || isRelocation
            ? existing.WithFilePath(fullPath)
            : existing.WithFilePath(fullPath).WithOffset(0);

        await _backingRepository.UpdateAsync(updated).ConfigureAwait(false);
        return updated;
    }

    public async Task UnlinkAsync(Guid trackId)
    {
        foreach (var backing in await _backingRepository.GetByTrackIdAsync(trackId).ConfigureAwait(false))
            await _backingRepository.DeleteAsync(backing.Id).ConfigureAwait(false);
    }

    /// <summary>
    /// Salva só os ajustes do usuário (offset, volume, Original/Backing) sobre o registro atual do
    /// banco. Arquivo e estado offline não são regravados: uma cópia antiga em memória (ex.: no
    /// player) não desfaz uma relocalização ou a verificação de integridade.
    /// </summary>
    public async Task SaveAsync(BackingTrack backing)
    {
        ArgumentNullException.ThrowIfNull(backing);

        var stored = await _backingRepository.GetByIdAsync(backing.Id).ConfigureAwait(false);
        if (stored is null)
            return; // vínculo removido enquanto isso: nada a salvar

        var merged = new BackingTrack(
            stored.Id, stored.TrackId, stored.FilePath,
            backing.OffsetMs, backing.Volume, backing.PreferredMode,
            stored.IsOffline, stored.AddedAt, backing.IsModeChosenByUser);

        await _backingRepository.UpdateAsync(merged).ConfigureAwait(false);
    }
}
