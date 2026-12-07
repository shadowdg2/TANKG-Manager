namespace TANKGManager.Core.Utils;

/// <summary>Cálculos do arrastar-e-soltar para reordenar listas (independentes de WPF).</summary>
public static class ListReorderMath
{
    /// <summary>
    /// Ponto de inserção (0..N) para a posição vertical do mouse: antes da primeira linha cujo
    /// meio fica abaixo do mouse. <paramref name="rows"/> = topo e altura de cada linha, em ordem.
    /// </summary>
    public static int GetInsertionIndex(double mouseY, IReadOnlyList<(double Top, double Height)> rows)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (mouseY < rows[i].Top + rows[i].Height / 2)
                return i;
        }
        return rows.Count;
    }

    /// <summary>
    /// Converte o ponto de inserção no índice final do item depois de removido da posição atual.
    /// Ex.: item 0 solto no ponto 3 (entre os itens 2 e 3) termina no índice 2.
    /// </summary>
    public static int InsertionToTargetIndex(int currentIndex, int insertionIndex) =>
        insertionIndex > currentIndex ? insertionIndex - 1 : insertionIndex;
}
