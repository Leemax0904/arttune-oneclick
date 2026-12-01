using System.Globalization;
using System.Text;
namespace ArtTuneOneClick.Core.Audio;
// Peaking biquads use the RBJ Audio EQ Cookbook formula, published by W3C.
public sealed record PeakEqFilter(double Frequency, double Q, double Gain)
{
    internal BiquadCoefficients Coefficients()
    {
        double a = Math.Pow(10, Gain / 40), w = 2 * Math.PI * Frequency / 48000, alpha = Math.Sin(w) / (2 * Q), c = Math.Cos(w);
        double b0 = 1 + alpha * a, b1 = -2 * c, b2 = 1 - alpha * a, a0 = 1 + alpha / a, a1 = -2 * c, a2 = 1 - alpha / a;
        return new(b0 * b0 + b1 * b1 + b2 * b2, 2 * (b0 * b1 + b1 * b2), 2 * b0 * b2,
            a0 * a0 + a1 * a1 + a2 * a2, 2 * (a0 * a1 + a1 * a2), 2 * a0 * a2);
    }
    public double At(double frequency)
    {
        double angle = 2 * Math.PI * frequency / 48000;
        return Coefficients().AtCos(Math.Cos(angle), Math.Cos(2 * angle));
    }
}
internal readonly record struct BiquadCoefficients(double BConst, double BCos1, double BCos2, double AConst, double ACos1, double ACos2)
{
    public double AtCos(double cw, double c2w)
        => 10 * Math.Log10(Math.Max(1e-24, BConst + BCos1 * cw + BCos2 * c2w) / Math.Max(1e-24, AConst + ACos1 * cw + ACos2 * c2w));
}
public sealed record AutoEqResult(IReadOnlyList<PeakEqFilter> Filters, double Preamp, double BeforeError, double AfterError)
{
    public string ToEapo(string headphone, string game, string version, string source)
    {
        static string Safe(string text) => text.Replace('\n', ' ').Replace('\r', ' ');
        var text = new StringBuilder($"# ArtTune automatic headphone EQ\n# Headphone: {Safe(headphone)}\n# Game: {Safe(game)} {Safe(version)}\n# Measurement: {Safe(source)}\n# Algorithm: {AutoEqOptimizer.Algorithm}\n");
        text.AppendLine("Preamp: " + Preamp.ToString("F2", CultureInfo.InvariantCulture) + " dB");
        for (int i = 0; i < Filters.Count; i++)
        {
            var f = Filters[i];
            text.AppendLine(FormattableString.Invariant($"Filter {i + 1}: ON PK Fc {f.Frequency:F2} Hz Gain {f.Gain:F2} dB Q {f.Q:F3}"));
        }
        return text.ToString();
    }
}
public static class AutoEqOptimizer
{
    public const string Algorithm = "ArtTune-PEQ-1";
    private static readonly double[] Frequencies = Enumerable.Range(0, 208).Select(i => 20 * Math.Pow(7500.0 / 20, i / 207.0)).ToArray();
    private static readonly double[] CosW = Frequencies.Select(f => Math.Cos(2 * Math.PI * f / 48000)).ToArray();
    private static readonly double[] Cos2W = Frequencies.Select(f => Math.Cos(4 * Math.PI * f / 48000)).ToArray();
    private static double Loss(double[] residual, PeakEqFilter candidate)
    {
        var coeff = candidate.Coefficients();
        double sum = 0;
        for (int i = 0; i < residual.Length; i++) { double diff = residual[i] - coeff.AtCos(CosW[i], Cos2W[i]); sum += diff * diff; }
        return sum / residual.Length;
    }
    public static AutoEqResult Generate(FrequencyCurve measurement, FrequencyCurve target, CancellationToken ct = default)
    {
        // One-sixth octave smoothing avoids chasing narrow measurement resonances.
        var smooth = Frequencies.Select(f => Enumerable.Range(-3, 7).Average(i =>
            (target.At(f * Math.Pow(2, i / 36.0)) - target.At(500)) - (measurement.At(f * Math.Pow(2, i / 36.0)) - measurement.At(500)))).Select(v => Math.Clamp(v, -12, 12)).ToArray();
        var filters = new List<PeakEqFilter>(); var response = new double[Frequencies.Length];
        double Error(double[] residual) => residual.Average(x => x * x);
        double before = Math.Sqrt(Error(smooth));
        for (int band = 0; band < 10; band++)
        {
            ct.ThrowIfCancellationRequested();
            var residual = smooth.Select((v, i) => v - response[i]).ToArray();
            var loss = Error(residual); var bestLoss = loss; PeakEqFilter? best = null;
            foreach (int index in Enumerable.Range(0, Frequencies.Length).Where(i => i % 3 == 0).OrderByDescending(i => Math.Abs(residual[i])).Take(32))
            foreach (double q in new[] { 0.5, 0.7, 1.0, 1.4, 2.0, 3.0, 4.5, 6.0 })
            {
                var candidate = new PeakEqFilter(Frequencies[index], q, Math.Clamp(residual[index], -12, 12));
                double candidateLoss = Loss(residual, candidate);
                if (candidateLoss < bestLoss) { bestLoss = candidateLoss; best = candidate; }
            }
            if (best == null || loss - bestLoss < 0.0001 || Math.Abs(best.Gain) < 0.05) break;
            filters.Add(best);
            var bestCoeff = best.Coefficients();
            for (int i = 0; i < response.Length; i++) response[i] += bestCoeff.AtCos(CosW[i], Cos2W[i]);
        }
        // Coordinate refinement in log-frequency/log-Q/gain space.
        foreach (double step in new[] { 0.18, 0.08, 0.03, 0.01 })
        for (int pass = 0; pass < 3; pass++)
        for (int band = 0; band < filters.Count; band++)
        {
            ct.ThrowIfCancellationRequested();
            var old = filters[band];
            var oldCoeff = old.Coefficients();
            var residual = new double[Frequencies.Length];
            for (int i = 0; i < Frequencies.Length; i++) residual[i] = smooth[i] - response[i] + oldCoeff.AtCos(CosW[i], Cos2W[i]);
            double bestLoss = Loss(residual, old); var best = old;
            foreach (double df in new[] { -step, 0, step })
            foreach (double dq in new[] { -step, 0, step })
            foreach (double dg in new[] { -step * 8, 0, step * 8 })
            {
                var candidate = new PeakEqFilter(Math.Clamp(old.Frequency * Math.Exp(df), 20, 7500), Math.Clamp(old.Q * Math.Exp(dq), 0.5, 8), Math.Clamp(old.Gain + dg, -12, 12));
                double loss = Loss(residual, candidate);
                if (loss < bestLoss) { bestLoss = loss; best = candidate; }
            }
            filters[band] = best;
            var bestCoeff = best.Coefficients();
            for (int i = 0; i < response.Length; i++) response[i] += bestCoeff.AtCos(CosW[i], Cos2W[i]) - oldCoeff.AtCos(CosW[i], Cos2W[i]);
        }
        var rounded = filters.Where(f => Math.Abs(f.Gain) >= 0.05).Select(f => new PeakEqFilter(Math.Round(f.Frequency, 2), Math.Round(f.Q, 3), Math.Round(f.Gain, 2))).OrderBy(f => f.Frequency).ToArray();
        var roundedCoeffs = rounded.Select(f => f.Coefficients()).ToArray();
        double maximum = Enumerable.Range(0, 1200).Select(i =>
        {
            double angle = 2 * Math.PI * (20 * Math.Pow(23900.0 / 20, i / 1199.0)) / 48000;
            double cw = Math.Cos(angle), c2w = Math.Cos(2 * angle);
            double total = 0;
            for (int j = 0; j < roundedCoeffs.Length; j++) total += roundedCoeffs[j].AtCos(cw, c2w);
            return total;
        }).DefaultIfEmpty(0).Max();
        double preamp = rounded.Length == 0 ? 0 : -Math.Ceiling((Math.Max(0, maximum) + 1) * 100) / 100;
        double afterSum = 0;
        for (int i = 0; i < Frequencies.Length; i++)
        {
            double total = 0;
            for (int j = 0; j < roundedCoeffs.Length; j++) total += roundedCoeffs[j].AtCos(CosW[i], Cos2W[i]);
            double diff = smooth[i] - total;
            afterSum += diff * diff;
        }
        double after = Math.Sqrt(afterSum / Frequencies.Length);
        if (!double.IsFinite(preamp) || !double.IsFinite(after)) throw new InvalidDataException("EQ 计算失败，未生成可用参数。");
        return new(rounded, preamp, before, after);
    }
}
