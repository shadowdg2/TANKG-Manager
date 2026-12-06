using TANKGManager.Core.ViewModels;

namespace TANKGManager.Core.Services;

/// <summary>
/// Abstração para interações com o usuário (diálogos de arquivo, confirmações e entrada de texto).
/// </summary>
public interface IUserInteractionService
{
    string? PickAudioFileToImport();
    string? PickAudioFileToRelink(string trackTitle);
    string? PromptForText(string title, string message, string initialValue = "");
    SetlistItemViewModel? PickSetlist(IReadOnlyList<SetlistItemViewModel> setlists, string trackTitle);
    bool Confirm(string title, string message);
    void ShowInfo(string title, string message);
    void ShowError(string title, string message);

    /// <summary>
    /// Solicita ao usuário a seleção de Banco (1-9) e Posição (1-4/A-D) para Quick Mapping.
    /// Retorna null se cancelado, ou tupla (bank, position) se confirmado.
    /// </summary>
    (int Bank, int Position)? PromptForBankAndPosition(string title, string message, int initialBank = 1, int initialPosition = 1);
}
