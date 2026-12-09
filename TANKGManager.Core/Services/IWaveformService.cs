using TANKGManager.Core.Models;

namespace TANKGManager.Core.Services;

/// <summary>
/// Gera a forma de onda (waveform) de uma faixa para exibição no Timeline Editor.
/// Apenas leitura do arquivo: não interfere na reprodução nem no Master Clock.
/// </summary>
public interface IWaveformService
{
    /// <summary>
    /// Calcula (ou devolve do cache) a forma de onda da faixa.
    /// Retorna null se o arquivo estiver offline ou não puder ser decodificado.
    /// </summary>
    Task<WaveformData?> GetWaveformAsync(Track track, CancellationToken cancellationToken = default);

    /// <summary>
    /// Forma de onda de um arquivo qualquer (ex.: a backing track). Null se não existir ou não decodificar.
    /// </summary>
    Task<WaveformData?> GetFileWaveformAsync(string filePath, CancellationToken cancellationToken = default);
}
