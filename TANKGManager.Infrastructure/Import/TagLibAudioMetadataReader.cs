using TANKGManager.Core.Exceptions;
using TANKGManager.Core.Models;
using TANKGManager.Core.Services;

namespace TANKGManager.Infrastructure.Import;

/// <summary>
/// Leitor de metadados de áudio baseado em TagLibSharp com fallbacks seguros.
/// </summary>
public sealed class TagLibAudioMetadataReader : IAudioMetadataReader
{
    public AudioMetadata ReadMetadata(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("O caminho do arquivo é obrigatório.", nameof(filePath));

        if (!File.Exists(filePath))
            throw new AudioFileAccessException($"Arquivo não encontrado: '{filePath}'.");

        try
        {
            using var file = TagLib.File.Create(filePath);
            var tag = file.Tag;

            var title = !string.IsNullOrWhiteSpace(tag.Title)
                ? tag.Title.Trim()
                : Path.GetFileNameWithoutExtension(filePath);

            var rawArtist = !string.IsNullOrWhiteSpace(tag.FirstPerformer)
                ? tag.FirstPerformer
                : tag.FirstAlbumArtist;

            var artist = !string.IsNullOrWhiteSpace(rawArtist)
                ? rawArtist.Trim()
                : "Artista Desconhecido";

            var album = !string.IsNullOrWhiteSpace(tag.Album)
                ? tag.Album.Trim()
                : "Álbum Desconhecido";

            int? trackNumber = tag.Track > 0 ? (int)tag.Track : null;
            var durationMs = Math.Max(0L, (long)Math.Round(file.Properties.Duration.TotalMilliseconds));

            return new AudioMetadata(title, artist, album, trackNumber, durationMs);
        }
        catch (TagLib.UnsupportedFormatException ex)
        {
            throw new UnsupportedAudioFormatException($"Formato de áudio não suportado para leitura de metadados: '{filePath}'.", ex);
        }
        catch (TagLib.CorruptFileException ex)
        {
            throw new AudioFileAccessException($"Arquivo de áudio corrompido ou ilegível: '{filePath}'.", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new AudioFileAccessException($"Não foi possível ler o arquivo '{filePath}'.", ex);
        }
    }
}
