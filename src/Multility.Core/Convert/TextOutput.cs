using Multility.Core.Pdf;

namespace Multility.Core.Conversion;

/// <summary>Resultado de uma conversão de texto/dados/Markdown: arquivos criados (pode ser nenhum) e um aviso opcional.</summary>
public sealed record TextConversionResult(IReadOnlyList<string> Outputs, string? Note = null)
{
    public static TextConversionResult Nothing(string note) => new([], note);
}

/// <summary>
/// Saída das conversões de texto: reserva o nome final ao lado do original (arquivo vazio, para duas conversões em paralelo
/// não escolherem o mesmo nome), grava num temporário ao lado e só então troca; em falha ou cancelamento apaga os dois.
/// </summary>
internal static class TextOutput
{
    /// <summary>"dados.csv" + ("", ".json") → "dados.json"; ("_utf8", ".txt") → "notas_utf8.txt". Nunca sobrescreve.</summary>
    public static string Reserve(string input, string suffix, string extension, string? outputDirectory)
    {
        if (outputDirectory is { } dir) Directory.CreateDirectory(dir);
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var candidate = OutputPaths.WithSuffix(input, suffix, extension, outputDirectory);
            try
            {
                using (new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { }
                return candidate;
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // Outra conversão reservou o nome neste instante: tenta o próximo.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw ToolWorkspace.WriteError(candidate, ex);
            }
        }
        throw new ConversionException($"Não foi possível escolher um nome livre para {Path.GetFileName(input)}.");
    }

    /// <summary>Grava <paramref name="bytes"/> no nome reservado (via temporário). Em erro, apaga a reserva.</summary>
    public static async Task WriteAsync(string reserved, byte[] bytes, CancellationToken ct)
    {
        var temp = reserved + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, bytes, ct).ConfigureAwait(false);
            File.Move(temp, reserved, overwrite: true);
        }
        catch (Exception ex)
        {
            ToolWorkspace.TryDelete(temp);
            ToolWorkspace.TryDelete(reserved);
            if (ex is IOException or UnauthorizedAccessException) throw ToolWorkspace.WriteError(reserved, ex);
            throw;
        }
    }

    /// <summary>Leva um arquivo pronto (em outra pasta, ex.: TEMP) para o nome reservado. Em erro, apaga a reserva.</summary>
    public static void Deliver(string source, string reserved)
    {
        var temp = reserved + ".tmp";
        try
        {
            File.Move(source, temp, overwrite: true);
            File.Move(temp, reserved, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ToolWorkspace.TryDelete(temp);
            ToolWorkspace.TryDelete(reserved);
            throw ToolWorkspace.WriteError(reserved, ex);
        }
    }

    public static void Discard(string reserved) => ToolWorkspace.TryDelete(reserved);

    /// <summary>Compara com o original: se a conversão não mudaria um byte, nada é criado.</summary>
    public static bool SameAsInput(string input, byte[] bytes)
    {
        var info = new FileInfo(input);
        return info.Length == bytes.Length && File.ReadAllBytes(input).AsSpan().SequenceEqual(bytes);
    }
}
