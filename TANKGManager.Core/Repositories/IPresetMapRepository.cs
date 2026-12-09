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
    /// Lança <see cref="Exceptions.DuplicateEntityException"/> se a música já tiver um mapa com esse nome.
    /// </summary>
    Task<PresetMap> CreateAsync(Guid trackId, string name, Guid? copyFromMapId = null);

    /// <summary>Renomeia. Mesmas regras de nome de <see cref="CreateAsync"/>.</summary>
    Task RenameAsync(Guid mapId, string name);

    /// <summary>
    /// Exclui o mapa e seus eventos. Não exclui o último mapa da música
    /// (<see cref="InvalidOperationException"/>). Se era o ativo, o primeiro restante vira ativo.
    /// </summary>
    Task DeleteAsync(Guid mapId);

    /// <summary>Torna o mapa o ativo da sua música (a escolha fica salva).</summary>
    Task SetActiveAsync(Guid mapId);

    /// <summary>Nomes distintos de mapas da biblioteca (para sugerir na setlist), em ordem alfabética.</summary>
    Task<IReadOnlyList<string>> GetAllNamesAsync();
}
