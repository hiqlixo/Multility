using Multility.Core.Conversion;

namespace Multility.Core;

/// <summary>Uma fatia da roda: o formato de saída, com o nome curto e um complemento (ex.: "MP4" + "HEVC").</summary>
public sealed record WheelOption(string FormatId, string Label, string? Detail);

/// <summary>
/// Conteúdo da roda aberta ao arrastar arquivos: os formatos mais usados que servem para todos os tipos arrastados.
/// A lista completa continua no Conversor, aberto pela fatia "Mais opções".
/// </summary>
/// <param name="Title">O que está sendo arrastado: o nome do arquivo ou "3 imagens".</param>
/// <param name="Files">Arquivos convertíveis (pastas já abertas).</param>
/// <param name="Options">Fatias, em ordem; vazio = nenhum formato em comum ou nada convertível.</param>
public sealed record WheelMenu(string Title, IReadOnlyList<string> Files, IReadOnlyList<WheelOption> Options)
{
    /// <summary>Com "Mais opções" a roda fica com 8 fatias, o limite para acertar sem mirar.</summary>
    public const int MaxOptions = 7;

    /// <summary>Ordem das fatias por tipo; o que faltar na lista só aparece no Conversor.</summary>
    private static readonly Dictionary<SourceKind, string[]> Preferred = new()
    {
        [SourceKind.Image] = ["jpg", "png", "webp", "pdf", "avif", "tiff", "ico", "gif", "bmp"],
        [SourceKind.Video] = ["mp4", "mp4-hevc", "mov", "webm", "gif-anim", "mp3", "wav", "m4a", "flac"],
        [SourceKind.Audio] = ["mp3", "m4a", "wav", "flac", "ogg", "m4r", "mp4-cover", "opus"],
        [SourceKind.Pdf] = ["jpg", "png", "pdf-txt", "pdf-pdfa", "pdf-gray"],
    };

    public static WheelMenu For(IEnumerable<string> paths)
    {
        var raw = paths.ToList();
        var files = InputFiles.Expand(raw, AutoConvert.IsSupported).Files;
        var supported = files.Where(AutoConvert.IsSupported).ToList();
        return new WheelMenu(Describe(supported.Count > 0 ? supported : files), supported, OptionsFor(supported));
    }

    private static IReadOnlyList<WheelOption> OptionsFor(IReadOnlyList<string> files)
    {
        var kinds = AutoConvert.Summarize(files).Select(s => s.Kind).ToList();
        if (kinds.Count == 0) return [];

        var targets = kinds.Select(AutoConvert.TargetsFor).ToList();
        var common = targets[0].Where(f => targets.All(t => t.Any(o => o.Id == f.Id)));
        if (Preferred.TryGetValue(kinds[0], out var order))
        {
            common = common.Where(f => order.Contains(f.Id)).OrderBy(f => Array.IndexOf(order, f.Id));
        }
        // Imagem e áudio: não oferece o formato que todos já têm. Vídeo fica, porque MP4 → MP4 (H.264) troca o codec.
        if (kinds.All(k => k is SourceKind.Image or SourceKind.Audio))
        {
            common = common.Where(f => !files.All(p => AutoConvert.SameFormat(Path.GetExtension(p).ToLowerInvariant(), f)));
        }
        if (TextTargets.PdfUnavailableReason is not null) common = common.Where(f => f.Id != TextTargets.MarkupPdf.Id);
        if (!files.Where(p => AutoConvert.Detect(p) == SourceKind.Markup).All(TextTargets.IsMarkdown)) common = common.Where(f => f.Id != TextTargets.MarkupHtml.Id);
        return common.Take(MaxOptions).Select(ToOption).ToList();
    }

    private static WheelOption ToOption(OutputFormat format)
    {
        switch (format.Id)
        {
            case "gif-anim": return new(format.Id, "GIF", "animado");
            case "m4r": return new(format.Id, "M4R", "toque iPhone");
            case "mp4-cover": return new(format.Id, "MP4", "com capa");
            case "pdf-txt": return new(format.Id, "TXT", "texto");
            case "pdf-gray": return new(format.Id, "PDF", "tons de cinza");
        }
        // "MP4 (HEVC)" → "MP4" + "HEVC": o nome inteiro não cabe na fatia.
        var open = format.Label.IndexOf(" (", StringComparison.Ordinal);
        return open < 0 ? new(format.Id, format.Label, null)
            : new(format.Id, format.Label[..open], format.Label[(open + 2)..].TrimEnd(')'));
    }

    private static string Describe(IReadOnlyList<string> files)
    {
        if (files.Count == 0) return "Nenhum arquivo";
        if (files.Count == 1) return Path.GetFileName(files[0]);
        var kinds = files.Select(FileKinds.Detect).Distinct().ToList();
        return $"{files.Count} {(kinds.Count == 1 ? FileKinds.Describe(kinds[0], files.Count) : "arquivos")}";
    }
}

/// <summary>Geometria da roda: a primeira fatia fica centrada no topo e as outras seguem no sentido horário.</summary>
public static class WheelGeometry
{
    /// <param name="dx">Distância do centro, para a direita.</param>
    /// <param name="dy">Distância do centro, para baixo.</param>
    /// <returns>Índice da fatia, ou -1 no miolo (cancelar) e fora da roda.</returns>
    public static int SliceAt(double dx, double dy, int count, double innerRadius, double outerRadius)
    {
        var distance = Math.Sqrt(dx * dx + dy * dy);
        if (count <= 0 || distance < innerRadius || distance > outerRadius) return -1;
        var step = 360.0 / count;
        var angle = Math.Atan2(dx, -dy) * 180 / Math.PI; // 0° no topo, crescendo no sentido horário
        return (int)(((angle + step / 2 + 360) % 360) / step) % count;
    }
}
