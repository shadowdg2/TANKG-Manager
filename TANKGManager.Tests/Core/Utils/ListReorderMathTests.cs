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
}
