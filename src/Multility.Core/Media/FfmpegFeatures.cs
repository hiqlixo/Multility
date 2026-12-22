using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Multility.Core.Media;

/// <summary>
/// O que o FFmpeg instalado sabe fazer (codificadores e filtros), para escolher o melhor disponível e explicar em
/// português quando falta algo. O build BtbN GPL do pacote tem tudo; um FFmpeg de outra origem (PATH) pode não ter.
/// Consulta uma vez por executável e guarda o resultado.
/// </summary>
public static partial class FfmpegFeatures
{
    private static readonly ConcurrentDictionary<string, Lazy<Task<Features>>> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Codificadores de AV1 em ordem de preferência: SVT-AV1 é bem mais rápido que o libaom com qualidade parecida.</summary>
    public static readonly IReadOnlyList<string> Av1Encoders = ["libsvtav1", "libaom-av1"];

    public sealed record Features(IReadOnlySet<string> Encoders, IReadOnlySet<string> Filters);

    public static async Task<bool> HasEncoderAsync(string name, CancellationToken ct = default) =>
        (await GetAsync(ct).ConfigureAwait(false)).Encoders.Contains(name);

    public static async Task<bool> HasFilterAsync(string name, CancellationToken ct = default) =>
        (await GetAsync(ct).ConfigureAwait(false)).Filters.Contains(name);

    /// <summary>O primeiro codificador AV1 disponível, ou nulo.</summary>
    public static async Task<string?> Av1EncoderAsync(CancellationToken ct = default)
    {
        var features = await GetAsync(ct).ConfigureAwait(false);
        return Av1Encoders.FirstOrDefault(features.Encoders.Contains);
    }

    public static Task<Features> GetAsync(CancellationToken ct = default)
    {
        var ffmpeg = FfmpegRunner.Locate();
        var lazy = Cache.GetOrAdd(ffmpeg, exe => new Lazy<Task<Features>>(() => LoadAsync(exe)));
        var task = lazy.Value;
        // Uma falha (ex.: FFmpeg corrompido) não fica guardada para sempre.
        if (task.IsFaulted || task.IsCanceled) Cache.TryRemove(ffmpeg, out _);
        return task.WaitAsync(ct);
    }

    private static async Task<Features> LoadAsync(string exe)
    {
        // A lista sai no stdout e passa do limite que o ExternalTool guarda: lê linha a linha.
        var encoders = new List<string>();
        await External.ExternalTool.RunAsync(exe, ["-hide_banner", "-encoders"],
            options: new External.ExternalTool.RunOptions { OnLine = l => { lock (encoders) encoders.Add(l); } }).ConfigureAwait(false);
        var filters = new List<string>();
        await External.ExternalTool.RunAsync(exe, ["-hide_banner", "-filters"],
            options: new External.ExternalTool.RunOptions { OnLine = l => { lock (filters) filters.Add(l); } }).ConfigureAwait(false);
        lock (encoders) lock (filters) return new Features(ParseEncoders(encoders), ParseFilters(filters));
    }

    /// <summary>Linhas de <c>ffmpeg -encoders</c>: " V....D libsvtav1   SVT-AV1 ...".</summary>
    public static IReadOnlySet<string> ParseEncoders(IEnumerable<string> lines) =>
        lines.Select(l => EncoderLine().Match(l)).Where(m => m.Success).Select(m => m.Groups[1].Value)
            .Where(n => n != "=").ToHashSet(StringComparer.Ordinal);

    /// <summary>Linhas de <c>ffmpeg -filters</c>: " T.C drawtext   V->V   Draw text ...".</summary>
    public static IReadOnlySet<string> ParseFilters(IEnumerable<string> lines) =>
        lines.Select(l => FilterLine().Match(l)).Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"^\s*[VAS][.FSXBD]{5}\s+(\S+)\s")]
    private static partial Regex EncoderLine();

    [GeneratedRegex(@"^\s*[.T][.S][.C]\s+(\S+)\s+\S*->\S*\s")]
    private static partial Regex FilterLine();
}
