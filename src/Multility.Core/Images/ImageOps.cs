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

/// <summary>Edições de imagem com Magick.NET. Todas corrigem a orientação EXIF antes de mexer nos pixels.</summary>
public static class ImageOps
{
    /// <summary>
    /// Extensão de saída quando se mantém o formato: HEIC/HEIF viram JPG (o Windows nem sempre abre HEIC),
    /// SVG vira PNG; o resto continua igual.
    /// </summary>
    public static string KeepExtension(string input)
    {
        var ext = Path.GetExtension(input).ToLowerInvariant();
        return ext switch
        {
            ".heic" or ".heif" => ".jpg",
            ".svg" => ".png",
            ".jpeg" or ".jfif" => ".jpg",
            ".tif" => ".tiff",
            _ => ext,
        };
    }

    public static MagickImage Load(string path)
    {
        if (!File.Exists(path)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(path));
        try
        {
            var image = new MagickImage(path);
            image.AutoOrient();
            return image;
        }
        catch (MagickException ex)
        {
            throw new ConversionException($"Não foi possível ler a imagem {Path.GetFileName(path)}.", ex);
        }
    }

    /// <summary>Grava no formato da extensão, por arquivo temporário (sem deixar arquivo pela metade).</summary>
    public static void Save(MagickImage image, string output, uint? quality = null)
    {
        var ext = Path.GetExtension(output).ToLowerInvariant();
        var format = ext switch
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
        if (format is MagickFormat.Jpeg or MagickFormat.Bmp && image.HasAlpha)
        {
            image.BackgroundColor = MagickColors.White;
            image.Alpha(AlphaAction.Remove);
        }
        if (quality is { } q) image.Quality = q;
        else if (format is MagickFormat.Jpeg or MagickFormat.WebP && (image.Quality == 0 || image.Quality > 95)) image.Quality = 92;

        var temp = output + ".tmp";
        try
        {
            image.Write(temp, format);
            File.Move(temp, output, overwrite: false);
        }
        catch (MagickException ex)
        {
            throw new ConversionException("Falha ao gravar a imagem: " + ex.Message, ex);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
        }
    }

    /// <summary>
    /// Comprime. Devolve false (e não cria arquivo) se o resultado não ficar ao menos 3% menor.
    /// </summary>
    public static bool Compress(string input, string output, int quality, CompressTarget target, int maxSide = 0)
    {
        using var image = Load(input);
        image.Strip();
        if (maxSide > 0 && Math.Max(image.Width, image.Height) > maxSide)
        {
            image.Resize(new MagickGeometry((uint)maxSide, (uint)maxSide));
        }

        var ext = Path.GetExtension(output).ToLowerInvariant();
        if (ext == ".png")
        {
            // PNG não tem "qualidade": compressão máxima sem perdas e, se couber, paleta de 256 cores.
            image.Settings.SetDefine(MagickFormat.Png, "compression-level", "9");
            image.Settings.SetDefine(MagickFormat.Png, "exclude-chunks", "all");
            if (quality < 90 && image.TotalColors > 256) image.Quantize(new QuantizeSettings { Colors = 256, DitherMethod = DitherMethod.FloydSteinberg });
        }

        var temp = output + ".probe" + ext; // a extensão define o formato gravado
        try
        {
            Save(image, temp, (uint)Math.Clamp(quality, 10, 100));
            if (new FileInfo(temp).Length > new FileInfo(input).Length * 0.97 && ext == KeepExtension(input))
            {
                return false;
            }
            File.Move(temp, output, overwrite: false);
            return true;
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
        }
    }

    public static void Resize(string input, string output, ResizeMode mode, int value, bool allowUpscale = false)
    {
        if (value <= 0) throw new ConversionException("Informe um tamanho maior que zero.");
        using var image = Load(input);
        var geometry = mode switch
        {
            ResizeMode.Percent => new MagickGeometry(new Percentage(Math.Clamp(value, 1, 1000)), new Percentage(Math.Clamp(value, 1, 1000))),
            ResizeMode.Width => new MagickGeometry((uint)value, 0),
            _ => new MagickGeometry((uint)value, (uint)value),
        };
        if (!allowUpscale && mode != ResizeMode.Percent) geometry.Greater = true; // só reduz
        image.Resize(geometry);
        Save(image, output);
    }

    /// <summary>Recorta na proporção pedida (ex.: 1:1, 16:9), mantendo o centro, o topo ou a base.</summary>
    public static void CropToRatio(string input, string output, int ratioW, int ratioH, CropAnchor anchor)
    {
        if (ratioW <= 0 || ratioH <= 0) throw new ConversionException("Proporção inválida.");
        using var image = Load(input);
        double target = ratioW / (double)ratioH;
        double current = image.Width / (double)image.Height;
        uint w = image.Width, h = image.Height;
        if (current > target) w = (uint)Math.Round(image.Height * target);
        else h = (uint)Math.Round(image.Width / target);

        var gravity = anchor switch
        {
            CropAnchor.Top => Gravity.North,
            CropAnchor.Bottom => Gravity.South,
            _ => Gravity.Center,
        };
        image.Crop(w, h, gravity);
        image.ResetPage();
        Save(image, output);
    }

    /// <summary>Gira em múltiplos de 90° (horário) e/ou espelha.</summary>
    public static void Rotate(string input, string output, int degrees, bool flipHorizontal, bool flipVertical)
    {
        using var image = Load(input);
        degrees = ((degrees % 360) + 360) % 360;
        if (degrees != 0) image.Rotate(degrees);
        if (flipHorizontal) image.Flop();
        if (flipVertical) image.Flip();
        Save(image, output);
    }

    /// <summary>Remove EXIF, GPS, câmera e perfis (mantém o perfil de cor). A orientação é aplicada nos pixels antes.</summary>
    public static void StripMetadata(string input, string output)
    {
        using var image = Load(input);
        var icc = image.GetColorProfile();
        image.Strip();
        if (icc is not null) image.SetProfile(icc);
        Save(image, output);
    }

    /// <summary>Marca d'água de texto, branca com contorno escuro, para aparecer em fundo claro ou escuro.</summary>
    public static void Watermark(string input, string output, string text, double opacity, WatermarkPlace place)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ConversionException("Digite o texto da marca d'água.");
        using var image = Load(input);
        var alpha = (byte)Math.Round(Math.Clamp(opacity, 0.05, 1) * 255);
        var shortSide = Math.Min(image.Width, image.Height);
        var pointSize = place switch
        {
            WatermarkPlace.BottomRight => Math.Max(12, shortSide / 22.0),
            WatermarkPlace.Tile => Math.Max(12, shortSide / 14.0),
            _ => Math.Max(14, shortSide / 9.0),
        };

        using var label = new MagickImage($"label:{text.Replace("%", "%%")}", new MagickReadSettings
        {
            BackgroundColor = MagickColors.Transparent,
            FillColor = new MagickColor(255, 255, 255, alpha),
            StrokeColor = new MagickColor(0, 0, 0, (byte)(alpha / 2)),
            StrokeWidth = Math.Max(1, pointSize / 28),
            FontPointsize = pointSize,
            Font = WatermarkFont(),
        });

        switch (place)
        {
            case WatermarkPlace.BottomRight:
            {
                var margin = (int)Math.Round(shortSide * 0.03);
                image.Composite(label, Gravity.Southeast, margin, margin, CompositeOperator.Over);
                break;
            }
            case WatermarkPlace.Tile:
            {
                label.Rotate(-30);
                label.BackgroundColor = MagickColors.Transparent;
                label.Extent(label.Width + (uint)(pointSize * 3), label.Height + (uint)(pointSize * 3), Gravity.Center);
                image.Tile(label, CompositeOperator.Over);
                break;
            }
            default:
                label.Rotate(-30);
                image.Composite(label, Gravity.Center, CompositeOperator.Over);
                break;
        }
        Save(image, output);
    }

    /// <summary>Junta imagens lado a lado ou uma embaixo da outra, igualando altura (ou largura).</summary>
    public static void Combine(IReadOnlyList<string> inputs, string output, bool vertical, int spacing, MagickColor background)
    {
        if (inputs.Count < 2) throw new ConversionException("Adicione pelo menos duas imagens.");
        using var images = new MagickImageCollection();
        foreach (var path in inputs) images.Add(Load(path));

        // Iguala a dimensão de encaixe pela menor, para não ampliar nenhuma.
        if (vertical)
        {
            var width = images.Min(i => i.Width);
            foreach (var img in images) if (img.Width != width) img.Resize(new MagickGeometry(width, 0));
        }
        else
        {
            var height = images.Min(i => i.Height);
            foreach (var img in images) if (img.Height != height) img.Resize(new MagickGeometry(0, height));
        }

        uint totalW = vertical ? images.Max(i => i.Width) : (uint)(images.Sum(i => i.Width) + spacing * (images.Count - 1));
        uint totalH = vertical ? (uint)(images.Sum(i => i.Height) + spacing * (images.Count - 1)) : images.Max(i => i.Height);
        using var canvas = new MagickImage(background, totalW, totalH);
        var offset = 0;
        foreach (var img in images)
        {
            if (vertical)
            {
                canvas.Composite(img, (int)((totalW - img.Width) / 2), offset, CompositeOperator.Over);
                offset += (int)img.Height + spacing;
            }
            else
            {
                canvas.Composite(img, offset, (int)((totalH - img.Height) / 2), CompositeOperator.Over);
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
