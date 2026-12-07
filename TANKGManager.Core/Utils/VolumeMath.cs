namespace TANKGManager.Core.Utils;

/// <summary>
/// Curva de volume "logarítmica" (perceptual).
///
/// O ouvido humano percebe intensidade de forma logarítmica: cada ~10 dB a menos soa como
/// "metade do volume". Num controle LINEAR (posição = ganho), quase toda a variação audível fica
/// no começo da barra; de 40% a 100% a diferença mal se percebe.
///
/// Aqui a posição da barra (0..1) vira DECIBÉIS de forma linear — de −<see cref="DynamicRangeDb"/> dB
/// até 0 dB — e só então é convertida em ganho (amplitude) com ganho = 10^(dB/20).
/// Assim, cada trecho da barra muda o volume na mesma proporção percebida.
///
/// Perto do zero, um curto trecho linear leva o ganho até o silêncio absoluto (0 = mudo).
/// </summary>
public static class VolumeMath
{
    /// <summary>Faixa coberta pela barra: 100% = 0 dB (volume original) ... ~0% = −50 dB.</summary>
    public const double DynamicRangeDb = 50;

    /// <summary>Abaixo desta posição o ganho cai linearmente até 0 (mudo).</summary>
    public const double SilenceRampPosition = 0.05;

    private static double DbCurve(double position) => Math.Pow(10, (position - 1) * DynamicRangeDb / 20);

    private static readonly double GainAtRampEnd = DbCurve(SilenceRampPosition);

    /// <summary>Converte a posição da barra (0..1) no ganho aplicado ao áudio (0..1).</summary>
    public static float PositionToGain(double position)
    {
        if (double.IsNaN(position) || position <= 0) return 0f;
        if (position >= 1) return 1f;

        var gain = position < SilenceRampPosition
            ? GainAtRampEnd * position / SilenceRampPosition
            : DbCurve(position);

        return (float)gain;
    }

    /// <summary>Inverso de <see cref="PositionToGain"/>: em que ponto da barra está um ganho.</summary>
    public static double GainToPosition(float gain)
    {
        if (float.IsNaN(gain) || gain <= 0) return 0;
        if (gain >= 1) return 1;

        if (gain < GainAtRampEnd)
            return gain / GainAtRampEnd * SilenceRampPosition;

        return 1 + 20 * Math.Log10(gain) / DynamicRangeDb;
    }

    /// <summary>Ganho em decibéis (útil para exibir/depurar). 0 → −∞.</summary>
    public static double GainToDb(float gain) => gain <= 0 ? double.NegativeInfinity : 20 * Math.Log10(gain);
}
