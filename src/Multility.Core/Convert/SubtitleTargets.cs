namespace Multility.Core;

/// <summary>
/// Legendas na aba Conversor: entradas aceitas (SRT, WebVTT, ASS/SSA) e saídas. Não são imagem/áudio/vídeo, por isso
/// ficam fora de <see cref="Formats.All"/> (Kind = Unknown). A conversão é feita por <see cref="SubtitleConverter"/>.
/// </summary>
public static class SubtitleTargets
{
    public static readonly OutputFormat Srt = new("sub-srt", "SRT", ".srt", MediaKind.Unknown, []);
    public static readonly OutputFormat Vtt = new("sub-vtt", "VTT (WebVTT)", ".vtt", MediaKind.Unknown, []);
    public static readonly OutputFormat Ass = new("sub-ass", "ASS", ".ass", MediaKind.Unknown, []);

    /// <summary>No bloco de vídeo: extrai as legendas de texto embutidas (MKV/MP4), uma .srt por trilha.</summary>
    public static readonly OutputFormat FromVideo = new("video-srt", "SRT", ".srt", MediaKind.Unknown, []);

    /// <summary>Saídas do bloco de legendas, na ordem da tela.</summary>
    public static readonly IReadOnlyList<OutputFormat> All = [Srt, Vtt, Ass];

    private static readonly IReadOnlyList<OutputFormat> Every = [Srt, Vtt, Ass, FromVideo];

    private static readonly HashSet<string> Inputs = new(StringComparer.OrdinalIgnoreCase) { ".srt", ".vtt", ".ass", ".ssa" };

    /// <summary>Extensões de legenda aceitas, com ponto.</summary>
    public static IEnumerable<string> InputExtensions => Inputs;

    public static bool IsInput(string path) => Inputs.Contains(Path.GetExtension(path));

    public static OutputFormat? ById(string id) => Every.FirstOrDefault(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>O formato que o arquivo já tem (SSA conta como outro formato: SSA → ASS é uma conversão de verdade).</summary>
    public static OutputFormat? FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".srt" => Srt,
        ".vtt" => Vtt,
        ".ass" => Ass,
        _ => null,
    };

    /// <summary>Padrão: SRT (o que todo player e editor abre); se todas as entradas já forem SRT, VTT (para web e HTML5).</summary>
    public static OutputFormat DefaultFor(IEnumerable<string> extensions)
    {
        var exts = extensions.Select(e => e.ToLowerInvariant()).ToList();
        return exts.Count > 0 && exts.All(e => e == ".srt") ? Vtt : Srt;
    }
}
