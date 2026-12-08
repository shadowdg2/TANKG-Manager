using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>O que o usuário escolheu no menu "Backing track..." de uma música que já tem backing.</summary>
public enum BackingTrackAction
{
    Cancel = 0,

    /// <summary>Escolher outro arquivo (trocar, ou relocalizar se o atual sumiu do disco).</summary>
    ChangeFile = 1,

    /// <summary>Remover só o vínculo (o arquivo continua no disco).</summary>
    Remove = 2
}

/// <summary>
/// Regras de vínculo das backing tracks. Por enquanto, uma backing por música
/// (o banco já aceita várias). Nenhuma operação apaga arquivos do disco.
/// </summary>
public interface IBackingTrackService
{
    /// <summary>A backing da música (offline conferido no disco agora), ou null se ela não tiver.</summary>
    Task<BackingTrack?> GetForTrackAsync(Guid trackId);

    /// <summary>Backing de cada música que tem uma (para o selo "BT" da biblioteca).</summary>
    Task<IReadOnlyDictionary<Guid, BackingTrack>> GetAllByTrackAsync();

    /// <summary>
    /// Vincula um arquivo à música. Se ela já tinha backing:
    /// - arquivo antigo offline (sumiu do disco): relocaliza, mantendo offset, volume e modo;
    /// - arquivo antigo online: troca de arquivo e zera o offset (outro arquivo, outro alinhamento).
    /// Aceita .mp3, .m4a, .wav e .flac; para .webm/.opus pede para converter para MP3.
    /// </summary>
    Task<BackingTrack> LinkAsync(Guid trackId, string filePath);

    /// <summary>Remove o vínculo da música (o arquivo no disco não é tocado).</summary>
    Task UnlinkAsync(Guid trackId);

    /// <summary>Salva só offset, volume e Original/Backing (nunca arquivo nem estado offline).</summary>
    Task SaveAsync(BackingTrack backing);
}
