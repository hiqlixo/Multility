using ImageMagick;

namespace Multility.Core.Images;

public sealed record ImageToolSettings
{
    public int Quality { get; init; } = 75;
    public CompressTarget CompressTarget { get; init; } = CompressTarget.Keep;
    /// <summary>Na compressão: reduz também o lado maior para este limite (0 = não reduz).</summary>
    public int CompressMaxSide { get; init; }
    public ResizeMode ResizeMode { get; init; } = ResizeMode.MaxSide;
    public int ResizeValue { get; init; } = 1920;
    public int RatioW { get; init; } = 1;
    public int RatioH { get; init; } = 1;
    public CropAnchor CropAnchor { get; init; } = CropAnchor.Center;
    public int Rotation { get; init; } = 90;
    public bool FlipHorizontal { get; init; }
    public bool FlipVertical { get; init; }
    public string WatermarkText { get; init; } = "";
    public double WatermarkOpacity { get; init; } = 0.4;
    public WatermarkPlace WatermarkPlace { get; init; } = WatermarkPlace.BottomRight;
    public bool CombineVertical { get; init; } = true;
    public int CombineSpacing { get; init; }
    public bool CombineWhiteBackground { get; init; } = true;
    public string? OutputDirectory { get; init; }
}

/// <summary>Liga as ferramentas de imagem do catálogo às operações e aos nomes de saída.</summary>
public static class ImageToolRunner
{
    public static readonly IReadOnlySet<string> ToolIds = new HashSet<string>
    {
        "compress-image", "resize-image", "crop-image", "rotate-image", "strip-exif", "watermark-image", "combine-images",
    };

    public static bool IsCombined(string toolId) => toolId == "combine-images";

    public static Task<IReadOnlyList<string>> RunCombinedAsync(string toolId, IReadOnlyList<string> inputs, ImageToolSettings s,
        IProgress<double>? progress = null, CancellationToken ct = default) => Task.Run<IReadOnlyList<string>>(() =>
    {
        if (toolId != "combine-images") throw new ArgumentException($"{toolId} não junta arquivos.", nameof(toolId));
        if (inputs.Count == 0) throw new ConversionException("Adicione imagens à fila.");
        var ext = inputs.Any(p => Path.GetExtension(p).Equals(".png", StringComparison.OrdinalIgnoreCase)) ? ".png" : ".jpg";
        var output = OutputPaths.WithSuffix(inputs[0], "_juntas", ext, s.OutputDirectory);
        ImageOps.Combine(inputs, output, s.CombineVertical, s.CombineSpacing,
            s.CombineWhiteBackground ? MagickColors.White : MagickColors.Black);
        progress?.Report(1);
        return [output];
    }, ct);

    /// <summary>Lista vazia = nada a fazer (a compressão não reduziria a imagem).</summary>
    public static Task<IReadOnlyList<string>> RunPerFileAsync(string toolId, string input, ImageToolSettings s,
        IProgress<double>? progress = null, CancellationToken ct = default) => Task.Run<IReadOnlyList<string>>(() =>
    {
        string Out(string suffix, string? ext = null) =>
            OutputPaths.WithSuffix(input, suffix, ext ?? ImageOps.KeepExtension(input), s.OutputDirectory);

        string output;
        switch (toolId)
        {
            case "compress-image":
            {
                var ext = s.CompressTarget switch
                {
                    CompressTarget.Jpeg => ".jpg",
                    CompressTarget.WebP => ".webp",
                    _ => ImageOps.KeepExtension(input),
                };
                output = Out("_comprimida", ext);
                if (!ImageOps.Compress(input, output, s.Quality, s.CompressTarget, s.CompressMaxSide)) return [];
                break;
            }
            case "resize-image":
                output = Out("_redimensionada");
                ImageOps.Resize(input, output, s.ResizeMode, s.ResizeValue);
                break;
            case "crop-image":
                output = Out("_recortada");
                ImageOps.CropToRatio(input, output, s.RatioW, s.RatioH, s.CropAnchor);
                break;
            case "rotate-image":
                output = Out("_girada");
                ImageOps.Rotate(input, output, s.Rotation, s.FlipHorizontal, s.FlipVertical);
                break;
            case "strip-exif":
                output = Out("_sem_metadados");
                ImageOps.StripMetadata(input, output);
                break;
            case "watermark-image":
                output = Out("_marca_dagua");
                ImageOps.Watermark(input, output, s.WatermarkText, s.WatermarkOpacity, s.WatermarkPlace);
                break;
            default:
                throw new ArgumentException($"Ferramenta desconhecida: {toolId}", nameof(toolId));
        }
        progress?.Report(1);
        return [output];
    }, ct);
}
