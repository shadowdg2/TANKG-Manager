using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Repositories;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.Tests.Library;

/// <summary>Etapa 8D: zoom da grade de álbuns (medidas, slider e aviso para gravar).</summary>
public sealed class AlbumZoomTests
{
    private static LibraryViewModel CreateViewModel() => new(
        new Mock<ITrackRepository>().Object,
        new Mock<ISetlistRepository>().Object,
        new Mock<ITrackImportService>().Object,
        new Mock<ILibraryIntegrityService>().Object,
        new Mock<IUserInteractionService>().Object,
        new PlayerViewModel(new Mock<IAudioEngine>().Object));

    [Fact]
    public void Layout_DefaultZoom_KeepsTheOriginalLook()
    {
        Assert.Equal(new AlbumGridLayout(190, 12, 166, 14), AlbumGridLayout.ForZoom(AlbumGridLayout.DefaultZoom));
    }

    [Theory]
    [InlineData(0.6)]
    [InlineData(0.75)]
    [InlineData(1.0)]
    [InlineData(1.3)]
    public void Layout_CoverFillsTheCardInsideThePadding(double zoom)
    {
        var layout = AlbumGridLayout.ForZoom(zoom);
        Assert.Equal(layout.CardWidth - 2 * layout.CardPadding, layout.CoverSize);
        Assert.Equal(Math.Round(layout.CardWidth), layout.CardWidth); // pixels inteiros: capas nítidas
    }

    [Fact]
    public void Layout_SmallerZoom_FitsMoreAlbums()
    {
        static double Step(double z) => AlbumGridLayout.ForZoom(z).CardWidth + AlbumGridLayout.ForZoom(z).Spacing;

        Assert.True(Step(0.6) < Step(0.8));
        Assert.True(Step(0.8) < Step(1.0));
        Assert.True(Step(1.0) < Step(1.3));
    }

    [Theory]
    [InlineData(0.1, AlbumGridLayout.MinZoom)]
    [InlineData(5.0, AlbumGridLayout.MaxZoom)]
    [InlineData(double.NaN, AlbumGridLayout.DefaultZoom)]
    [InlineData(double.PositiveInfinity, AlbumGridLayout.DefaultZoom)]
    public void ClampZoom_KeepsTheValueInsideTheSlider(double input, double expected)
    {
        Assert.Equal(expected, AlbumGridLayout.ClampZoom(input));
    }

    [Fact]
    public void ViewModel_StartsAtTheOriginalSize()
    {
        var vm = CreateViewModel();

        Assert.Equal(AlbumGridLayout.DefaultZoom, vm.AlbumZoom);
        Assert.Equal(AlbumGridLayout.MinZoom, vm.AlbumZoomMinimum);
        Assert.Equal(AlbumGridLayout.MaxZoom, vm.AlbumZoomMaximum);
        Assert.Equal("100%", vm.AlbumZoomDisplay);
    }

    [Fact]
    public void MovingTheSlider_UpdatesLayoutAndAsksToSave()
    {
        var vm = CreateViewModel();
        var saved = new List<double>();
        var changed = new List<string?>();
        vm.AlbumZoomChanged += (_, z) => saved.Add(z);
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.AlbumZoom = 0.7;

        Assert.Equal(AlbumGridLayout.ForZoom(0.7), vm.AlbumLayout);
        Assert.Equal("70%", vm.AlbumZoomDisplay);
        Assert.Equal([0.7], saved);
        Assert.Contains(nameof(LibraryViewModel.AlbumLayout), changed);
    }

    [Fact]
    public void SettingTheSameZoom_DoesNotSaveAgain()
    {
        var vm = CreateViewModel();
        var saved = 0;
        vm.AlbumZoomChanged += (_, _) => saved++;

        vm.AlbumZoom = AlbumGridLayout.DefaultZoom;

        Assert.Equal(0, saved);
    }

    [Fact]
    public void ZoomOutsideTheLimits_IsClamped()
    {
        var vm = CreateViewModel();

        vm.AlbumZoom = 9;

        Assert.Equal(AlbumGridLayout.MaxZoom, vm.AlbumZoom);
    }

    [Fact]
    public void LoadAlbumZoom_AppliesTheSavedValueWithoutSavingAgain()
    {
        var vm = CreateViewModel();
        var saved = 0;
        vm.AlbumZoomChanged += (_, _) => saved++;

        vm.LoadAlbumZoom(0.8);

        Assert.Equal(0.8, vm.AlbumZoom);
        Assert.Equal(AlbumGridLayout.ForZoom(0.8), vm.AlbumLayout);
        Assert.Equal(0, saved);
    }
}
