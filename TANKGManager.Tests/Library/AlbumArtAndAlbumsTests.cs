using Moq;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;
using TANKGManager.Infrastructure.Import;
using TANKGManager.Infrastructure.Library;
using TANKGManager.Infrastructure.Persistence;
using TANKGManager.Tests.Persistence;

namespace TANKGManager.Tests.Library;

/// <summary>Visão Álbuns (grade → página do álbum) e aplicação das capas na biblioteca e no player.</summary>
public sealed class AlbumArtAndAlbumsTests
{
    private static Track MakeTrack(string title, string artist, string album, int? number) =>
        new(Guid.NewGuid(), $@"C:\Music\{Guid.NewGuid():N}.mp3", $"hash{Guid.NewGuid():N}",
            title, artist, album, number, 200_000, false, DateTimeOffset.UtcNow);

    [Fact]
    public void GroupByAlbum_ReturnsFlatListOrderedByAlbumThenArtist()
    {
        var tracks = new[]
        {
            MakeTrack("Aces High", "Iron Maiden", "Powerslave", 1),
            MakeTrack("Hells Bells", "AC/DC", "Back in Black", 1),
            MakeTrack("Intro", "Banda B", "Ao Vivo", 1),
            MakeTrack("Intro", "Banda A", "Ao Vivo", 1),
            MakeTrack("2 Minutes", "Iron Maiden", "Powerslave", 2)
        };

        var albums = LibraryOrganizer.GroupByAlbum(tracks);

        Assert.Equal(
            ["Ao Vivo|Banda A", "Ao Vivo|Banda B", "Back in Black|AC/DC", "Powerslave|Iron Maiden"],
            albums.Select(a => $"{a.Album}|{a.Artist}").ToArray());
        Assert.Equal(["Aces High", "2 Minutes"], albums[3].Tracks.Select(t => t.Title).ToArray());
    }

    [Fact]
    public void AlbumGroupViewModel_UsesFirstAvailableCover()
    {
        var t1 = MakeTrack("A", "X", "Album", 1);
        var t2 = MakeTrack("B", "X", "Album", 2);
        var album = new AlbumGroupViewModel(LibraryOrganizer.GroupByAlbum([t1, t2])[0]);

        Assert.Null(album.AlbumArtPath);
        Assert.Equal("2 músicas", album.TrackCountDisplay);

        album.ApplyAlbumArt(t2.Id, @"C:\covers\b.jpg");
        Assert.Equal(@"C:\covers\b.jpg", album.AlbumArtPath);
        Assert.Equal(@"C:\covers\b.jpg", album.Tracks[1].AlbumArtPath);

        album.ApplyAlbumArt(Guid.NewGuid(), @"C:\covers\outra.jpg"); // faixa de outro álbum: ignora
        Assert.Equal(@"C:\covers\b.jpg", album.AlbumArtPath);
    }

    [Fact]
    public async Task LibraryViewModel_AlbumsView_OpenAlbum_PlaybackContextAndCovers()
    {
        var db = new TempSqliteDatabase();
        await db.InitializeAsync();
        try
        {
            var trackRepo = new SqliteTrackRepository(db.ConnectionFactory);
            var setlistRepo = new SqliteSetlistRepository(db.ConnectionFactory);
            var hasher = new Sha256FileHasher();

            var a1 = await trackRepo.AddAsync(MakeTrack("Faixa 1", "Banda", "Primeiro", 1));
            var a2 = await trackRepo.AddAsync(MakeTrack("Faixa 2", "Banda", "Primeiro", 2));
            var b1 = await trackRepo.AddAsync(MakeTrack("Solo", "Outra", "Segundo", 1));

            var art = new Mock<IAlbumArtService>();
            art.Setup(s => s.GetAlbumArtPathAsync(It.IsAny<Track>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync((Track t, CancellationToken _) => t.Album == "Primeiro" ? $@"C:\covers\{t.Title}.jpg" : null);

            var vm = new LibraryViewModel(
                trackRepo, setlistRepo,
                new TrackImportService(trackRepo, new TagLibAudioMetadataReader(), hasher),
                new LibraryIntegrityService(trackRepo, hasher),
                Mock.Of<IUserInteractionService>(),
                new PlayerViewModel(Mock.Of<IAudioEngine>()),
                art.Object);

            await vm.LoadAsync();
            await vm.LoadAlbumArtAsync();

            // Capas aplicadas na lista, nos artistas e nos álbuns
            Assert.Equal(@"C:\covers\Faixa 1.jpg", vm.DisplayedTracks.Single(t => t.Id == a1.Id).AlbumArtPath);
            Assert.Null(vm.DisplayedTracks.Single(t => t.Id == b1.Id).AlbumArtPath);
            Assert.Equal(["Primeiro", "Segundo"], vm.Albums.Select(a => a.Album).ToArray());
            Assert.Equal(@"C:\covers\Faixa 1.jpg", vm.Albums[0].AlbumArtPath);
            Assert.Null(vm.Albums[1].AlbumArtPath);
            Assert.Equal(@"C:\covers\Faixa 1.jpg",
                vm.ArtistGroups.Single(g => g.Artist == "Banda").Albums[0].AlbumArtPath);

            // Cada capa é extraída uma única vez (cache por faixa)
            await vm.LoadAlbumArtAsync();
            art.Verify(s => s.GetAlbumArtPathAsync(It.Is<Track>(t => t.Id == a1.Id), It.IsAny<CancellationToken>()), Times.Once);

            // Grade de álbuns → página do álbum → voltar
            vm.SelectAlbumsCommand.Execute(null);
            Assert.True(vm.IsAlbumGridVisible);
            Assert.False(vm.IsAlbumDetailVisible);
            Assert.False(vm.IsFlatTrackListVisible);

            vm.OpenAlbumCommand.Execute(vm.Albums[0]);
            Assert.Same(vm.Albums[0], vm.SelectedAlbum);
            Assert.True(vm.IsAlbumDetailVisible);
            Assert.False(vm.IsAlbumGridVisible);

            // Tocar uma faixa dentro do álbum usa só as faixas do álbum como fila
            var context = vm.GetPlaybackContext(vm.SelectedAlbum!.Tracks[1]).ToList();
            Assert.Equal([a1.Id, a2.Id], context.Select(t => t.Id).ToArray());

            vm.BackToAlbumsCommand.Execute(null);
            Assert.Null(vm.SelectedAlbum);
            Assert.True(vm.IsAlbumGridVisible);

            // Visão Artistas: a fila é o álbum da faixa
            vm.SelectArtistsCommand.Execute(null);
            var soloItem = vm.ArtistGroups.Single(g => g.Artist == "Outra").Albums[0].Tracks[0];
            Assert.Equal([b1.Id], vm.GetPlaybackContext(soloItem).Select(t => t.Id).ToArray());

            // Todas as Músicas: a fila é a lista exibida inteira
            vm.SelectAllTracksCommand.Execute(null);
            Assert.True(vm.IsFlatTrackListVisible);
            Assert.Equal(3, vm.GetPlaybackContext(vm.DisplayedTracks[0]).Count());
        }
        finally
        {
            await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task PlayerViewModel_LoadsCoverOfCurrentTrack()
    {
        var track = MakeTrack("Com capa", "Banda", "Album", 1);
        var art = new Mock<IAlbumArtService>();
        art.Setup(s => s.GetAlbumArtPathAsync(track, It.IsAny<CancellationToken>())).ReturnsAsync(@"C:\covers\x.png");
        var engine = new Mock<IAudioEngine>();
        var player = new PlayerViewModel(engine.Object, art.Object);

        Assert.Null(player.CurrentAlbumArtPath);
        await player.PlayTrackAsync(track);

        Assert.Equal(@"C:\covers\x.png", player.CurrentAlbumArtPath);
    }

    [Fact]
    public async Task PlayerViewModel_WithoutArtService_HasNoCover()
    {
        var player = new PlayerViewModel(Mock.Of<IAudioEngine>());
        await player.PlayTrackAsync(MakeTrack("Sem serviço", "B", "A", 1));
        Assert.Null(player.CurrentAlbumArtPath);
    }
}
