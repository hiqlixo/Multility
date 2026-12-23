using Multility.Core.Conversion;

namespace Multility.Core;

/// <summary>Uma fatia da roda.</summary>
/// <param name="FormatId">Formato de saída.</param>
/// <param name="Label">Nome curto.</param>
/// <param name="Detail">Complemento que diferencia fatias de mesmo nome (ex.: "MP4" + "HEVC").</param>
/// <param name="Hint">Para que serve, em poucas palavras; aparece no centro quando a fatia está marcada.</param>
public sealed record WheelOption(string FormatId, string Label, string? Detail, string Hint);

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
        return common.Take(MaxOptions).Select(f => ToOption(f, kinds.Count == 1 ? kinds[0] : null)).ToList();
    }

    private static WheelOption ToOption(OutputFormat format, SourceKind? kind)
    {
        var hint = HintFor(format, kind);
        switch (format.Id)
        {
            case "gif-anim": return new(format.Id, "GIF", null, hint);
            case "m4r": return new(format.Id, "M4R", null, hint);
            case "mp4-cover": return new(format.Id, "MP4", null, hint);
            case "pdf-txt": return new(format.Id, "TXT", null, hint);
            case "pdf-gray": return new(format.Id, "PDF", "cinza", hint);
        }
        // "MP4 (HEVC)" → "MP4" + "HEVC": o nome inteiro não cabe na fatia.
        var open = format.Label.IndexOf(" (", StringComparison.Ordinal);
        return open < 0 ? new(format.Id, format.Label, null, hint)
            : new(format.Id, format.Label[..open], format.Label[(open + 2)..].TrimEnd(')'), hint);
    }

    /// <param name="kind">Tipo dos arquivos; null quando há tipos misturados.</param>
    private static string HintFor(OutputFormat format, SourceKind? kind)
    {
        if (kind == SourceKind.Video && format.Kind == MediaKind.Audio) return "Só o áudio";
        if (kind == SourceKind.Pdf && format.Kind == MediaKind.Image) return "Uma imagem por página";
        return format.Id switch
        {
            "jpg" or "mp3" or "mp4" => "Abre em qualquer lugar",
            "png" => "Sem perda de qualidade",
            "webp" or "webm" => "Leve, para a web",
            "avif" => "Bem leve, mais recente",
            "pdf" => "Vira documento",
            "tiff" => "Para impressão",
            "ico" => "Ícone do Windows",
            "gif" => "Até 256 cores",
            "bmp" or "wav" => "Sem compressão",
            "mp4-hevc" => "Arquivo menor",
            "mov" => "Para Apple e edição",
            "gif-anim" => "Animação sem som",
            "m4a" => "Bom para iPhone",
            "flac" => "Menor e sem perda",
            "ogg" => "Formato aberto",
            "opus" => "Leve, bom para voz",
            "m4r" => "Toque de iPhone",
            "mp4-cover" => "Vídeo com a capa",
            "pdf-txt" => "Só o texto",
            "pdf-pdfa" => "Para arquivar",
            "pdf-gray" => "Tons de cinza",
            "sub-srt" => "O mais compatível",
            "sub-vtt" => "Para a web",
            "sub-ass" => "Aceita estilos",
            "txt-utf8" => "Codificação atual",
            "txt-ansi" => "Programas antigos",
            "data-json" => "Para sistemas",
            "data-csv" => "Abre no Excel",
            "markup-pdf" => "Pronto para imprimir",
            "markup-html" => "Página da web",
            _ => "Converter",
        };
    }

    /// <summary>Encurta pelo meio, para o fim do nome e a extensão continuarem visíveis.</summary>
    public static string ShortName(string name, int max)
    {
        if (name.Length <= max) return name;
        var tail = Math.Min(Path.GetExtension(name).Length + 3, max / 2);
        return string.Concat(name.AsSpan(0, max - tail - 1).TrimEnd(), "…", name.AsSpan(name.Length - tail));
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
