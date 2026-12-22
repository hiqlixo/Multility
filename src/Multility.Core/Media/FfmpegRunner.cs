using System.Diagnostics;
using System.Text;

namespace Multility.Core.Media;

/// <summary>
/// Executa o FFmpeg sem janela, com progresso real (lido de <c>-progress pipe:1</c>) e cancelamento que mata o processo.
/// </summary>
public static class FfmpegRunner
{
    public static string Locate() => MediaConverter.LocateFfmpeg()
        ?? throw new ConversionException("FFmpeg não encontrado. Mantenha a pasta \"ffmpeg\" ao lado do Multility.exe.");

    /// <summary>
    /// Roda o FFmpeg. <paramref name="expectedDuration"/> é a duração da saída, para calcular o progresso;
    /// nula = usa a "Duration:" que o próprio FFmpeg informa da entrada.
    /// Os argumentos devem incluir <c>-progress pipe:1 -nostats</c> para haver progresso.
    /// Erro (código diferente de zero) vira <see cref="ConversionException"/> com o fim da saída do FFmpeg.
    /// Devolve o texto de diagnóstico (stderr: começo e fim).
    /// </summary>
    public static async Task<string> RunAsync(IReadOnlyList<string> args, TimeSpan? expectedDuration = null,
        IProgress<double>? progress = null, CancellationToken ct = default, bool throwOnError = true)
    {
        var ffmpeg = Locate();
        var psi = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        var duration = expectedDuration ?? TimeSpan.Zero;
        var log = new StderrLog();

        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            if (duration <= TimeSpan.Zero && MediaConverter.TryParseDuration(e.Data, out var d)) duration = d;
            log.Add(e.Data);
        };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null || progress is null || duration <= TimeSpan.Zero) return;
            if (MediaConverter.TryParseOutTime(e.Data, out var t))
            {
                progress.Report(Math.Clamp(t.TotalSeconds / duration.TotalSeconds, 0, 0.99));
            }
        };

        try
        {
            if (!process.Start()) throw new ConversionException("Não foi possível iniciar o FFmpeg.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new ConversionException("Não foi possível iniciar o FFmpeg: " + ex.Message, ex);
        }
        External.ExternalTool.Track(process); // morre junto se o Multility fechar no meio
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();

        try
        {
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* já terminou */ }
            // No Windows o arquivo de saída só é liberado quando o processo termina de fato.
            try { process.WaitForExit(5000); } catch { /* já terminou */ }
            throw;
        }

        if (process.ExitCode != 0 && throwOnError)
        {
            throw new ConversionException($"FFmpeg terminou com erro {process.ExitCode}.{Environment.NewLine}{log.Tail(12)}");
        }

        progress?.Report(1);
        return log.ToString();
    }

    /// <summary>Guarda o começo (informações da entrada) e as últimas linhas (o erro) da saída do FFmpeg.</summary>
    private sealed class StderrLog
    {
        private const int HeadLimit = 64 * 1024;
        private readonly StringBuilder _head = new();
        private readonly Queue<string> _tail = new();

        public void Add(string line)
        {
            lock (this)
            {
                if (_head.Length < HeadLimit) _head.AppendLine(line);
                _tail.Enqueue(line);
                if (_tail.Count > 40) _tail.Dequeue();
            }
        }

        public string Tail(int lines)
        {
            lock (this) return string.Join(Environment.NewLine, _tail.Skip(Math.Max(0, _tail.Count - lines)));
        }

        public override string ToString()
        {
            lock (this) return _head.ToString();
        }
    }
}
