namespace Multility.Core;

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
        var output = ReserveOutput(input, format, options.OutputDirectory);

        try
        {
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
        }
        catch
        {
            DeleteWithRetry(output);
            throw;
        }

        return new ConversionResult(input, output, new FileInfo(input).Length, new FileInfo(output).Length);
    }

    /// <summary>
    /// Escolhe o nome de saída e já cria o arquivo vazio, para duas conversões em paralelo
    /// (ex.: "foto.heic" e "foto.jpg" para PNG) não escolherem o mesmo nome e uma apagar a outra.
    /// </summary>
    public static string ReserveOutput(string input, OutputFormat format, string? outputDirectory)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var candidate = OutputPaths.Resolve(input, format, outputDirectory);
            try
            {
                using (new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { }
                return candidate;
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // Outra conversão reservou o nome neste instante: tenta o próximo.
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new ConversionException(
                    $"Sem permissão para gravar na pasta {Path.GetFileName(Path.GetDirectoryName(candidate))}. Escolha outra pasta de saída.", ex);
            }
            catch (DirectoryNotFoundException ex)
            {
                throw new ConversionException("A pasta de saída não existe mais.", ex);
            }
        }
        throw new ConversionException($"Não foi possível escolher um nome livre para {Path.GetFileName(input)}.");
    }

    /// <summary>Apaga mesmo que o FFmpeg recém-encerrado ainda segure o arquivo por um instante (Windows).</summary>
    internal static void DeleteWithRetry(string path)
    {
        for (var attempt = 0; attempt < 10 && File.Exists(path); attempt++)
        {
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
        }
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
