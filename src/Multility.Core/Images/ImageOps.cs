using ImageMagick;

namespace Multility.Core.Images;

public enum ResizeMode
{
    /// <summary>Lado maior com no máximo N pixels.</summary>
    MaxSide,
    /// <summary>Porcentagem do tamanho original.</summary>
    Percent,
    /// <summary>Largura exata; a altura acompanha a proporção.</summary>
    Width,
}

public enum CropAnchor
{
    Center,
    Top,
    Bottom,
}

public enum WatermarkPlace
{
    Center,
    BottomRight,
    Tile,
}

public enum CompressTarget
{
    /// <summary>Mantém o formato (PNG continua PNG, JPG continua JPG).</summary>
    Keep,
    Jpeg,
    WebP,
}

/// <summary>
/// Edições de imagem com Magick.NET. Todas corrigem a orientação EXIF antes de mexer nos pixels, convertem CMYK
/// para RGB e preservam a animação de GIF e WebP animados (todos os quadros recebem a mesma edição).
/// </summary>
public static class ImageOps
{
    /// <summary>Extensões que <see cref="Save"/> sabe gravar.</summary>
    private static readonly HashSet<string> Writable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".png", ".webp", ".avif", ".tiff", ".bmp", ".gif",
    };

    /// <summary>
    /// Extensão de saída quando se mantém o formato: HEIC/HEIF viram JPG (o Windows nem sempre abre HEIC);
    /// SVG, PSD, JXL e ICO viram PNG; o resto continua igual.
    /// </summary>
    public static string KeepExtension(string input)
    {
        var ext = Path.GetExtension(input).ToLowerInvariant() switch
        {
            ".heic" or ".heif" => ".jpg",
            ".jpeg" or ".jfif" => ".jpg",
            ".tif" => ".tiff",
            var e => e,
        };
        return Writable.Contains(ext) ? ext : ".png";
    }

    /// <summary>Abre o primeiro quadro, já na orientação certa e em RGB. Recusa imagens grandes demais.</summary>
    public static MagickImage Load(string path)
    {
        ImageLimits.Check(path);
        MagickImage? image = null;
        try
        {
            image = Formats.IsCameraRaw(path) ? CameraRaw.Read(path) : new MagickImage(path);
            image.AutoOrient();
            ImageLimits.ToRgbIfCmyk(image);
            return image;
        }
        catch (MagickException ex)
        {
            image?.Dispose();
            throw new ConversionException(ImageLimits.Unreadable(path, ex), ex);
        }
    }

    /// <summary>Abre todos os quadros de uma animação, cada um como tela inteira (Coalesce).</summary>
    public static MagickImageCollection LoadFrames(string path)
    {
        ImageLimits.Check(path);
        var frames = new MagickImageCollection();
        try
        {
            frames.Read(path);
            frames.Coalesce();
            foreach (var frame in frames) ImageLimits.ToRgbIfCmyk(frame);
            return frames;
        }
        catch (MagickException ex)
        {
            frames.Dispose();
            throw new ConversionException(ImageLimits.Unreadable(path, ex), ex);
        }
    }

    internal static MagickFormat FormatFor(string output) => Path.GetExtension(output).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => MagickFormat.Jpeg,
        ".png" => MagickFormat.Png,
        ".webp" => MagickFormat.WebP,
        ".avif" => MagickFormat.Avif,
        ".tiff" or ".tif" => MagickFormat.Tiff,
        ".bmp" => MagickFormat.Bmp,
        ".gif" => MagickFormat.Gif,
        ".ico" => MagickFormat.Ico,
        _ => MagickFormat.Png,
    };

    /// <summary>Grava no formato da extensão, por arquivo temporário (sem deixar arquivo pela metade).</summary>
    public static void Save(MagickImage image, string output, uint? quality = null)
    {
        var format = FormatFor(output);
        if (format is MagickFormat.Jpeg or MagickFormat.Bmp && image.HasAlpha)
        {
            // Transparência vira branco (e não preto) em formatos sem canal alfa.
            image.BackgroundColor = MagickColors.White;
            image.Alpha(AlphaAction.Remove);
        }
        if (format == MagickFormat.Jpeg && Math.Max(image.Width, image.Height) > ImageLimits.MaxJpegSide)
        {
            image.Resize(new MagickGeometry(ImageLimits.MaxJpegSide, ImageLimits.MaxJpegSide));
        }
        if (quality is { } q) image.Quality = q;
        else if (format is MagickFormat.Jpeg or MagickFormat.WebP && (image.Quality == 0 || image.Quality > 95)) image.Quality = 92;

        WriteAtomically(output, temp => WriteFile(image, temp, format));
    }

    /// <summary>Grava uma animação (GIF ou WebP) mantendo atrasos e repetição dos quadros.</summary>
    public static void SaveFrames(MagickImageCollection frames, string output, uint? quality = null)
    {
        var format = FormatFor(output);
        foreach (var frame in frames)
        {
            frame.ResetPage();
            if (quality is { } q) frame.Quality = q;
        }
        if (format == MagickFormat.Gif) frames.Optimize(); // só grava o que muda de um quadro para o outro
        WriteAtomically(output, temp => WriteFile(frames, temp, format));
    }

    /// <summary>
    /// Grava no caminho exato. O ImageMagick troca "%d", "%o" e "%x" do nome pelo número do quadro, também nas pastas:
    /// "C:\50%desconto" virava "C:\500esconto". Com "%" no caminho, quem abre o arquivo é o .NET.
    /// </summary>
    internal static void WriteFile(IMagickImage image, string path, MagickFormat format)
    {
        if (!path.Contains('%'))
        {
            image.Write(path, format);
            return;
        }
        using var stream = File.Create(path);
        image.Write(stream, format);
    }

    /// <inheritdoc cref="WriteFile(IMagickImage, string, MagickFormat)"/>
    internal static void WriteFile(MagickImageCollection frames, string path, MagickFormat format)
    {
        if (!path.Contains('%'))
        {
            frames.Write(path, format);
            return;
        }
        using var stream = File.Create(path);
        frames.Write(stream, format);
    }

    private static void WriteAtomically(string output, Action<string> write)
    {
        var temp = output + ".tmp";
        try
        {
            write(temp);
            File.Move(temp, output, overwrite: false);
        }
        catch (MagickException ex)
        {
            throw new ConversionException(WriteError(output, ex.Message), ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new ConversionException(WriteError(output, "permission denied"), ex);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static string WriteError(string output, string detail)
    {
        var folder = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(output))) ?? "";
        if (detail.Contains("permission denied", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("access is denied", StringComparison.OrdinalIgnoreCase))
            return $"Sem permissão para gravar na pasta {folder}.";
        if (detail.Contains("no space", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("disk full", StringComparison.OrdinalIgnoreCase))
            return "Disco cheio: não há espaço para gravar a imagem.";
        return $"Falha ao gravar {Path.GetFileName(output)}: {detail}";
    }

    /// <summary>
    /// Aplica <paramref name="edit"/> à imagem, ou a cada quadro se for uma animação e a saída puder ser animada.
    /// </summary>
    private static void Edit(string input, string output, Action<IMagickImage<byte>> edit, uint? quality = null)
    {
        if (ImageLimits.CanAnimate(output) && ImageLimits.IsAnimated(input))
        {
            using var frames = LoadFrames(input);
            foreach (var frame in frames) edit(frame);
            SaveFrames(frames, output, quality);
            return;
        }
        using var image = Load(input);
        edit(image);
        Save(image, output, quality);
    }

    /// <summary>
    /// Comprime. Devolve false (e não cria arquivo) se o resultado não ficar ao menos 3% menor.
    /// Converte para sRGB e tira todos os metadados; GIF e WebP animados continuam animados.
    /// </summary>
    public static bool Compress(string input, string output, int quality, CompressTarget target, int maxSide = 0)
    {
        var q = (uint)Math.Clamp(quality, 10, 100);
        var ext = Path.GetExtension(output).ToLowerInvariant();
        var temp = output + ".probe" + ext; // a extensão define o formato gravado
        try
        {
            if (ImageLimits.IsAnimated(input))
            {
                if (!ImageLimits.CanAnimate(output))
                {
                    throw new ConversionException(
                        $"{Path.GetFileName(input)} é animada; em JPG ficaria só o primeiro quadro. Escolha Manter ou WebP.");
                }
                using var frames = LoadFrames(input);
                foreach (var frame in frames)
                {
                    ImageLimits.StripToSrgb(frame);
                    Shrink(frame, maxSide);
                }
                SaveFrames(frames, temp, q);
            }
            else
            {
                using var image = Load(input);
                ImageLimits.StripToSrgb(image);
                Shrink(image, maxSide);
                if (ext == ".png")
                {
                    // PNG não tem "qualidade": compressão máxima sem perdas e, se couber, paleta de 256 cores.
                    image.Settings.SetDefine(MagickFormat.Png, "compression-level", "9");
                    image.Settings.SetDefine(MagickFormat.Png, "exclude-chunks", "all");
                    if (quality < 90 && image.TotalColors > 256)
                        image.Quantize(new QuantizeSettings { Colors = 256, DitherMethod = DitherMethod.FloydSteinberg });
                }
                Save(image, temp, q);
            }

            // Comprimir que não reduz não serve para nada, mesmo trocando o formato.
            if (new FileInfo(temp).Length > new FileInfo(input).Length * 0.97) return false;
            File.Move(temp, output, overwrite: false);
            return true;
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static void Shrink(IMagickImage<byte> image, int maxSide)
    {
        if (maxSide > 0 && Math.Max(image.Width, image.Height) > maxSide)
        {
            image.Resize(new MagickGeometry((uint)maxSide, (uint)maxSide));
        }
    }

    /// <summary>Tamanho final do redimensionamento (sem ampliar, salvo em porcentagem acima de 100).</summary>
    public static (uint Width, uint Height) ResizedSize(uint width, uint height, ResizeMode mode, int value, bool allowUpscale = false)
    {
        if (value <= 0) throw new ConversionException("Informe um tamanho maior que zero.");
        double scale = mode switch
        {
            ResizeMode.Percent => Math.Clamp(value, 1, 1000) / 100.0,
            ResizeMode.Width => value / (double)width,
            _ => value / (double)Math.Max(width, height),
        };
        if (!allowUpscale && mode != ResizeMode.Percent) scale = Math.Min(1, scale);
        var w = (uint)Math.Max(1, Math.Round(width * scale));
        var h = (uint)Math.Max(1, Math.Round(height * scale));
        if ((double)w * h / 1_000_000 > ImageLimits.MaxMegapixels)
        {
            throw new ConversionException(
                $"O resultado teria {(double)w * h / 1_000_000:0} megapixels; o limite é {ImageLimits.MaxMegapixels} MP. Use um valor menor.");
        }
        return (w, h);
    }

    public static void Resize(string input, string output, ResizeMode mode, int value, bool allowUpscale = false)
    {
        if (value <= 0) throw new ConversionException("Informe um tamanho maior que zero.");
        Edit(input, output, image =>
        {
            var (w, h) = ResizedSize(image.Width, image.Height, mode, value, allowUpscale);
            if (w != image.Width || h != image.Height) image.Resize(new MagickGeometry(w, h) { IgnoreAspectRatio = true });
        });
    }

    /// <summary>Recorta na proporção pedida (ex.: 1:1, 16:9), mantendo o centro, o topo ou a base.</summary>
    public static void CropToRatio(string input, string output, int ratioW, int ratioH, CropAnchor anchor)
    {
        if (ratioW <= 0 || ratioH <= 0) throw new ConversionException("Proporção inválida.");
        var gravity = anchor switch
        {
            CropAnchor.Top => Gravity.North,
            CropAnchor.Bottom => Gravity.South,
            _ => Gravity.Center,
        };
        Edit(input, output, image =>
        {
            double target = ratioW / (double)ratioH;
            double current = image.Width / (double)image.Height;
            uint w = image.Width, h = image.Height;
            if (current > target) w = (uint)Math.Max(1, Math.Round(image.Height * target));
            else h = (uint)Math.Max(1, Math.Round(image.Width / target));
            image.Crop(w, h, gravity);
            image.ResetPage();
        });
    }

    /// <summary>Gira em múltiplos de 90° (horário) e/ou espelha.</summary>
    public static void Rotate(string input, string output, int degrees, bool flipHorizontal, bool flipVertical)
    {
        degrees = ((degrees % 360) + 360) % 360;
        Edit(input, output, image =>
        {
            if (degrees != 0) image.Rotate(degrees);
            if (flipHorizontal) image.Flop();
            if (flipVertical) image.Flip();
            image.ResetPage();
        });
    }

    /// <summary>Remove EXIF, GPS, câmera e perfis (mantém o perfil de cor). A orientação é aplicada nos pixels antes.</summary>
    public static void StripMetadata(string input, string output) =>
        Edit(input, output, ImageLimits.StripKeepingColor);

    /// <summary>
    /// Texto para <c>label:</c> sem interpretação: no ImageMagick, "@arquivo" no começo lê o arquivo,
    /// "\n" quebra a linha e "%" é variável. "@multility" deve sair escrito, não abrir o arquivo "multility".
    /// </summary>
    internal static string LiteralLabel(string text)
    {
        var s = text.Replace("\\", "\\\\").Replace("%", "%%");
        return s.StartsWith('@') ? "\\" + s : s;
    }

    /// <summary>Marca d'água de texto, branca com contorno escuro, para aparecer em fundo claro ou escuro.</summary>
    public static void Watermark(string input, string output, string text, double opacity, WatermarkPlace place)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ConversionException("Digite o texto da marca d'água.");
        var alpha = (byte)Math.Round(Math.Clamp(opacity, 0.05, 1) * 255);
        MagickImage? label = null;
        try
        {
            Edit(input, output, image =>
            {
                var shortSide = Math.Min(image.Width, image.Height);
                // Todos os quadros de uma animação têm o mesmo tamanho: o texto é desenhado uma vez só.
                label ??= MakeLabel(text, alpha, place, shortSide);
                switch (place)
                {
                    case WatermarkPlace.BottomRight:
                    {
                        var margin = (int)Math.Round(shortSide * 0.03);
                        image.Composite(label, Gravity.Southeast, margin, margin, CompositeOperator.Over);
                        break;
                    }
                    case WatermarkPlace.Tile:
                        image.Tile(label, CompositeOperator.Over);
                        break;
                    default:
                        image.Composite(label, Gravity.Center, CompositeOperator.Over);
                        break;
                }
            });
        }
        finally
        {
            label?.Dispose();
        }
    }

    private static MagickImage MakeLabel(string text, byte alpha, WatermarkPlace place, uint shortSide)
    {
        var pointSize = place switch
        {
            WatermarkPlace.BottomRight => Math.Max(12, shortSide / 22.0),
            WatermarkPlace.Tile => Math.Max(12, shortSide / 14.0),
            _ => Math.Max(14, shortSide / 9.0),
        };

        ImageLimits.Ensure();
        var label = new MagickImage("label:" + LiteralLabel(text), new MagickReadSettings
        {
            BackgroundColor = MagickColors.Transparent,
            FillColor = new MagickColor(255, 255, 255, alpha),
            StrokeColor = new MagickColor(0, 0, 0, (byte)(alpha / 2)),
            StrokeWidth = Math.Max(1, pointSize / 28),
            FontPointsize = pointSize,
            Font = WatermarkFont(),
        });
        if (place == WatermarkPlace.BottomRight) return label;

        label.BackgroundColor = MagickColors.Transparent;
        label.Rotate(-30);
        if (place == WatermarkPlace.Tile)
        {
            label.Extent(label.Width + (uint)(pointSize * 3), label.Height + (uint)(pointSize * 3), Gravity.Center);
        }
        return label;
    }

    /// <summary>Largura e altura como a foto aparece (com a rotação EXIF aplicada), lendo só o cabeçalho.</summary>
    internal static (uint Width, uint Height) DisplaySize(string path)
    {
        ImageLimits.Check(path);
        try
        {
            var info = new MagickImageInfo(path);
            return info.Orientation is Orientation.LeftTop or Orientation.RightTop
                or Orientation.RightBottom or Orientation.LeftBottom
                ? (info.Height, info.Width)
                : (info.Width, info.Height);
        }
        catch (MagickException ex)
        {
            throw new ConversionException(ImageLimits.Unreadable(path, ex), ex);
        }
    }

    /// <summary>
    /// Junta imagens lado a lado ou uma embaixo da outra, igualando altura (ou largura) pela menor.
    /// Abre uma imagem por vez, para juntar muitas fotos grandes sem esgotar a memória.
    /// </summary>
    public static void Combine(IReadOnlyList<string> inputs, string output, bool vertical, int spacing, MagickColor background)
    {
        if (inputs.Count < 2) throw new ConversionException("Adicione pelo menos duas imagens.");
        spacing = Math.Max(0, spacing);
        var sizes = inputs.Select(DisplaySize).ToList();

        // Iguala a dimensão de encaixe pela menor, para não ampliar nenhuma.
        var fit = vertical ? sizes.Min(s => s.Width) : sizes.Min(s => s.Height);
        var targets = sizes.Select(s => vertical
            ? (W: fit, H: (uint)Math.Max(1, Math.Round(s.Height * (double)fit / s.Width)))
            : (W: (uint)Math.Max(1, Math.Round(s.Width * (double)fit / s.Height)), H: fit)).ToList();

        var gaps = (long)spacing * (inputs.Count - 1);
        long totalW = vertical ? fit : targets.Sum(t => (long)t.W) + gaps;
        long totalH = vertical ? targets.Sum(t => (long)t.H) + gaps : fit;
        if ((double)totalW * totalH / 1_000_000 > ImageLimits.MaxMegapixels)
        {
            throw new ConversionException(
                $"A imagem final teria {(double)totalW * totalH / 1_000_000:0} megapixels; o limite é {ImageLimits.MaxMegapixels} MP. " +
                "Junte menos imagens ou reduza-as antes.");
        }

        using var canvas = new MagickImage(background, (uint)totalW, (uint)totalH);
        var offset = 0;
        for (var i = 0; i < inputs.Count; i++)
        {
            using var img = Load(inputs[i]);
            var (w, h) = targets[i];
            if (img.Width != w || img.Height != h) img.Resize(new MagickGeometry(w, h) { IgnoreAspectRatio = true });
            if (vertical)
            {
                canvas.Composite(img, 0, offset, CompositeOperator.Over);
                offset += (int)img.Height + spacing;
            }
            else
            {
                canvas.Composite(img, offset, 0, CompositeOperator.Over);
                offset += (int)img.Width + spacing;
            }
        }
        Save(canvas, output);
    }

    private static string? WatermarkFont()
    {
        var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        foreach (var candidate in new[]
                 {
                     Path.Combine(fonts, "segoeuib.ttf"), Path.Combine(fonts, "arialbd.ttf"),
                     "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                 })
        {
            if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
