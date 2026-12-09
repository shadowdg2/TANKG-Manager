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

    /// <summary>
    /// Rolagem automática durante o arraste: quanto rolar (em pixels, a cada passo) conforme a
    /// posição do mouse na área visível da lista. Negativo = para cima, positivo = para baixo,
    /// 0 = fora das bordas. Dentro da faixa da borda, a velocidade cresce quanto mais perto dela;
    /// passando da borda (mouse acima ou abaixo da lista), rola na velocidade máxima.
    /// </summary>
    /// <param name="pointerY">Posição do mouse relativa ao topo da área visível.</param>
    /// <param name="viewportHeight">Altura da área visível.</param>
    /// <param name="edgeZone">Altura da faixa de cada borda que ativa a rolagem (limitada a 1/3 da área).</param>
    /// <param name="maxStep">Passo máximo, em pixels.</param>
    public static double GetAutoScrollStep(double pointerY, double viewportHeight, double edgeZone, double maxStep)
    {
        if (viewportHeight <= 0 || edgeZone <= 0 || maxStep <= 0 || double.IsNaN(pointerY))
            return 0;

        var zone = Math.Min(edgeZone, viewportHeight / 3);

        double strength;
        if (pointerY < zone)
            strength = -(zone - pointerY) / zone;
        else if (pointerY > viewportHeight - zone)
            strength = (pointerY - (viewportHeight - zone)) / zone;
        else
            return 0;

        strength = Math.Clamp(strength, -1, 1);
        var step = maxStep * strength;
        return Math.Abs(step) < 1 ? Math.Sign(step) : step; // sempre anda pelo menos 1 px
    }
}
