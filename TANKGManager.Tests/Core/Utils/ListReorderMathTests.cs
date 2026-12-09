using TANKGManager.Core.Utils;

namespace TANKGManager.Tests.Core.Utils;

public sealed class ListReorderMathTests
{
    // 3 linhas de 50 px: 0–50, 50–100, 100–150
    private static readonly (double Top, double Height)[] Rows = [(0, 50), (50, 50), (100, 50)];

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(10, 0)]   // metade de cima da 1ª linha → antes dela
    [InlineData(30, 1)]   // metade de baixo da 1ª → depois dela
    [InlineData(74, 1)]
    [InlineData(76, 2)]
    [InlineData(140, 3)]  // fim da lista
    [InlineData(999, 3)]
    public void GetInsertionIndex_UsesRowMidpoints(double y, int expected)
    {
        Assert.Equal(expected, ListReorderMath.GetInsertionIndex(y, Rows));
    }

    [Fact]
    public void GetInsertionIndex_EmptyList_ReturnsZero()
    {
        Assert.Equal(0, ListReorderMath.GetInsertionIndex(10, []));
    }

    [Theory]
    [InlineData(0, 3, 2)] // primeiro → fim
    [InlineData(0, 1, 0)] // solto logo abaixo de si mesmo: não muda
    [InlineData(2, 0, 0)] // último → topo
    [InlineData(1, 1, 1)]
    public void InsertionToTargetIndex_AccountsForRemoval(int current, int insertion, int expected)
    {
        Assert.Equal(expected, ListReorderMath.InsertionToTargetIndex(current, insertion));
    }

    [Theory]
    [InlineData(200, 0)]      // meio da lista: não rola
    [InlineData(60, 0)]       // limite exato da faixa de cima
    [InlineData(340, 0)]      // limite exato da faixa de baixo
    [InlineData(30, -10)]     // metade da faixa de cima: metade da velocidade
    [InlineData(0, -20)]      // na borda: velocidade máxima
    [InlineData(-50, -20)]    // acima da lista: máxima, sem passar dela
    [InlineData(370, 10)]
    [InlineData(400, 20)]
    [InlineData(900, 20)]     // abaixo da lista (sobre o player)
    [InlineData(59.9, -1)]    // bem no começo da faixa: anda pelo menos 1 px
    public void AutoScrollStep_GrowsTowardsTheEdges(double pointerY, double expected)
    {
        Assert.Equal(expected, ListReorderMath.GetAutoScrollStep(pointerY, viewportHeight: 400, edgeZone: 60, maxStep: 20), 3);
    }

    [Fact]
    public void AutoScrollStep_SmallListOrInvalidValues()
    {
        // Lista baixa: a faixa da borda fica limitada a 1/3 da altura, sobrando um meio parado.
        Assert.Equal(0, ListReorderMath.GetAutoScrollStep(45, viewportHeight: 90, edgeZone: 60, maxStep: 20));
        Assert.True(ListReorderMath.GetAutoScrollStep(10, viewportHeight: 90, edgeZone: 60, maxStep: 20) < 0);

        Assert.Equal(0, ListReorderMath.GetAutoScrollStep(10, viewportHeight: 0, edgeZone: 60, maxStep: 20));
        Assert.Equal(0, ListReorderMath.GetAutoScrollStep(double.NaN, viewportHeight: 400, edgeZone: 60, maxStep: 20));
    }
}
