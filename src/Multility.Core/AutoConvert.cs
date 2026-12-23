using Multility.Core.Conversion;
using Multility.Core.Pdf;

namespace Multility.Core;

/// <summary>Tipo de arquivo para a aba Conversor: decide o bloco em que o arquivo aparece e os formatos oferecidos.</summary>
public enum SourceKind
{
    Unsupported,
    Image,
    Audio,
    Video,
    Pdf,
    Subtitle,
    Text,
    Data,
    Markup,
}

/// <summary>Grupo de formatos dentro do bloco de um tipo (ex.: no vídeo, "Vídeo" e "Só o áudio").</summary>
/// <param name="Label">Título do grupo.</param>
/// <param name="Hint">Explicação curta abaixo do título (pode ser nula).</param>
public sealed record TargetGroup(string Label, string? Hint, IReadOnlyList<OutputFormat> Formats);

/// <summary>
/// Regras da aba Conversor: reconhece o tipo de cada arquivo (imagem, áudio, vídeo ou PDF), diz quais formatos
/// de saída servem para cada tipo, escolhe um padrão sensato e converte cada arquivo com o motor certo.
/// </summary>
public static class AutoConvert
{
    /// <summary>Ordem dos blocos na tela.</summary>
    public static readonly IReadOnlyList<SourceKind> Order = [SourceKind.Image, SourceKind.Video, SourceKind.Audio, SourceKind.Pdf,
        SourceKind.Subtitle, SourceKind.Markup, SourceKind.Data, SourceKind.Text];

    /// <summary>Motor de HTML → PDF (Markdown/HTML → PDF). O App registra o WebView2 ao iniciar; null = PDF indisponível.</summary>
    public static IHtmlToPdf? HtmlToPdf { get; set; }

    /// <summary>Resolução das imagens geradas a partir de PDF (a mesma do padrão de "PDF → imagens").</summary>
    public const int PdfDpi = 150;

    /// <summary>Mensagem dos arquivos que o Conversor não sabe converter.</summary>
    public const string UnsupportedText = "Formato não suportado";

    public static SourceKind Detect(string path)
    {
        switch (Formats.KindOf(path))
        {
            case MediaKind.Image: return SourceKind.Image;
            case MediaKind.Audio: return SourceKind.Audio;
            case MediaKind.Video: return SourceKind.Video;
        }
        if (SubtitleTargets.IsInput(path)) return SourceKind.Subtitle;
        if (TextTargets.Detect(path) is { } textKind) return textKind; // .txt, .csv/.tsv/.json, .md/.html
        return Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? SourceKind.Pdf : SourceKind.Unsupported;
    }

    /// <summary>Todas as extensões que o Conversor aceita, com ponto e em minúsculas (usadas no menu do Explorer).</summary>
    public static IReadOnlyList<string> InputExtensions { get; } =
        [.. Formats.InputExtensions, .. SubtitleTargets.InputExtensions, .. TextTargets.InputExtensions, ".pdf"];

    public static bool IsSupported(string path) => Detect(path) != SourceKind.Unsupported;

    public static IReadOnlyList<TargetGroup> GroupsFor(SourceKind kind) => kind switch
    {
        SourceKind.Image => [new("Formato", null, Formats.ForCategory(MediaKind.Image))],
        SourceKind.Audio =>
        [
            new("Formato", null, Formats.ForCategory(MediaKind.Audio)),
            new("Vídeo", "Para postar: a capa do áudio (ou um fundo com o nome) como imagem", [Media.AudioCoverVideo.Format]),
        ],
        SourceKind.Video =>
        [
            new("Vídeo", null, Formats.ForCategory(MediaKind.Video)),
            new("Só o áudio", "Extrai o som do vídeo", Formats.ForCategory(MediaKind.Audio)),
            new("Legendas", "Extrai as legendas de texto embutidas (MKV/MP4), uma .srt por trilha", [SubtitleTargets.FromVideo]),
        ],
        SourceKind.Pdf => PdfGroups(PdfConverter.IsAvailable),
        SourceKind.Subtitle => [new("Formato", null, SubtitleTargets.All)],
        SourceKind.Text or SourceKind.Data or SourceKind.Markup => TextTargets.GroupsFor(kind),
        _ => [],
    };

    /// <summary>PDF: imagens por página e, com o Ghostscript, o grupo "Documento" (texto, PDF/A, tons de cinza).</summary>
    internal static IReadOnlyList<TargetGroup> PdfGroups(bool hasGhostscript)
    {
        TargetGroup images = new("Imagens", "Uma imagem por página", [Formats.ById("png"), Formats.ById("jpg")]);
        return hasGhostscript
            ? [images, new("Documento", "Texto (TXT), PDF/A para arquivamento ou PDF em tons de cinza", PdfTargets.All)]
            : [images];
    }

    public static IReadOnlyList<OutputFormat> TargetsFor(SourceKind kind) => GroupsFor(kind).SelectMany(g => g.Formats).ToList();

    public static bool CanConvert(SourceKind kind, OutputFormat format) => TargetsFor(kind).Any(f => f.Id == format.Id);

    /// <summary>Título do bloco: "Imagens · 3 arquivos", "Vídeo · 1 arquivo".</summary>
    public static string Title(SourceKind kind, int count)
    {
        var one = count == 1;
        var name = kind switch
        {
            SourceKind.Image => one ? "Imagem" : "Imagens",
            SourceKind.Audio => one ? "Áudio" : "Áudios",
            SourceKind.Video => one ? "Vídeo" : "Vídeos",
            SourceKind.Pdf => one ? "PDF" : "PDFs",
            SourceKind.Subtitle => one ? "Legenda" : "Legendas",
            SourceKind.Text => one ? "Texto" : "Textos",
            SourceKind.Data => "CSV/JSON",
            SourceKind.Markup => "Markdown/HTML",
            _ => one ? "Outro" : "Outros",
        };
        return $"{name} · {count} {(one ? "arquivo" : "arquivos")}";
    }

    /// <summary>
    /// Formato pré-selecionado de um tipo. A última escolha do usuário (<paramref name="rememberedId"/>) vale primeiro;
    /// senão: imagem → JPG se houver HEIC/HEIF ou foto RAW, senão PNG; áudio → MP3; vídeo → MP4 (H.264); PDF → PNG.
    /// Imagem e áudio não sugerem o formato que todos os arquivos já têm (PNG → PNG, MP3 → MP3).
    /// </summary>
    public static OutputFormat DefaultFor(SourceKind kind, IEnumerable<string> inputs, string? rememberedId = null)
    {
        var targets = TargetsFor(kind);
        if (targets.Count == 0) throw new ArgumentException("Tipo sem formatos de saída.", nameof(kind));
        if (rememberedId is not null && targets.FirstOrDefault(f => f.Id.Equals(rememberedId, StringComparison.OrdinalIgnoreCase)) is { } remembered)
        {
            return remembered;
        }
        if (kind is SourceKind.Text or SourceKind.Data or SourceKind.Markup) return TextTargets.DefaultFor(kind, inputs.ToList());

        var exts = inputs.Select(p => Path.GetExtension(p).ToLowerInvariant()).ToList();
        if (kind == SourceKind.Subtitle) return SubtitleTargets.DefaultFor(exts);
        string[] preference = kind switch
        {
            SourceKind.Image => exts.Any(e => e is ".heic" or ".heif" || Formats.IsCameraRaw(e)) ? ["jpg", "png"] : ["png", "jpg"],
            SourceKind.Audio => ["mp3", "m4a"],
            SourceKind.Video => ["mp4"],
            _ => ["png", "jpg"],
        };
        foreach (var id in preference)
        {
            var format = targets.First(f => f.Id == id);
            if (kind is SourceKind.Image or SourceKind.Audio && exts.Count > 0 && exts.All(e => SameFormat(e, format))) continue;
            return format;
        }
        return targets.First(f => f.Id == preference[0]);
    }

    internal static bool SameFormat(string ext, OutputFormat format) =>
        ext == format.Extension
        || (format.Id == "jpg" && ext is ".jpeg" or ".jfif")
        || (format.Id == "tiff" && ext == ".tif");

    /// <summary>
    /// O arquivo já está no formato pedido (JPG → JPG): a conversão direta não tem o que fazer. Só vale para saídas em que
    /// a extensão diz tudo; MP4 → MP4 (HEVC), PDF → PDF/A, TXT → UTF-8 etc. mudam o conteúdo sem mudar a extensão.
    /// </summary>
    public static bool IsAlreadyIn(string path, string formatId)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return formatId.ToLowerInvariant() switch
        {
            "png" or "webp" or "avif" or "bmp" or "gif" or "ico" or "jxl" or "jp2" or "tga" or "qoi"
                or "mp3" or "m4a" or "wav" or "flac" or "ogg" or "opus" or "m4r" or "wma"
                or "mp4" or "webm" or "mov" or "mkv" or "avi" => ext == "." + formatId.ToLowerInvariant(),
            "jpg" => ext is ".jpg" or ".jpeg" or ".jfif",
            "tiff" => ext is ".tif" or ".tiff",
            "aiff" => ext is ".aif" or ".aiff",
            "sub-srt" => ext == ".srt",
            "sub-vtt" => ext == ".vtt",
            "sub-ass" => ext == ".ass",
            "data-json" => ext == ".json",
            "data-csv" => ext == ".csv",
            _ => false,
        };
    }

    /// <summary>Quantos arquivos de cada tipo há na fila, na ordem dos blocos (os não suportados ficam de fora).</summary>
    public static IReadOnlyList<(SourceKind Kind, int Count)> Summarize(IEnumerable<string> paths)
    {
        var counts = paths.GroupBy(Detect).ToDictionary(g => g.Key, g => g.Count());
        return Order.Where(counts.ContainsKey).Select(k => (k, counts[k])).ToList();
    }

    /// <summary>
    /// Converte um arquivo para o formato escolhido no bloco do seu tipo. Imagem, áudio e vídeo geram um arquivo
    /// (<see cref="ConversionService"/>); PDF gera uma imagem por página (<c>laudo_p1.png</c>, <c>laudo_p2.png</c>…),
    /// ao lado do original e sem sobrescrever, como a ferramenta "PDF → imagens".
    /// </summary>
    public static async Task<IReadOnlyList<string>> ConvertAsync(string input, OutputFormat format, ConversionOptions options,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var kind = Detect(input);
        if (kind == SourceKind.Unsupported) throw new ConversionException(UnsupportedText + ".");
        if (!CanConvert(kind, format))
        {
            throw new ConversionException($"{format.Label} não se aplica a {Describe(kind)}.");
        }
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado.");

        if (kind is SourceKind.Text or SourceKind.Data or SourceKind.Markup)
        {
            var text = kind switch
            {
                SourceKind.Text => await TextEncodingConverter.ConvertAsync(input, format, options, progress, ct).ConfigureAwait(false),
                SourceKind.Data => await DataConverter.ConvertAsync(input, format, options, progress, ct).ConfigureAwait(false),
                _ => await MarkupConverter.ConvertAsync(input, format, options, progress, ct).ConfigureAwait(false),
            };
            if (text.Note is { } note) options.Note?.Invoke(note);
            return text.Outputs;
        }

        if (kind == SourceKind.Pdf)
        {
            if (options.OutputDirectory is { } dir) Directory.CreateDirectory(dir);
            if (PdfTargets.Contains(format))
            {
                return [await PdfConverter.ConvertAsync(input, format, options.OutputDirectory, progress, ct).ConfigureAwait(false)];
            }
            var settings = new PdfToolSettings
            {
                RasterFormat = format.Id == "jpg" ? RasterFormat.Jpeg : RasterFormat.Png,
                Dpi = PdfDpi,
                OutputDirectory = options.OutputDirectory,
            };
            return await PdfToolRunner.RunPerFileAsync("pdf-to-images", input, settings, progress, ct).ConfigureAwait(false);
        }

        // Legendas: entre SRT/VTT/ASS, ou extraídas de um vídeo.
        if (kind == SourceKind.Subtitle || format.Id == SubtitleTargets.FromVideo.Id)
        {
            return await SubtitleConverter.ConvertAsync(input, format, options, progress, ct).ConfigureAwait(false);
        }

        var result = await ConversionService.ConvertAsync(input, format, options, progress, ct).ConfigureAwait(false);
        return [result.OutputPath];
    }

    private static string Describe(SourceKind kind) => kind switch
    {
        SourceKind.Image => "imagens",
        SourceKind.Audio => "áudios",
        SourceKind.Video => "vídeos",
        SourceKind.Pdf => "PDFs",
        SourceKind.Subtitle => "legendas",
        SourceKind.Text => "textos",
        SourceKind.Data => "arquivos CSV/JSON",
        SourceKind.Markup => "Markdown/HTML",
        _ => "este tipo de arquivo",
    };

    /// <summary>
    /// Lê a escolha de formatos do modo diagnóstico (<c>--mode=</c>): "webp" (vale para todo tipo que aceita WebP)
    /// ou por tipo, "image:webp,video:mp3,pdf:png". Ids e tipos desconhecidos são ignorados.
    /// </summary>
    public static IReadOnlyDictionary<SourceKind, OutputFormat> ParseChoices(string? text)
    {
        var result = new Dictionary<SourceKind, OutputFormat>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        foreach (var part in text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = part.IndexOf(':');
            var id = colon < 0 ? part : part[(colon + 1)..].Trim();
            var format = FindFormat(id);
            if (format is null) continue;

            if (colon < 0)
            {
                foreach (var kind in Order.Where(k => CanConvert(k, format))) result[kind] = format;
            }
            else if (ParseKind(part[..colon].Trim()) is { } kind && CanConvert(kind, format))
            {
                result[kind] = format;
            }
        }
        return result;
    }

    /// <summary>Formato pelo id, entre os de <see cref="Formats.All"/> e as saídas próprias de cada tipo (ex.: PDF → TXT).</summary>
    public static OutputFormat? FindFormat(string id) =>
        Formats.All.Concat(Order.SelectMany(TargetsFor)).FirstOrDefault(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private static SourceKind? ParseKind(string text) => Tools.ToolCatalog.Normalize(text) switch
    {
        "image" or "imagem" or "img" => SourceKind.Image,
        "audio" => SourceKind.Audio,
        "video" => SourceKind.Video,
        "pdf" => SourceKind.Pdf,
        "subtitle" or "legenda" or "sub" => SourceKind.Subtitle,
        "text" or "texto" or "txt" => SourceKind.Text,
        "data" or "dados" or "csv" or "json" => SourceKind.Data,
        "markup" or "markdown" or "md" or "html" => SourceKind.Markup,
        _ => null,
    };
}
