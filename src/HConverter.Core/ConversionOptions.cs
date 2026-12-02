namespace HConverter.Core;

public sealed record ConversionOptions
{
    /// <summary>Qualidade de 10 a 100. Afeta JPG/WebP/AVIF, o CRF dos vídeos e o bitrate dos áudios.</summary>
    public int Quality { get; init; } = 80;

    /// <summary>Pasta de saída. Nulo = salvar ao lado do arquivo original.</summary>
    public string? OutputDirectory { get; init; }

    /// <summary>Remove EXIF/GPS/câmera e metadados de mídia.</summary>
    public bool StripMetadata { get; init; } = true;

    public int ClampedQuality => Math.Clamp(Quality, 10, 100);
}

public sealed record ConversionResult(string InputPath, string OutputPath, long InputBytes, long OutputBytes);

public sealed class ConversionException(string message, Exception? inner = null) : Exception(message, inner);
