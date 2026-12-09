using TANKGManager.Core.ViewModels;

namespace TANKGManager.Core.Services;

/// <summary>Resposta do diálogo de afinação. Tuning null = sem afinação.</summary>
public sealed record TuningChoice(string? Tuning);

/// <summary>
/// Abstração para interações com o usuário (diálogos de arquivo, confirmações e entrada de texto).
/// </summary>
public interface IUserInteractionService
{
    /// <summary>Abre o seletor de arquivos permitindo escolher VÁRIAS músicas. Lista vazia = cancelado.</summary>
    IReadOnlyList<string> PickAudioFilesToImport();
    string? PickAudioFileToRelink(string trackTitle);

    /// <summary>
    /// Seletor do arquivo de backing track (.mp3, .m4a, .wav, .flac; mostra também .webm/.opus
    /// para que o app possa explicar que é preciso converter). Null = cancelado.
    /// </summary>
    string? PickBackingTrackFile(string trackTitle);

    /// <summary>Música que já tem backing: trocar o arquivo, remover o vínculo ou cancelar.</summary>
    BackingTrackAction AskBackingTrackAction(string trackTitle, string currentFileName, bool isOffline);

    /// <summary>
    /// Pergunta a afinação: categorias de <see cref="Models.GuitarTuning.Groups"/> ou nome livre;
    /// <paramref name="suggestions"/> = afinações personalizadas já usadas. null = cancelou;
    /// <see cref="TuningChoice.Tuning"/> null = "sem afinação".
    /// </summary>
    TuningChoice? PromptForTuning(string title, string message, string? currentTuning, IReadOnlyList<string> suggestions);
    string? PromptForText(string title, string message, string initialValue = "");

    /// <summary>
    /// Diálogo "BPM..." (8B), ligado ao <paramref name="editor"/>: campo do BPM, Detectar, ½, ×2 e a
    /// contagem desta música. true = confirmou (os valores ficam no editor); false = cancelou.
    /// </summary>
    bool EditBpm(string title, BpmEditorViewModel editor);
    SetlistItemViewModel? PickSetlist(IReadOnlyList<SetlistItemViewModel> setlists, string trackTitle);
    bool Confirm(string title, string message);

    /// <summary>
    /// Escolha de uma opção numa lista (caixa de seleção). Retorna o índice escolhido ou null se cancelou.
    /// </summary>
    int? PromptForChoice(string title, string message, IReadOnlyList<string> options, int selectedIndex);
    void ShowInfo(string title, string message);
    void ShowError(string title, string message);

    /// <summary>
    /// Solicita ao usuário a seleção de Banco (1-9) e Posição (1-4/A-D) para Quick Mapping.
    /// Retorna null se cancelado, ou tupla (bank, position) se confirmado.
    /// </summary>
    (int Bank, int Position)? PromptForBankAndPosition(string title, string message, int initialBank = 1, int initialPosition = 1);
}
