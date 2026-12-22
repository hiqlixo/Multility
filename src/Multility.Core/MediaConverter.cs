using System.Globalization;
using System.Text.RegularExpressions;

namespace Multility.Core;

/// <summary>Conversão de áudio e vídeo chamando o FFmpeg local (sem upload).</summary>
public static partial class MediaConverter
{
    /// <summary>
    /// Procura o ffmpeg: pasta "ffmpeg" ao lado do app, ao lado do app, variável MULTILITY_FFMPEG e PATH.
    /// </summary>
    public static string? LocateFfmpeg()
    {
        var exe = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        var env = Environment.GetEnvironmentVariable("MULTILITY_FFMPEG");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;

        var baseDir = AppContext.BaseDirectory;
        foreach (var candidate in new[] { Path.Combine(baseDir, "ffmpeg", exe), Path.Combine(baseDir, exe) })
        {
            if (File.Exists(candidate)) return candidate;
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim(), exe);
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }

    /// <summary>Monta os argumentos do FFmpeg. Público para ser testável sem executar nada.</summary>
    /// <param name="hdr">Entrada HDR: o vídeo passa por mapeamento de tons para SDR (8 bits), senão sairia desbotado.</param>
    public static IReadOnlyList<string> BuildArguments(string input, string output, OutputFormat format, ConversionOptions options,
        bool hdr = false)
    {
        var even = hdr ? Media.MediaToolRunner.HdrToSdr + "," + EvenSize : EvenSize;
        var q = options.ClampedQuality;
        var args = new List<string> { "-hide_banner", "-nostdin", "-y", "-i", input };

        if (options.StripMetadata)
        {
            args.AddRange(["-map_metadata", "-1"]);
        }

        switch (format.Id)
        {
            case "mp3":
                args.AddRange(["-vn", "-c:a", "libmp3lame", "-b:a", AudioBitrate(q)]);
                break;
            case "m4a":
                args.AddRange(["-vn", "-c:a", "aac", "-b:a", AudioBitrate(q)]);
                break;
            case "wav":
                args.AddRange(["-vn", "-c:a", "pcm_s16le"]);
                break;
            case "flac":
                args.AddRange(["-vn", "-c:a", "flac"]);
                break;
            case "ogg":
                args.AddRange(["-vn", "-c:a", "libvorbis", "-q:a", VorbisQuality(q)]);
                break;
            case "opus":
                args.AddRange(["-vn", "-c:a", "libopus", "-b:a", OpusBitrate(q)]);
                break;
            case "mp4":
            case "mov":
            case "mkv":
                // Legendas e trilhas de dados ficam de fora: legenda em imagem (Blu-ray/DVD) não vira texto e faria o FFmpeg falhar.
                // H.264/H.265 em 4:2:0 exigem largura e altura pares (gravações de tela costumam ser ímpares).
                args.AddRange(["-sn", "-dn", "-vf", even]);
                args.AddRange(["-c:v", "libx264", "-preset", "medium", "-crf", X264Crf(q).ToString(CultureInfo.InvariantCulture),
                    "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "160k"]);
                if (format.Id is "mp4" or "mov") args.AddRange(["-movflags", "+faststart"]);
                break;
            case "mp4-hevc":
                args.AddRange(["-sn", "-dn", "-vf", even]);
                args.AddRange(["-c:v", "libx265", "-preset", "medium", "-crf", (X264Crf(q) + 4).ToString(CultureInfo.InvariantCulture),
                    "-tag:v", "hvc1", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart"]);
                break;
            case "webm":
                args.AddRange(["-sn", "-dn", "-vf", even]);
                args.AddRange(["-c:v", "libvpx-vp9", "-crf", (X264Crf(q) + 10).ToString(CultureInfo.InvariantCulture), "-b:v", "0",
                    "-row-mt", "1", "-c:a", "libopus", "-b:a", "128k"]);
                break;
            case "gif-anim":
                args.AddRange(["-vf", (hdr ? Media.MediaToolRunner.HdrToSdr + "," : "") +
                    "fps=12,scale='min(720,iw)':-2:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse",
                    "-an", "-loop", "0"]);
                break;
            default:
                throw new ConversionException($"{format.Label} não é um formato de áudio/vídeo.");
        }

        args.AddRange(["-progress", "pipe:1", "-nostats", output]);
        return args;
    }

    /// <summary>Arredonda largura e altura para baixo até o par mais próximo (1px no máximo).</summary>
    internal const string EvenSize = "scale=trunc(iw/2)*2:trunc(ih/2)*2";

    // q 10..100 → CRF 35..18 (menor = melhor)
    internal static int X264Crf(int q) => (int)Math.Round(35 - (q - 10) * 17.0 / 90.0);

    // q 10..100 → 96..320 kbps
    internal static string AudioBitrate(int q) => $"{(int)Math.Round(96 + (q - 10) * 224.0 / 90.0)}k";

    internal static string OpusBitrate(int q) => $"{(int)Math.Round(48 + (q - 10) * 144.0 / 90.0)}k";

    internal static string VorbisQuality(int q) => Math.Round(q / 10.0).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Converte com o FFmpeg. Confere antes as trilhas do arquivo, para explicar em português o que falta
    /// (vídeo sem áudio para extrair, "vídeo" que só tem áudio). Em erro ou cancelamento apaga a saída.
    /// </summary>
    public static async Task ConvertAsync(string input, string output, OutputFormat format, ConversionOptions options,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        try
        {
            var info = await Media.MediaProbe.ProbeAsync(input, ct).ConfigureAwait(false);
            CheckStreams(info, format, Path.GetFileName(input));
            await Media.FfmpegRunner.RunAsync(BuildArguments(input, output, format, options, info.IsHdr), info.Duration, progress, ct)
                .ConfigureAwait(false);
        }
        catch
        {
            ConversionService.DeleteWithRetry(output);
            throw;
        }
    }

    /// <summary>Recusa, com mensagem clara, conversões que o arquivo não permite.</summary>
    public static void CheckStreams(Media.MediaInfo info, OutputFormat format, string name)
    {
        if (format.Kind == MediaKind.Audio && !info.HasAudio)
            throw new ConversionException($"{name} não tem áudio para extrair.");
        if (format.Kind == MediaKind.Video && !info.HasVideo)
            throw new ConversionException($"{name} só tem áudio. Para ele, escolha um formato de áudio.");
    }

    internal static bool TryParseDuration(string line, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        var m = DurationRegex().Match(line);
        return m.Success && TimeSpan.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out duration);
    }

    internal static bool TryParseOutTime(string line, out TimeSpan time)
    {
        time = TimeSpan.Zero;
        // out_time_us é o campo mais confiável; out_time_ms também vem em microssegundos (bug histórico do ffmpeg).
        if (line.StartsWith("out_time_us=", StringComparison.Ordinal) &&
            long.TryParse(line.AsSpan(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out var us) && us >= 0)
        {
            time = TimeSpan.FromMicroseconds(us);
            return true;
        }
        return false;
    }

    [GeneratedRegex(@"Duration:\s*(\d+:\d{2}:\d{2}(?:\.\d+)?)")]
    private static partial Regex DurationRegex();

}
