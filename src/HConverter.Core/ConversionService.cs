namespace HConverter.Core;

/// <summary>Ponto único de entrada: escolhe o motor certo, resolve o nome de saída e mede o resultado.</summary>
public static class ConversionService
{
    public static async Task<ConversionResult> ConvertAsync(string input, OutputFormat format, ConversionOptions options,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado.");

        var kind = Formats.KindOf(input);
        if (!format.CanConvert(kind))
        {
            throw new ConversionException(kind == MediaKind.Unknown
                ? "Tipo de arquivo não suportado."
                : $"{format.Label} não se aplica a arquivos de {Describe(kind)}.");
        }

        if (options.OutputDirectory is { } dir) Directory.CreateDirectory(dir);
        var output = OutputPaths.Resolve(input, format, options.OutputDirectory);

        if (format.Kind == MediaKind.Image)
        {
            progress?.Report(0.1);
            await ImageConverter.ConvertAsync(input, output, format, options, ct).ConfigureAwait(false);
            progress?.Report(1);
        }
        else
        {
            await MediaConverter.ConvertAsync(input, output, format, options, progress, ct).ConfigureAwait(false);
        }

        return new ConversionResult(input, output, new FileInfo(input).Length, new FileInfo(output).Length);
    }

    public static string Describe(MediaKind kind) => kind switch
    {
        MediaKind.Image => "imagem",
        MediaKind.Audio => "áudio",
        MediaKind.Video => "vídeo",
        _ => "tipo desconhecido",
    };

    public static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double value = bytes;
        var i = 0;
        while (value >= 1024 && i < units.Length - 1) { value /= 1024; i++; }
        var culture = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        return i == 0 ? $"{bytes} B" : value.ToString(value < 10 ? "0.0" : "0", culture) + " " + units[i];
    }
}
