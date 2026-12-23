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
        foreach (var a in Offline(args)) psi.ArgumentList.Add(a);
        External.ExternalTool.BlockNetwork(psi);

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
            throw new ConversionException(Explain(process.ExitCode, log.Tail(12)));
        }

        progress?.Report(1);
        return log.ToString();
    }

    /// <summary>
    /// Formatos de entrada aceitos: arquivos de mídia de verdade. Ficam de fora os que são listas de endereços ou de outros
    /// arquivos (HLS, DASH, concat, SDP...), que com uma extensão trocada poderiam levar o FFmpeg à rede ou a \\servidor\pasta.
    /// </summary>
    private const string InputFormats =
        "mov,mp4,m4a,3gp,3g2,mj2,matroska,webm,avi,asf,mpeg,mpegts,mpegvideo,flv,live_flv,mxf,rm,ivf,dv," +
        "h264,hevc,av1,obu,m4v,vc1,vvc,mjpeg," +
        "mp3,aac,ac3,eac3,dts,truehd,wav,w64,rf64,aiff,au,caf,flac,ogg,wv,ape,tta,amr,amrnb,amrwb,loas,latm,dsf," +
        "srt,webvtt,ass,subviewer,microdvd,gif,png_pipe,jpeg_pipe,image2,lavfi";

    /// <summary>Antes de cada "-i": só arquivos locais (nenhum protocolo de rede) e só <see cref="InputFormats"/>.</summary>
    internal static IEnumerable<string> Offline(IReadOnlyList<string> args)
    {
        foreach (var a in args)
        {
            if (a == "-i")
            {
                yield return "-protocol_whitelist";
                yield return "file";
                yield return "-format_whitelist";
                yield return InputFormats;
            }
            yield return a;
        }
    }

    /// <summary>
    /// Mensagem em português para o erro do FFmpeg, com a última linha técnica entre parênteses
    /// (o resto do registro em inglês só atrapalharia na barra de resultado).
    /// </summary>
    public static string Explain(int exitCode, string tail)
    {
        bool Has(string text) => tail.Contains(text, StringComparison.OrdinalIgnoreCase);
        var friendly =
            Has("No space left") || Has("disk full") ? "Disco cheio: não há espaço para gravar o resultado." :
            Has("Permission denied") || Has("Access is denied") ? "Sem permissão para ler o arquivo ou gravar na pasta de destino." :
            Has("No such file or directory") ? "Arquivo ou pasta não encontrado." :
            Has("does not contain any stream") || Has("matches no streams") ? "O arquivo não tem a trilha necessária (áudio ou vídeo)." :
            Has("Unknown encoder") || Has("Encoder not found") || Has("Unknown decoder") ? "Este FFmpeg não tem o codificador necessário." :
            Has("No such filter") ? "Este FFmpeg não tem um filtro necessário (ex.: zscale, para vídeo HDR)." :
            Has("moov atom not found") || Has("Invalid data found") || Has("End of file") || Has("corrupt")
                ? "O arquivo parece corrompido ou incompleto, ou o formato não é suportado." :
            $"O FFmpeg não conseguiu processar o arquivo (código {exitCode}).";

        var detail = tail.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(l => !l.StartsWith("Conversion failed", StringComparison.OrdinalIgnoreCase)
                                && !l.StartsWith("Exiting", StringComparison.OrdinalIgnoreCase)) ?? "";
        if (detail.Length > 160) detail = detail[..157] + "...";
        return detail.Length == 0 ? friendly : $"{friendly} (FFmpeg: {detail})";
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
