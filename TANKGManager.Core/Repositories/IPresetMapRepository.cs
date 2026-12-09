using TANKGManager.Core.Models;

namespace TANKGManager.Core.Repositories;

/// <summary>
/// Mapas de presets das músicas (várias linhas do tempo por música, uma ativa).
/// </summary>
public interface IPresetMapRepository
{
    /// <summary>
    /// Mapas da música em ordem. Garante que exista pelo menos um (o mapa padrão, ativo) e que
    /// exatamente um esteja ativo.
    /// </summary>
    Task<IReadOnlyList<PresetMap>> EnsureMapsAsync(Guid trackId);

    /// <summary>
    /// Cria um mapa (vazio ou cópia dos eventos de <paramref name="copyFromMapId"/>) no fim da lista.
    /// A cópia de um mapa da backing também segue a backing.
    /// Lança <see cref="Exceptions.DuplicateEntityException"/> se a música já tiver um mapa com esse nome.
    /// </summary>
    Task<PresetMap> CreateAsync(Guid trackId, string name, Guid? copyFromMapId = null);

    /// <summary>
    /// Cria um mapa que segue a backing, copiando <paramref name="sourceMapId"/> já deslocado por
    /// <paramref name="backingOffsetMs"/> (ver <see cref="Utils.PresetMapMath.ShiftToBackingTime"/>).
    /// Ele passa a ser o escolhido para a chave em Backing.
    /// </summary>
    Task<PresetMap> CreateBackingCopyAsync(Guid trackId, string name, Guid sourceMapId, long backingOffsetMs);

    /// <summary>Renomeia. Mesmas regras de nome de <see cref="CreateAsync"/>.</summary>
    Task RenameAsync(Guid mapId, string name);

    /// <summary>
    /// Exclui o mapa e seus eventos. Não exclui o último mapa normal (que segue a original) da música
    /// (<see cref="InvalidOperationException"/>). Se era o ativo, o primeiro normal restante vira
    /// ativo; se era o escolhido para a backing, a chave em Backing volta a usar o ativo.
    /// </summary>
    Task DeleteAsync(Guid mapId);

    /// <summary>
    /// Torna o mapa o escolhido da sua música para a chave <paramref name="source"/> (a escolha fica
    /// salva). Um mapa da backing não pode ser o escolhido para Original (<see cref="InvalidOperationException"/>).
    /// </summary>
    Task SetActiveAsync(Guid mapId, AudioSourceMode source = AudioSourceMode.Original);

    /// <summary>Nomes distintos de mapas da biblioteca (para sugerir na setlist), em ordem alfabética.</summary>
    Task<IReadOnlyList<string>> GetAllNamesAsync();
}
