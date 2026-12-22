namespace Multility.Core;

public sealed record ConversionOptions
{
    /// <summary>Qualidade de 10 a 100. Afeta JPG/WebP/AVIF, o CRF dos vídeos e o bitrate dos áudios.</summary>
    public int Quality { get; init; } = 80;

    /// <summary>Pasta de saída. Nulo = salvar ao lado do arquivo original.</summary>
    public string? OutputDirectory { get; init; }

    /// <summary>Remove EXIF/GPS/câmera e metadados de mídia.</summary>
    public bool StripMetadata { get; init; } = true;

    /// <summary>
    /// Recebe um aviso sobre o arquivo convertido (ex.: "3 caracteres não existem no Windows-1252 e viraram ?", ou por que
    /// nada foi criado). Usado pelas conversões de texto, dados e Markdown do Conversor.
    /// </summary>
    public Action<string>? Note { get; init; }

    public int ClampedQuality => Math.Clamp(Quality, 10, 100);
}

public sealed record ConversionResult(string InputPath, string OutputPath, long InputBytes, long OutputBytes);

public sealed class ConversionException(string message, Exception? inner = null) : Exception(message, inner);
