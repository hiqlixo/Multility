using ImageMagick;
using Multility.Core.Images;

namespace Multility.Core;

/// <summary>Conversão de imagens com Magick.NET (ImageMagick embutido, 100% local).</summary>
public static class ImageConverter
{
    public static Task ConvertAsync(string input, string output, OutputFormat format, ConversionOptions options,
        CancellationToken ct = default) =>
        Task.Run(() => Convert(input, output, format, options, ct), ct);

    /// <summary>
    /// Converte <paramref name="input"/> e grava em <paramref name="output"/> (que pode já existir como reserva vazia:
    /// é substituído no fim, de uma vez). GIF/WebP animado continua animado quando a saída é GIF ou WebP.
    /// </summary>
    public static void Convert(string input, string output, OutputFormat format, ConversionOptions options,
        CancellationToken ct = default)
    {
        var target = MagickFormatFor(format);
        var quality = (uint)options.ClampedQuality;
        var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, "." + Guid.NewGuid().ToString("N") + ".tmp");

        try
        {
            if (target is MagickFormat.Gif or MagickFormat.WebP && ImageLimits.IsAnimated(input))
            {
                using var frames = ImageOps.LoadFrames(input);
                foreach (var frame in frames)
                {
                    ct.ThrowIfCancellationRequested();
                    if (options.StripMetadata) ImageLimits.StripKeepingColor(frame);
                    frame.ResetPage();
                    frame.Quality = quality;
                }
                if (target == MagickFormat.Gif) frames.Optimize();
                frames.Write(temp, target);
            }
            else
            {
                using var image = ImageOps.Load(input); // orientação EXIF aplicada, CMYK em RGB, limite de tamanho
                ct.ThrowIfCancellationRequested();
                if (options.StripMetadata) ImageLimits.StripKeepingColor(image);

                if (target is MagickFormat.Jpeg or MagickFormat.Bmp && image.HasAlpha)
                {
                    image.BackgroundColor = MagickColors.White;
                    image.Alpha(AlphaAction.Remove);
                }

                if (target == MagickFormat.Jpeg && Math.Max(image.Width, image.Height) > ImageLimits.MaxJpegSide)
                {
                    image.Resize(new MagickGeometry(ImageLimits.MaxJpegSide, ImageLimits.MaxJpegSide));
                }

                if (target == MagickFormat.Ico && (image.Width > 256 || image.Height > 256))
                {
                    image.Resize(new MagickGeometry(256, 256) { IgnoreAspectRatio = false });
                }

                image.Quality = quality;
                ct.ThrowIfCancellationRequested();
                image.Write(temp, target);
            }

            ct.ThrowIfCancellationRequested();
            File.Move(temp, output, overwrite: true);
        }
        catch (MagickException ex)
        {
            throw new ConversionException(ImageOps.WriteError(output, ex.Message), ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new ConversionException(ImageOps.WriteError(output, "permission denied"), ex);
        }
        finally
        {
            TryDelete(temp);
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
