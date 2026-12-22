using Multility.Core.External;

namespace Multility.Core.Pdf;

/// <summary>
/// Pasta temporária para os programas externos (QPDF, Ghostscript). O arquivo de entrada é copiado para dentro dela
/// com nome só ASCII e o programa roda com a pasta como diretório de trabalho e caminhos relativos: assim acentos,
/// espaços e "%" no caminho do usuário (ou no nome da conta do Windows, que aparece no TEMP) nunca chegam à
/// linha de comando. Ao descartar, a pasta é apagada com tudo o que sobrou, inclusive após cancelar.
/// </summary>
internal sealed class ToolWorkspace : IDisposable
{
    public const string InputName = "entrada.pdf";
    public const string OutputName = "saida.pdf";

    private ToolWorkspace(string dir) => Dir = dir;

    public string Dir { get; }

    public static ToolWorkspace Create() => new(Directory.CreateTempSubdirectory("multility-pdf-").FullName);

    public string PathOf(string name) => Path.Combine(Dir, name);

    public ExternalTool.RunOptions Options => new() { WorkingDirectory = Dir };

    /// <summary>Copia o PDF do usuário para "entrada.pdf" e devolve esse nome relativo.</summary>
    public async Task<string> CopyInputAsync(string input, CancellationToken ct)
    {
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(input));
        try
        {
            await using var source = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                81920, useAsync: true);
            await using var target = new FileStream(PathOf(InputName), FileMode.CreateNew, FileAccess.Write, FileShare.None,
                81920, useAsync: true);
            await source.CopyToAsync(target, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && ex is not FileNotFoundException)
        {
            throw new ConversionException(
                $"Não foi possível ler {Path.GetFileName(input)}. Se ele estiver aberto em outro programa, feche-o e tente de novo.", ex);
        }
        return InputName;
    }

    /// <summary>
    /// Leva um arquivo pronto para o destino final sem sobrescrever nada: primeiro para "destino.tmp" (que pode estar
    /// em outro disco) e depois renomeia, para nunca deixar um arquivo pela metade com o nome final.
    /// </summary>
    public static void Deliver(string source, string output)
    {
        var temp = output + ".tmp";
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(output));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Move(source, temp, overwrite: true);
            File.Move(temp, output, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw WriteError(output, ex);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>Mensagem clara para falha ao gravar (pasta somente leitura, sem permissão, disco cheio...).</summary>
    public static ConversionException WriteError(string output, Exception ex)
    {
        var folder = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(output))) ?? "";
        return new ConversionException(ex is UnauthorizedAccessException
            ? $"Sem permissão para gravar na pasta \"{folder}\". Copie o arquivo para outra pasta (como Documentos) e tente de novo."
            : $"Não foi possível gravar {Path.GetFileName(output)} na pasta \"{folder}\". Verifique se há espaço no disco e se a pasta não é somente leitura.", ex);
    }

    public static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        try { Directory.Delete(Dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
