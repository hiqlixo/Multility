namespace Multility.Core;

/// <summary>Tipo de mídia de um arquivo de entrada ou de um formato de saída.</summary>
public enum MediaKind
{
    Unknown,
    Image,
    Audio,
    Video,
}

/// <summary>Um formato de saída oferecido ao usuário.</summary>
/// <param name="Id">Identificador estável (usado em presets e argumentos).</param>
/// <param name="Label">Nome curto mostrado na interface.</param>
/// <param name="Extension">Extensão do arquivo gerado, com ponto.</param>
/// <param name="Kind">Categoria em que o formato aparece.</param>
/// <param name="Accepts">Tipos de entrada que este formato aceita.</param>
public sealed record OutputFormat(string Id, string Label, string Extension, MediaKind Kind, MediaKind[] Accepts)
{
    public bool CanConvert(MediaKind input) => Array.IndexOf(Accepts, input) >= 0;

    public override string ToString() => Label;
}

public static class Formats
{
    private static readonly HashSet<string> ImageInputs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jfif", ".png", ".webp", ".heic", ".heif", ".tif", ".tiff",
        ".avif", ".bmp", ".gif", ".ico", ".svg", ".jxl", ".psd",
        ".jp2", ".tga", ".qoi",
    };

    /// <summary>Fotos RAW de câmera (lidas pelo LibRaw embutido no Magick.NET; veja <c>Images.CameraRaw</c>).</summary>
    private static readonly HashSet<string> CameraRawInputs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".dng", ".cr2", ".cr3", ".nef", ".nrw", ".arw", ".raf", ".orf", ".rw2", ".pef", ".srw",
    };

    private static readonly HashSet<string> AudioInputs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".m4a", ".aac", ".wav", ".flac", ".ogg", ".oga", ".opus", ".aiff", ".aif", ".wma", ".amr",
        ".m4r", ".alac", ".caf", ".aifc", // toque de iPhone, Apple Lossless "solto" e Core Audio (gravações do Mac/iPhone)
    };

    private static readonly HashSet<string> VideoInputs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mov", ".mkv", ".webm", ".avi", ".wmv", ".m4v", ".mpg", ".mpeg", ".3gp", ".flv", ".ts",
    };

    private static readonly MediaKind[] ImageOnly = [MediaKind.Image];
    private static readonly MediaKind[] AudioOrVideo = [MediaKind.Audio, MediaKind.Video];
    private static readonly MediaKind[] VideoOnly = [MediaKind.Video];

    public static readonly IReadOnlyList<OutputFormat> All =
    [
        // Imagem
        new("png", "PNG", ".png", MediaKind.Image, ImageOnly),
        new("jpg", "JPG", ".jpg", MediaKind.Image, ImageOnly),
        new("webp", "WebP", ".webp", MediaKind.Image, ImageOnly),
        new("avif", "AVIF", ".avif", MediaKind.Image, ImageOnly),
        new("tiff", "TIFF", ".tiff", MediaKind.Image, ImageOnly),
        new("bmp", "BMP", ".bmp", MediaKind.Image, ImageOnly),
        new("gif", "GIF", ".gif", MediaKind.Image, ImageOnly),
        new("ico", "ICO", ".ico", MediaKind.Image, ImageOnly),
        new("pdf", "PDF", ".pdf", MediaKind.Image, ImageOnly),
        new("jxl", "JPEG XL", ".jxl", MediaKind.Image, ImageOnly),
        new("jp2", "JPEG 2000", ".jp2", MediaKind.Image, ImageOnly),
        new("tga", "TGA", ".tga", MediaKind.Image, ImageOnly),
        new("qoi", "QOI", ".qoi", MediaKind.Image, ImageOnly),

        // Áudio (também extrai o áudio de vídeos)
        new("mp3", "MP3", ".mp3", MediaKind.Audio, AudioOrVideo),
        new("m4a", "M4A (AAC)", ".m4a", MediaKind.Audio, AudioOrVideo),
        new("wav", "WAV", ".wav", MediaKind.Audio, AudioOrVideo),
        new("flac", "FLAC", ".flac", MediaKind.Audio, AudioOrVideo),
        new("ogg", "OGG", ".ogg", MediaKind.Audio, AudioOrVideo),
        new("opus", "Opus", ".opus", MediaKind.Audio, AudioOrVideo),
        new("aiff", "AIFF", ".aiff", MediaKind.Audio, AudioOrVideo),
        // Mesma extensão do M4A (AAC): se os dois saírem do mesmo arquivo, o segundo vira "nome (1).m4a" (ReserveOutput).
        new("alac", "ALAC (sem perda)", ".m4a", MediaKind.Audio, AudioOrVideo),
        new("m4r", "Toque de iPhone (M4R)", ".m4r", MediaKind.Audio, AudioOrVideo),
        new("wma", "WMA", ".wma", MediaKind.Audio, AudioOrVideo),

        // Vídeo
        new("mp4", "MP4 (H.264)", ".mp4", MediaKind.Video, VideoOnly),
        new("mp4-hevc", "MP4 (HEVC)", ".mp4", MediaKind.Video, VideoOnly),
        new("webm", "WebM", ".webm", MediaKind.Video, VideoOnly),
        new("mov", "MOV", ".mov", MediaKind.Video, VideoOnly),
        new("mkv", "MKV", ".mkv", MediaKind.Video, VideoOnly),
        new("gif-anim", "GIF animado", ".gif", MediaKind.Video, VideoOnly),
        new("avi", "AVI", ".avi", MediaKind.Video, VideoOnly),
        new("mp4-av1", "MP4 (AV1)", ".mp4", MediaKind.Video, VideoOnly),
    ];

    /// <summary>Extensões de imagem, áudio e vídeo aceitas como entrada, com ponto.</summary>
    public static IEnumerable<string> InputExtensions => ImageInputs.Concat(CameraRawInputs).Concat(AudioInputs).Concat(VideoInputs);

    /// <summary>Extensões de entrada de um tipo de mídia, com ponto.</summary>
    public static IEnumerable<string> InputExtensionsOf(MediaKind kind) => kind switch
    {
        MediaKind.Image => ImageInputs.Concat(CameraRawInputs),
        MediaKind.Audio => AudioInputs,
        MediaKind.Video => VideoInputs,
        _ => [],
    };

    public static MediaKind KindOf(string path)
    {
        var ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext)) return MediaKind.Unknown;
        if (ImageInputs.Contains(ext)) return MediaKind.Image;
        if (CameraRawInputs.Contains(ext)) return MediaKind.Image;
        if (AudioInputs.Contains(ext)) return MediaKind.Audio;
        if (VideoInputs.Contains(ext)) return MediaKind.Video;
        return MediaKind.Unknown;
    }

    /// <summary>Foto RAW de câmera (DNG, CR2, CR3, NEF, ARW, RAF, ORF, RW2...).</summary>
    public static bool IsCameraRaw(string path) => CameraRawInputs.Contains(Path.GetExtension(path));

    public static IReadOnlyList<OutputFormat> ForCategory(MediaKind kind) =>
        All.Where(f => f.Kind == kind).ToList();

    public static OutputFormat ById(string id) =>
        All.FirstOrDefault(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"Formato desconhecido: {id}", nameof(id));

    /// <summary>Rótulo curto da extensão para os "selos" da interface (ex.: HEIC).</summary>
    public static string Badge(string path)
    {
        var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        return ext.Length is > 0 and <= 5 ? ext : "?";
    }
}
