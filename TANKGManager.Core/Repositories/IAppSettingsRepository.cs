using TANKGManager.Core.Models;

namespace TANKGManager.Core.Repositories;

/// <summary>Leitura e gravação das preferências do usuário.</summary>
public interface IAppSettingsRepository
{
    Task<AppSettings> LoadAsync();
    Task SaveAsync(AppSettings settings);

    /// <summary>
    /// Lê, altera e grava numa única operação protegida. Cada parte do app muda só o seu campo
    /// (cor, volume, MIDI...) sem apagar o que outra parte gravou.
    /// </summary>
    Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> update);
}
