using ImageMagick;

namespace HConverter.Core;

/// <summary>Conversão de imagens com Magick.NET (ImageMagick embutido, 100% local).</summary>
public static class ImageConverter
{
    public static Task ConvertAsync(string input, string output, OutputFormat format, ConversionOptions options,
        CancellationToken ct = default) =>
        Task.Run(() => Convert(input, output, format, options, ct), ct);

    public static void Convert(string input, string output, OutputFormat format, ConversionOptions options,
        CancellationToken ct = default)
    {
        var target = MagickFormatFor(format);
        var quality = (uint)options.ClampedQuality;
        var keepFrames = target is MagickFormat.Gif or MagickFormat.WebP
                         && Formats.KindOf(input) == MediaKind.Image
                         && Path.GetExtension(input).Equals(".gif", StringComparison.OrdinalIgnoreCase);

        try
        {
            if (keepFrames)
            {
                using var frames = new MagickImageCollection(input);
                frames.Coalesce();
                foreach (var frame in frames)
                {
                    ct.ThrowIfCancellationRequested();
                    if (options.StripMetadata) frame.Strip();
                    frame.Quality = quality;
                }
                if (target == MagickFormat.Gif) frames.Optimize();
                frames.Write(output, target);
                return;
            }

            using var image = new MagickImage(input);
            ct.ThrowIfCancellationRequested();
            image.AutoOrient();
            if (options.StripMetadata) image.Strip();

            if (target is MagickFormat.Jpeg or MagickFormat.Bmp && image.HasAlpha)
            {
                image.BackgroundColor = MagickColors.White;
                image.Alpha(AlphaAction.Remove);
            }

            if (target == MagickFormat.Ico && (image.Width > 256 || image.Height > 256))
            {
                image.Resize(new MagickGeometry(256, 256) { IgnoreAspectRatio = false });
            }

            image.Quality = quality;
            ct.ThrowIfCancellationRequested();
            image.Write(output, target);
        }
        catch (MagickException ex)
        {
            TryDelete(output);
            throw new ConversionException($"Falha ao converter a imagem: {ex.Message}", ex);
        }
        catch (OperationCanceledException)
        {
            TryDelete(output);
            throw;
        }
    }

    internal static MagickFormat MagickFormatFor(OutputFormat format) => format.Id switch
    {
        "png" => MagickFormat.Png,
        "jpg" => MagickFormat.Jpeg,
        "webp" => MagickFormat.WebP,
        "avif" => MagickFormat.Avif,
        "tiff" => MagickFormat.Tiff,
        "bmp" => MagickFormat.Bmp,
        "gif" => MagickFormat.Gif,
        "ico" => MagickFormat.Ico,
        "pdf" => MagickFormat.Pdf,
        _ => throw new ConversionException($"{format.Label} não é um formato de imagem."),
    };

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* melhor esforço */ }
    }
}
