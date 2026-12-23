using ImageMagick;
using ImageMagick.Formats;

namespace Multility.Core.Images;

/// <summary>
/// Fotos RAW de câmera (DNG, CR2, CR3, NEF, ARW, RAF, ORF, RW2, NRW, PEF, SRW) pelo LibRaw que vem dentro do
/// Magick.NET. A revelação usa o balanço de branco da câmera (o mesmo do JPEG que ela gravaria) e sai em sRGB, 8 bits
/// por canal. A orientação da foto vem do RAW e é aplicada depois, junto com a de qualquer outra imagem (AutoOrient).
/// </summary>
public static class CameraRaw
{
    /// <summary>
    /// Formato explícito para o leitor: vários RAW (CR2, NEF, ARW, DNG...) são TIFF por dentro e, pelo conteúdo,
    /// seriam lidos como TIFF, o que daria só a miniatura ou a pré-visualização embutida no lugar da foto inteira.
    /// </summary>
    internal static MagickReadSettings Settings(string path)
    {
        var settings = new MagickReadSettings
        {
            Format = Enum.TryParse<MagickFormat>(Path.GetExtension(path).TrimStart('.'), ignoreCase: true, out var f) ? f : MagickFormat.Dng,
        };
        settings.SetDefines(new DngReadDefines
        {
            UseCameraWhiteBalance = true,
            OutputColor = DngOutputColor.SRGB,
        });
        return settings;
    }

    /// <summary>Lê só o tamanho (para a conferência de megapixels), sem revelar a foto.</summary>
    internal static MagickImageInfo Ping(string path)
    {
        using var stream = Open(path);
        return new MagickImageInfo(stream, Settings(path));
    }

    /// <summary>
    /// Revela a foto. O arquivo é lido por um fluxo (e não pelo caminho) para acentos no caminho do Windows não
    /// chegarem ao LibRaw; a profundidade cai para 8 bits, senão PNG e TIFF sairiam com 16 bits e o dobro do tamanho.
    /// </summary>
    internal static MagickImage Read(string path)
    {
        using var stream = Open(path);
        var image = new MagickImage(stream, Settings(path));
        image.Depth = 8;
        return image;
    }

    private static FileStream Open(string path)
    {
        ImageLimits.Ensure();
        try
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }
        catch (FileNotFoundException ex)
        {
            throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(path), ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ConversionException(
                $"Não foi possível ler {Path.GetFileName(path)}. Se ele estiver aberto em outro programa, feche-o e tente de novo.", ex);
        }
    }

    /// <summary>Mensagem para RAW que o LibRaw não abriu (câmera nova demais, variante sem suporte ou arquivo danificado).</summary>
    internal static string Unreadable(string path) =>
        $"Não foi possível revelar a foto RAW {Path.GetFileName(path)}: o modelo de câmera ou a variante do RAW não é suportada, " +
        "ou o arquivo está incompleto. Se a câmera também grava JPEG ou HEIF, use esse arquivo.";
}
