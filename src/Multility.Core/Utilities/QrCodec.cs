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

    /// <summary>Texto do primeiro QR Code encontrado na imagem, ou null se não houver.</summary>
    public static string? DecodeFile(string path)
    {
        MagickImage image;
        try
        {
            image = new MagickImage(path);
        }
        catch (MagickException ex)
        {
            throw new ConversionException("Não foi possível abrir a imagem: " + ex.Message, ex);
        }
        using (image)
        {
            image.AutoOrient();
            if (image.HasAlpha)
            {
                // QR preto em fundo transparente: compõe sobre branco.
                image.BackgroundColor = MagickColors.White;
                image.Alpha(AlphaAction.Remove);
            }
            const uint maxSide = 2400;
            if (image.Width > maxSide || image.Height > maxSide) image.Resize(new MagickGeometry(maxSide, maxSide));

            var result = DecodeMagick(image);
            if (result is not null) return result;

            // Fotos grandes ou com ruído às vezes só leem menores.
            if (Math.Max(image.Width, image.Height) > 900)
            {
                image.Resize(new MagickGeometry(900, 900));
                return DecodeMagick(image);
            }
            return null;
        }
    }

    private static string? DecodeMagick(MagickImage image)
    {
        using var pixels = image.GetPixelsUnsafe();
        var rgb = pixels.ToByteArray(PixelMapping.RGB) ?? throw new ConversionException("Não foi possível ler os pixels da imagem.");
        return DecodePixels(rgb, (int)image.Width, (int)image.Height, QrPixelFormat.Rgb24);
    }

    /// <summary>Lê de pixels já carregados (imagem colada da área de transferência).</summary>
    public static string? DecodePixels(byte[] pixels, int width, int height, QrPixelFormat format)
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
