using ImageMagick;
using QRCoder;
using ZXing;
using ZXing.Common;

namespace Multility.Core.Utilities;

/// <summary>Nível de correção de erro: quanto do código pode estar danificado e ainda ser lido.</summary>
public enum QrErrorLevel { L, M, Q, H }

public enum QrPixelFormat { Bgra32, Rgb24 }

/// <summary>Gera QR Code em PNG/SVG (QRCoder) e lê QR de imagens (ZXing.Net + Magick.NET).</summary>
public static class QrCodec
{
    /// <summary>Lado do código em módulos, com a margem branca (4 módulos de cada lado).</summary>
    public static int ModuleCount(string payload, QrErrorLevel level)
    {
        using var data = Create(payload, level);
        return data.ModuleMatrix.Count;
    }

    /// <summary>Módulos por pixel para o PNG ficar perto de <paramref name="targetPixels"/> de lado.</summary>
    public static int PixelsPerModule(string payload, QrErrorLevel level, int targetPixels) =>
        Math.Max(1, (int)Math.Round(targetPixels / (double)ModuleCount(payload, level)));

    /// <summary>PNG preto no branco, com margem.</summary>
    public static byte[] Png(string payload, QrErrorLevel level, int pixelsPerModule)
    {
        using var data = Create(payload, level);
        using var png = new PngByteQRCode(data);
        return png.GetGraphic(pixelsPerModule, [0, 0, 0, 255], [255, 255, 255, 255], drawQuietZones: true);
    }

    /// <summary>SVG vetorial (escala sem perder nitidez).</summary>
    public static string Svg(string payload, QrErrorLevel level, int pixelsPerModule)
    {
        using var data = Create(payload, level);
        using var svg = new SvgQRCode(data);
        return svg.GetGraphic(pixelsPerModule, "#000000", "#ffffff", drawQuietZones: true);
    }

    private static QRCodeData Create(string payload, QrErrorLevel level)
    {
        if (string.IsNullOrEmpty(payload)) throw new ConversionException("Nada para codificar.");
        var ecc = level switch
        {
            QrErrorLevel.L => QRCodeGenerator.ECCLevel.L,
            QrErrorLevel.Q => QRCodeGenerator.ECCLevel.Q,
            QrErrorLevel.H => QRCodeGenerator.ECCLevel.H,
            _ => QRCodeGenerator.ECCLevel.M,
        };
        try
        {
            // UTF-8 para acentos; sem BOM nem cabeçalho ECI, que alguns leitores antigos mostram como lixo.
            return QRCodeGenerator.GenerateQrCode(payload, ecc, forceUtf8: true, utf8BOM: false);
        }
        catch (QRCoder.Exceptions.DataTooLongException)
        {
            throw new ConversionException(level == QrErrorLevel.L
                ? "Conteúdo longo demais para um QR Code."
                : "Conteúdo longo demais para este nível de correção; tente um nível mais baixo ou encurte o texto.");
        }
    }

    // ---------------- Leitura ----------------

    /// <summary>Maior lado lido em resolução cheia. Prints de telas 4K cabem inteiros (um QR pequeno num print grande precisa dos pixels).</summary>
    private const uint MaxSide = 4096;

    /// <summary>Texto do primeiro QR Code encontrado na imagem, ou null se não houver.</summary>
    public static string? DecodeFile(string path)
    {
        MagickImage image;
        try
        {
            Images.ImageLimits.Ensure();
            image = new MagickImage(path);
        }
        catch (MagickException ex)
        {
            throw new ConversionException("Não foi possível abrir a imagem: " + ex.Message, ex);
        }
        using (image)
        {
            image.AutoOrient();
            return DecodeImage(image, nativeAlreadyTried: false);
        }
    }

    /// <summary>
    /// Tenta na resolução original (até 4096 px) e depois em escalas menores: fotos grandes ou com ruído às vezes só leem
    /// reduzidas; imagens pequenas (QR recortado bem justo) também são ampliadas.
    /// </summary>
    private static string? DecodeImage(MagickImage image, bool nativeAlreadyTried)
    {
        if (image.HasAlpha)
        {
            // QR preto em fundo transparente: compõe sobre branco.
            image.BackgroundColor = MagickColors.White;
            image.Alpha(AlphaAction.Remove);
        }
        var side = Math.Max(image.Width, image.Height);
        if (side > MaxSide)
        {
            image.Resize(new MagickGeometry(MaxSide, MaxSide));
            side = Math.Max(image.Width, image.Height);
            nativeAlreadyTried = false;
        }
        if (!nativeAlreadyTried && DecodeMagick(image) is { } found) return found;

        foreach (var target in new uint[] { 2000, 1200, 800 })
        {
            if (side <= target * 1.25) continue;
            using var smaller = (MagickImage)image.Clone();
            smaller.Resize(new MagickGeometry(target, target));
            if (DecodeMagick(smaller) is { } r) return r;
        }
        if (side < 600)
        {
            using var bigger = (MagickImage)image.Clone();
            bigger.Scale(new Percentage(300), new Percentage(300));
            if (DecodeMagick(bigger) is { } r) return r;
        }
        return null;
    }

    private static string? DecodeMagick(MagickImage image)
    {
        using var pixels = image.GetPixelsUnsafe();
        var rgb = pixels.ToByteArray(PixelMapping.RGB) ?? throw new ConversionException("Não foi possível ler os pixels da imagem.");
        return DecodeRaw(rgb, (int)image.Width, (int)image.Height, QrPixelFormat.Rgb24);
    }

    /// <summary>
    /// Lê de pixels já carregados (imagem colada da área de transferência). Se não achar direto, tenta as outras escalas,
    /// como na leitura de arquivo.
    /// </summary>
    public static string? DecodePixels(byte[] pixels, int width, int height, QrPixelFormat format)
    {
        if (DecodeRaw(pixels, width, height, format) is { } found) return found;
        var settings = new MagickReadSettings
        {
            Width = (uint)width,
            Height = (uint)height,
            Format = format == QrPixelFormat.Bgra32 ? MagickFormat.Bgra : MagickFormat.Rgb,
        };
        Images.ImageLimits.Ensure();
        using var image = new MagickImage(pixels, settings);
        image.Depth = 8;
        return DecodeImage(image, nativeAlreadyTried: true);
    }

    private static string? DecodeRaw(byte[] pixels, int width, int height, QrPixelFormat format)
    {
        var source = new RGBLuminanceSource(pixels, width, height,
            format == QrPixelFormat.Bgra32 ? RGBLuminanceSource.BitmapFormat.BGRA32 : RGBLuminanceSource.BitmapFormat.RGB24);
        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = true,
            Options = new DecodingOptions
            {
                TryHarder = true,
                TryInverted = true,
                PossibleFormats = [BarcodeFormat.QR_CODE],
                CharacterSet = null,
            },
        };
        return reader.Decode(source)?.Text;
    }
}
