using System.Globalization;
using System.Text.RegularExpressions;

namespace Multility.Core.Media;

/// <summary>O que o FFmpeg conta sobre um arquivo de entrada.</summary>
/// <param name="Duration">Nula quando o FFmpeg não sabe (ex.: alguns fluxos sem índice).</param>
/// <param name="Width">Largura exibida (já considerando a rotação do celular); 0 = sem vídeo.</param>
/// <param name="SampleRate">Taxa de amostragem da primeira trilha de áudio; 0 = desconhecida ou sem áudio.</param>
/// <param name="IsHdr">Vídeo HDR (HLG ou PQ, como os do iPhone): ao recodificar em 8 bits precisa de mapeamento de tons.</param>
/// <param name="HasCoverArt">Tem capa embutida (imagem "attached pic" de MP3/M4A/FLAC); não conta como vídeo.</param>
public sealed record MediaInfo(TimeSpan? Duration, bool HasVideo, bool HasAudio, int Width, int Height, int SampleRate,
    bool IsHdr = false, bool HasCoverArt = false)
{
    public string Describe()
    {
        var parts = new List<string>();
        if (Duration is { } d) parts.Add(MediaTime.Format(d, fraction: d < TimeSpan.FromMinutes(1)));
        if (HasVideo && Width > 0) parts.Add($"{Width}×{Height}");
        if (!HasAudio && HasVideo) parts.Add("sem áudio");
        return string.Join(" · ", parts);
    }
}

/// <summary>Lê duração e trilhas com o próprio ffmpeg (<c>ffmpeg -i arquivo</c>), sem precisar do ffprobe.</summary>
public static partial class MediaProbe
{
    public static async Task<MediaInfo> ProbeAsync(string input, CancellationToken ct = default)
    {
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(input));
        // Sem arquivo de saída o ffmpeg só descreve a entrada e termina com código 1.
        var text = await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-i", input], ct: ct, throwOnError: false)
            .ConfigureAwait(false);
        var info = Parse(text);
        if (!info.HasAudio && !info.HasVideo)
        {
            throw new ConversionException("O FFmpeg não reconheceu áudio nem vídeo em " + Path.GetFileName(input) + ".");
        }
        return info;
    }

    /// <summary>Interpreta a descrição da entrada que o ffmpeg escreve no stderr.</summary>
    public static MediaInfo Parse(string ffmpegOutput)
    {
        TimeSpan? duration = null;
        bool hasVideo = false, hasAudio = false, isHdr = false, hasCover = false;
        int width = 0, height = 0, sampleRate = 0;
        var inVideoStream = false;

        foreach (var raw in ffmpegOutput.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("Output #", StringComparison.Ordinal)) break; // só a entrada interessa

            if (duration is null && MediaConverter.TryParseDuration(line, out var d) && d > TimeSpan.Zero) duration = d;

            var stream = StreamRegex().Match(line);
            if (stream.Success)
            {
                inVideoStream = false;
                var type = stream.Groups[1].Value;
                if (type == "Video" && line.Contains("(attached pic)", StringComparison.Ordinal)) hasCover = true;
                if (type == "Video" && !line.Contains("(attached pic)", StringComparison.Ordinal) && !hasVideo)
                {
                    hasVideo = true;
                    inVideoStream = true;
                    isHdr = line.Contains("arib-std-b67", StringComparison.Ordinal) || line.Contains("smpte2084", StringComparison.Ordinal);
                    var size = SizeRegex().Match(line);
                    if (size.Success)
                    {
                        width = int.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture);
                        height = int.Parse(size.Groups[2].Value, CultureInfo.InvariantCulture);
                    }
                }
                else if (type == "Audio" && !hasAudio)
                {
                    hasAudio = true;
                    var rate = RateRegex().Match(line);
                    if (rate.Success) sampleRate = int.Parse(rate.Groups[1].Value, CultureInfo.InvariantCulture);
                }
                continue;
            }

            // Vídeo de celular gravado em pé: "displaymatrix: rotation of -90.00 degrees".
            if (inVideoStream)
            {
                var rot = RotationRegex().Match(line);
                if (rot.Success && double.TryParse(rot.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var deg)
                    && Math.Abs(Math.Abs(deg) % 180 - 90) < 1)
                {
                    (width, height) = (height, width);
                    inVideoStream = false;
                }
            }
        }

        return new MediaInfo(duration, hasVideo, hasAudio, width, height, sampleRate, isHdr, hasCover);
    }

    [GeneratedRegex(@"^\s*Stream #\d+:\d+.*?: (Video|Audio|Subtitle|Data|Attachment):")]
    private static partial Regex StreamRegex();

    [GeneratedRegex(@"\b(\d{2,5})x(\d{2,5})\b")]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"\b(\d{4,6}) Hz\b")]
    private static partial Regex RateRegex();

    [GeneratedRegex(@"rotation of (-?\d+(?:\.\d+)?) degrees")]
    private static partial Regex RotationRegex();
}
