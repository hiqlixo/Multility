using ImageMagick;

namespace Multility.Core.Images;

/// <summary>
/// Limites do Magick.NET e conferências comuns às ferramentas de imagem: tamanho máximo (para uma imagem
/// enorme ou "bomba" de descompressão não esgotar a memória nem encher o disco), animações e perfis de cor.
/// </summary>
public static class ImageLimits
{
    /// <summary>Maior imagem aceita, em megapixels (uma foto de 50 MP usa 200 MB; 300 MP, 1,2 GB por cópia).</summary>
    public const long MaxMegapixels = 300;

    /// <summary>Maior lado que o JPEG grava (o formato não passa de 65.535; o ImageMagick para em 65.500).</summary>
    public const int MaxJpegSide = 65_000;

    static ImageLimits()
    {
        BlockNetwork();
        // Largura ou altura absurdas viram erro na leitura, antes de alocar qualquer pixel.
        ResourceLimits.Width = 200_000;
        ResourceLimits.Height = 200_000;
    }

    /// <summary>
    /// O ImageMagick sabe abrir "http://..." como se fosse um arquivo. O app não usa a internet: a política dele passa a
    /// recusar os endereços de rede (as proibições que já vêm no Magick.NET continuam). Precisa rodar antes do primeiro uso.
    /// </summary>
    private static void BlockNetwork()
    {
        var files = ImageMagick.Configuration.ConfigurationFiles.Default;
        files.Policy.Data = files.Policy.Data.Replace("</policymap>",
            """  <policy domain="coder" rights="none" pattern="{HTTP,HTTPS,FTP,URL}" />""" + "\n</policymap>", StringComparison.Ordinal);
        // Pasta fixa: sem ela, o Magick.NET criaria uma nova no %TEMP% a cada execução.
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Multility", "ImageMagick");
        try
        {
            Directory.CreateDirectory(folder);
            MagickNET.Initialize(files, folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            MagickNET.Initialize(files);
        }
    }

    /// <summary>Aplica os limites globais e o bloqueio de rede (uma vez por processo). Chame antes de usar o Magick.NET.</summary>
    public static void Ensure() { }

    /// <summary>
    /// Lê só o cabeçalho e recusa imagens maiores que <see cref="MaxMegapixels"/> (somando os quadros, se animada).
    /// Devolve o número de quadros.
    /// </summary>
    public static int Check(string path)
    {
        Ensure();
        if (!File.Exists(path)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(path));
        int frames;
        long pixels;
        try
        {
            if (MayBeAnimated(path))
            {
                using var collection = new MagickImageCollection();
                collection.Ping(path);
                frames = Math.Max(1, collection.Count);
                // Ao abrir a animação, cada quadro vira uma tela inteira (Coalesce).
                var canvas = collection.Count == 0 ? 0
                    : collection.Max(f => Math.Max((long)f.Page.Width * f.Page.Height, (long)f.Width * f.Height));
                pixels = canvas * frames;
            }
            else
            {
                var info = Formats.IsCameraRaw(path) ? CameraRaw.Ping(path) : new MagickImageInfo(path);
                frames = 1;
                pixels = (long)info.Width * info.Height;
            }
        }
        catch (MagickException ex)
        {
            throw new ConversionException(Unreadable(path, ex), ex);
        }

        var mp = pixels / 1_000_000.0;
        if (mp > MaxMegapixels)
        {
            var what = frames > 1 ? $"A animação {Path.GetFileName(path)} soma" : $"A imagem {Path.GetFileName(path)} tem";
            throw new ConversionException($"{what} {mp:0} megapixels; o limite é {MaxMegapixels} MP.");
        }
        return frames;
    }

    /// <summary>Mensagem para arquivo que o ImageMagick não conseguiu ler.</summary>
    internal static string Unreadable(string path, MagickException ex)
    {
        var name = Path.GetFileName(path);
        var msg = ex.Message;
        if (msg.Contains("width or height exceeds limit", StringComparison.OrdinalIgnoreCase))
            return $"A imagem {name} é grande demais para abrir.";
        if (Formats.IsCameraRaw(path)) return CameraRaw.Unreadable(path);
        if (msg.Contains("no decode delegate", StringComparison.OrdinalIgnoreCase) ||
            msg.Contains("NoDecodeDelegateForThisImageFormat", StringComparison.OrdinalIgnoreCase))
            return $"O formato de {name} não é suportado.";
        return $"Não foi possível ler a imagem {name}: o arquivo parece corrompido ou incompleto.";
    }

    /// <summary>GIF e WebP podem ter vários quadros.</summary>
    public static bool MayBeAnimated(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".gif" or ".webp";

    /// <summary>O arquivo tem mais de um quadro (GIF ou WebP animado).</summary>
    public static bool IsAnimated(string path)
    {
        if (!MayBeAnimated(path)) return false;
        try
        {
            using var collection = new MagickImageCollection();
            collection.Ping(path);
            return collection.Count > 1;
        }
        catch (MagickException)
        {
            return false; // o erro de leitura aparece ao carregar
        }
    }

    /// <summary>Formatos de saída que guardam animação.</summary>
    public static bool CanAnimate(string outputPath) =>
        Path.GetExtension(outputPath).ToLowerInvariant() is ".gif" or ".webp";

    // ---- Cor ----

    /// <summary>
    /// CMYK (comum em JPEG de gráfica) vira sRGB com o perfil embutido ou o padrão SWOP; PNG, WebP e a tela não usam CMYK.
    /// </summary>
    public static void ToRgbIfCmyk(IMagickImage<byte> image)
    {
        if (image.ColorSpace != ColorSpace.CMYK) return;
        image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB);
        if (image.ColorSpace == ColorSpace.CMYK) image.ColorSpace = ColorSpace.sRGB;
    }

    /// <summary>Remove EXIF, GPS, XMP, IPTC e comentários, mas mantém o perfil de cor (sem ele, fotos P3 do iPhone desbotam).</summary>
    public static void StripKeepingColor(IMagickImage<byte> image)
    {
        ToRgbIfCmyk(image);
        var icc = image.GetColorProfile();
        image.Strip();
        if (icc is not null && icc.ColorSpace != ColorSpace.CMYK)
        {
            image.SetProfile(icc);
            // O Strip também manda o gravador de PNG pular o bloco iCCP; sem isto o perfil sumiria só no PNG.
            image.RemoveArtifact("png:exclude-chunk");
        }
    }

    /// <summary>
    /// Para o menor arquivo possível: converte para sRGB (se houver outro perfil) e remove tudo, inclusive o perfil.
    /// Sem perfil, qualquer programa assume sRGB, então as cores continuam certas.
    /// </summary>
    public static void StripToSrgb(IMagickImage<byte> image)
    {
        ToRgbIfCmyk(image);
        var icc = image.GetColorProfile();
        if (icc is not null && !IsSrgb(icc)) image.TransformColorSpace(icc, ColorProfiles.SRGB);
        image.Strip();
    }

    private static bool IsSrgb(IColorProfile icc) =>
        (icc.Description ?? "").Contains("sRGB", StringComparison.OrdinalIgnoreCase);
}
