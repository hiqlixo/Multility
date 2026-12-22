using System.Globalization;

namespace Multility.Core.Media;

public enum TrimMode
{
    /// <summary>Copia as trilhas sem recodificar: instantâneo e sem perda, mas o vídeo começa no quadro-chave anterior.</summary>
    Fast,
    /// <summary>Recodifica: corta no quadro exato, mais lento.</summary>
    Precise,
}

public enum VideoCodec
{
    /// <summary>H.264: abre em qualquer lugar (WhatsApp, e-mail, navegadores, TVs).</summary>
    H264,
    /// <summary>H.265/HEVC: arquivo bem menor, mais lento para gerar; alguns aparelhos antigos não abrem.</summary>
    H265,
}

public enum AnimationFormat
{
    Gif,
    WebP,
}

public enum VolumeMode
{
    /// <summary>Iguala a sonoridade percebida (EBU R128) a um alvo em LUFS.</summary>
    Normalize,
    /// <summary>Aumenta ou reduz em dB, com limitador para não distorcer.</summary>
    Adjust,
}

/// <summary>Predefinição de "Comprimir vídeo".</summary>
/// <param name="ShortSide">Limite do lado menor (720 = 720p, também em vídeo em pé); 0 = manter.</param>
/// <param name="Crf">Qualidade na escala do H.264 (menor = melhor). O H.265 usa +4.</param>
public sealed record VideoPreset(string Label, int ShortSide, int Crf, int AudioKbps);

public sealed record MediaToolSettings
{
    // Aparar
    public TimeSpan TrimStart { get; init; }
    /// <summary>Fim do trecho; nulo = até o fim do arquivo. Ignorado se houver <see cref="TrimDuration"/>.</summary>
    public TimeSpan? TrimEnd { get; init; }
    public TimeSpan? TrimDuration { get; init; }
    public TrimMode TrimMode { get; init; } = TrimMode.Fast;

    // Comprimir vídeo
    public VideoCodec Codec { get; init; } = VideoCodec.H264;
    public int Crf { get; init; } = 26;
    public int MaxShortSide { get; init; } = 1080;
    public int AudioKbps { get; init; } = 128;
    /// <summary>Tamanho final desejado em MB; nulo = usar a qualidade (CRF).</summary>
    public double? TargetMegabytes { get; init; }

    // Vídeo → GIF
    public TimeSpan GifStart { get; init; }
    public TimeSpan GifDuration { get; init; } = TimeSpan.FromSeconds(5);
    public int GifFps { get; init; } = 15;
    /// <summary>Largura máxima; 0 = original.</summary>
    public int GifWidth { get; init; } = 480;
    public bool GifLoop { get; init; } = true;
    public AnimationFormat GifFormat { get; init; } = AnimationFormat.Gif;

    // Volume
    public VolumeMode VolumeMode { get; init; } = VolumeMode.Normalize;
    public double LoudnessTarget { get; init; } = -16;
    public double GainDb { get; init; } = 3;

    public string? OutputDirectory { get; init; }
}

/// <summary>Aparar, comprimir vídeo, vídeo → GIF e volume, chamando o FFmpeg local.</summary>
public static class MediaToolRunner
{
    public static readonly IReadOnlySet<string> ToolIds = new HashSet<string>
    {
        "trim-media", "compress-video", "video-to-gif", "audio-volume",
    };

    public static readonly TimeSpan MaxGifDuration = TimeSpan.FromSeconds(30);

    public static readonly IReadOnlyList<VideoPreset> Presets =
    [
        new("WhatsApp / e-mail", 720, 28, 96),
        new("Equilibrado", 1080, 26, 128),
        new("Alta qualidade", 0, 22, 128),
    ];

    /// <summary>Alvos de "Normalizar": fala (podcast, aula, ditado) e música.</summary>
    public const double SpeechLufs = -16;
    public const double MusicLufs = -14;

    private static readonly HashSet<string> FastStartContainers = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".m4v", ".mov", ".m4a", ".m4r", ".alac" };

    /// <summary>Lista vazia = nada a fazer (a compressão não deixaria o vídeo ao menos 3% menor).</summary>
    public static async Task<IReadOnlyList<string>> RunAsync(string toolId, string input, MediaToolSettings s,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!ToolIds.Contains(toolId)) throw new ArgumentException($"Ferramenta desconhecida: {toolId}", nameof(toolId));
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(input));
        if (s.OutputDirectory is { } dir) Directory.CreateDirectory(dir);

        var info = await MediaProbe.ProbeAsync(input, ct).ConfigureAwait(false);
        var plan = toolId switch
        {
            "trim-media" => PlanTrim(input, info, s),
            "compress-video" => PlanCompress(input, info, s),
            "video-to-gif" => PlanGif(input, info, s),
            _ => PlanVolume(input, info, s),
        };

        var output = OutputPaths.WithSuffix(input, plan.Suffix, plan.Extension, s.OutputDirectory);
        var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!,
            "." + Guid.NewGuid().ToString("N") + ".tmp" + plan.Extension);
        try
        {
            await FfmpegRunner.RunAsync(plan.Arguments(temp), plan.OutputDuration, progress, ct).ConfigureAwait(false);
            if (!File.Exists(temp) || new FileInfo(temp).Length == 0)
            {
                throw new ConversionException("O FFmpeg não gerou o arquivo de saída.");
            }

            if (toolId == "compress-video" && new FileInfo(temp).Length > new FileInfo(input).Length * 0.97) return [];

            File.Move(temp, output, overwrite: false);
            return [output];
        }
        finally
        {
            for (var attempt = 0; attempt < 5 && File.Exists(temp); attempt++)
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
            }
        }
    }

    /// <summary>Plano de execução: nome da saída e argumentos (com o caminho temporário no fim).</summary>
    public sealed record Plan(string Suffix, string Extension, TimeSpan? OutputDuration, Func<string, IReadOnlyList<string>> Arguments);

    // ---- Aparar ----

    /// <summary>Calcula o trecho (início, duração) e valida contra a duração do arquivo, quando conhecida.</summary>
    public static (TimeSpan Start, TimeSpan? Length) ResolveTrim(MediaToolSettings s, TimeSpan? fileDuration)
    {
        var start = s.TrimStart < TimeSpan.Zero ? TimeSpan.Zero : s.TrimStart;
        TimeSpan? length = s.TrimDuration ?? (s.TrimEnd is { } end ? end - start : null);

        if (length is { } l && l <= TimeSpan.Zero)
        {
            throw new ConversionException(s.TrimDuration is null
                ? "O fim precisa ser depois do início."
                : "A duração precisa ser maior que zero.");
        }
        if (fileDuration is { } total)
        {
            if (start >= total)
            {
                throw new ConversionException(
                    $"O início ({MediaTime.Format(start, true)}) passa da duração do arquivo ({MediaTime.Format(total, true)}).");
            }
            if (length is { } len && start + len >= total) length = null; // até o fim
            if (start == TimeSpan.Zero && length is null) throw new ConversionException("O trecho escolhido é o arquivo inteiro.");
        }
        else if (start == TimeSpan.Zero && length is null)
        {
            throw new ConversionException("Informe o início ou o fim do trecho.");
        }
        return (start, length);
    }

    public static Plan PlanTrim(string input, MediaInfo info, MediaToolSettings s)
    {
        var (start, length) = ResolveTrim(s, info.Duration);
        var outDuration = length ?? (info.Duration is { } d ? d - start : null);
        var ext = Path.GetExtension(input).ToLowerInvariant();

        if (s.TrimMode == TrimMode.Fast)
        {
            return new Plan("_aparado", ext, outDuration, temp =>
            {
                var a = Head(start, length, input);
                a.AddRange(["-map", "0:v?", "-map", "0:a?", "-c", "copy", "-avoid_negative_ts", "make_zero"]);
                // .m4r (toque de iPhone) e .alac são MP4 por dentro, mas o FFmpeg não escolhe o contêiner por essas extensões.
                if (ext is ".m4r" or ".alac") a.AddRange(["-f", "ipod"]);
                if (FastStartContainers.Contains(ext)) a.AddRange(["-movflags", "+faststart"]);
                return Tail(a, temp);
            });
        }

        if (info.HasVideo)
        {
            var outExt = ext is ".mp4" or ".m4v" or ".mov" or ".mkv" ? ext : ".mp4";
            return new Plan("_aparado", outExt, outDuration, temp =>
            {
                var a = Head(start, length, input);
                a.AddRange(["-map", "0:v:0", "-map", "0:a?", "-vf", WithHdr(info, MediaConverter.EvenSize), "-c:v", "libx264", "-preset", "medium", "-crf", "18",
                    "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k"]);
                if (outExt != ".mkv") a.AddRange(["-movflags", "+faststart"]);
                return Tail(a, temp);
            });
        }

        var audio = AudioOutputFor(ext);
        return new Plan("_aparado", audio.Extension, outDuration, temp =>
        {
            var a = Head(start, length, input);
            AddAudioOnlyMaps(a, audio);
            a.AddRange(audio.Codec);
            return Tail(a, temp);
        });
    }

    // ---- Comprimir vídeo ----

    /// <summary>Bitrate de vídeo (kbps) para o arquivo caber em <paramref name="megabytes"/> MB, já descontando o áudio.</summary>
    public static int TargetVideoKbps(double megabytes, TimeSpan duration, int audioKbps)
    {
        // 1 MB = 1024 × 1024 bytes (como o Explorer mostra); 6% de folga para o contêiner e a variação do encoder.
        var totalKbps = megabytes * 1024 * 1024 * 8 / 1000 * 0.94 / Math.Max(0.1, duration.TotalSeconds);
        return (int)Math.Floor(totalKbps - audioKbps);
    }

    /// <summary>
    /// HDR (HLG/PQ, padrão nos iPhones) para SDR BT.709 em 8 bits. Sem isto, converter para yuv420p só corta
    /// os bits e o vídeo sai desbotado e acinzentado. Usa o zscale (libzimg), presente no build do FFmpeg embutido.
    /// </summary>
    public const string HdrToSdr =
        "zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv,format=yuv420p";

    private static string WithHdr(MediaInfo info, string filter) => info.IsHdr ? HdrToSdr + "," + filter : filter;

    /// <summary>Filtro de escala que limita o lado menor (vídeo em pé também) sem nunca ampliar, sempre com medidas pares.</summary>
    public static string ScaleFilter(int maxShortSide) => maxShortSide <= 0
        ? "scale=trunc(iw/2)*2:trunc(ih/2)*2"
        : $"scale='if(gte(iw,ih),-2,trunc(min({maxShortSide},iw)/2)*2)':'if(gte(iw,ih),trunc(min({maxShortSide},ih)/2)*2,-2)'" +
          ":flags=lanczos";

    public static Plan PlanCompress(string input, MediaInfo info, MediaToolSettings s)
    {
        if (!info.HasVideo) throw new ConversionException("O arquivo não tem vídeo. Para áudio, use Converter áudio/vídeo.");

        int? videoKbps = null;
        var audioKbps = Math.Clamp(s.AudioKbps, 64, 192);
        if (s.TargetMegabytes is { } mb)
        {
            if (mb <= 0) throw new ConversionException("Informe um tamanho-alvo maior que zero.");
            var duration = info.Duration ?? throw new ConversionException(
                "Não foi possível ler a duração do vídeo para calcular o tamanho-alvo. Use a qualidade.");
            if (!info.HasAudio) audioKbps = 0;
            var kbps = TargetVideoKbps(mb, duration, audioKbps);
            if (kbps < 150)
            {
                var minimum = Math.Ceiling((150 + audioKbps) * duration.TotalSeconds * 1000 / 8 / 0.94 / 1024 / 1024);
                throw new ConversionException(
                    $"{mb.ToString("0.#", CultureInfo.GetCultureInfo("pt-BR"))} MB é pouco para {MediaTime.Format(duration)} de vídeo. " +
                    $"Tente pelo menos {minimum:0} MB.");
            }
            videoKbps = kbps;
        }

        return new Plan("_comprimido", ".mp4", info.Duration, temp =>
        {
            var a = new List<string> { "-hide_banner", "-nostdin", "-y", "-i", input, "-map", "0:v:0", "-map", "0:a:0?",
                "-vf", WithHdr(info, ScaleFilter(s.MaxShortSide)) };
            if (s.Codec == VideoCodec.H265)
            {
                a.AddRange(["-c:v", "libx265", "-preset", "medium", "-tag:v", "hvc1", "-x265-params", "log-level=error"]);
            }
            else
            {
                a.AddRange(["-c:v", "libx264", "-preset", "medium"]);
            }

            if (videoKbps is { } v)
            {
                var k = v.ToString(CultureInfo.InvariantCulture);
                a.AddRange(["-b:v", k + "k", "-maxrate", k + "k", "-bufsize", (v * 2).ToString(CultureInfo.InvariantCulture) + "k"]);
            }
            else
            {
                var crf = Math.Clamp(s.Crf, 16, 40) + (s.Codec == VideoCodec.H265 ? 4 : 0);
                a.AddRange(["-crf", crf.ToString(CultureInfo.InvariantCulture)]);
            }

            a.AddRange(["-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", $"{Math.Max(audioKbps, 64)}k", "-movflags", "+faststart"]);
            return Tail(a, temp);
        });
    }

    // ---- Vídeo → GIF ----

    public static Plan PlanGif(string input, MediaInfo info, MediaToolSettings s)
    {
        if (!info.HasVideo) throw new ConversionException("O arquivo não tem vídeo.");
        var start = s.GifStart < TimeSpan.Zero ? TimeSpan.Zero : s.GifStart;
        var length = s.GifDuration <= TimeSpan.Zero ? TimeSpan.FromSeconds(5) : s.GifDuration;
        if (length > MaxGifDuration) length = MaxGifDuration;
        if (info.Duration is { } total)
        {
            if (start >= total)
            {
                throw new ConversionException(
                    $"O início ({MediaTime.Format(start, true)}) passa da duração do vídeo ({MediaTime.Format(total, true)}).");
            }
            if (start + length > total) length = total - start;
        }

        var fps = Math.Clamp(s.GifFps, 1, 50).ToString(CultureInfo.InvariantCulture);
        var scale = s.GifWidth > 0 ? $",scale='min({s.GifWidth},iw)':-2:flags=lanczos" : "";
        var webp = s.GifFormat == AnimationFormat.WebP;
        var tone = info.IsHdr ? HdrToSdr + "," : "";
        var graph = webp
            ? $"[0:v]{tone}fps={fps}{scale}[out]"
            : $"[0:v]{tone}fps={fps}{scale},split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=5[out]";

        return new Plan("", webp ? ".webp" : ".gif", length, temp =>
        {
            var a = new List<string> { "-hide_banner", "-nostdin", "-y" };
            if (start > TimeSpan.Zero) a.AddRange(["-ss", MediaTime.ToArgument(start)]);
            a.AddRange(["-t", MediaTime.ToArgument(length), "-i", input, "-filter_complex", graph, "-map", "[out]", "-an"]);
            if (webp) a.AddRange(["-c:v", "libwebp_anim", "-lossless", "0", "-quality", "75"]);
            // GIF: 0 = repetir sempre, -1 = tocar uma vez. WebP: 0 = sempre, 1 = uma vez.
            a.AddRange(["-loop", s.GifLoop ? "0" : webp ? "1" : "-1"]);
            return Tail(a, temp);
        });
    }

    // ---- Volume ----

    public static string VolumeFilter(MediaToolSettings s) => s.VolumeMode == VolumeMode.Normalize
        ? $"loudnorm=I={Num(Math.Clamp(s.LoudnessTarget, -30, -10))}:TP={(s.LoudnessTarget > -15 ? "-1" : "-1.5")}:LRA=11"
        : $"volume={Num(Math.Clamp(s.GainDb, -20, 20))}dB" + (s.GainDb > 0 ? ",alimiter=limit=0.891:level=0:latency=1" : "");

    public static Plan PlanVolume(string input, MediaInfo info, MediaToolSettings s)
    {
        if (!info.HasAudio) throw new ConversionException("O arquivo não tem trilha de áudio.");
        if (s.VolumeMode == VolumeMode.Adjust && Math.Abs(s.GainDb) < 0.05) throw new ConversionException("Escolha um ajuste diferente de 0 dB.");

        var suffix = s.VolumeMode == VolumeMode.Normalize ? "_normalizado" : "_volume";
        var ext = Path.GetExtension(input).ToLowerInvariant();
        var filter = VolumeFilter(s);
        // O loudnorm trabalha a 192 kHz: volta para a taxa original (ou 48 kHz).
        var rate = info.SampleRate is >= 8000 and <= 96000 ? info.SampleRate : 48000;

        if (info.HasVideo)
        {
            var outExt = ext is ".mp4" or ".m4v" or ".mov" or ".mkv" or ".webm" ? ext : ".mkv";
            return new Plan(suffix, outExt, info.Duration, temp =>
            {
                var a = new List<string> { "-hide_banner", "-nostdin", "-y", "-i", input, "-map", "0:v?", "-map", "0:a",
                    "-c:v", "copy", "-af", filter };
                if (outExt == ".webm") a.AddRange(["-c:a", "libopus", "-b:a", "128k", "-ar", "48000"]);
                else a.AddRange(["-c:a", "aac", "-b:a", "192k", "-ar", Num(rate)]);
                if (FastStartContainers.Contains(outExt)) a.AddRange(["-movflags", "+faststart"]);
                return Tail(a, temp);
            });
        }

        var audio = AudioOutputFor(ext);
        return new Plan(suffix, audio.Extension, info.Duration, temp =>
        {
            var a = new List<string> { "-hide_banner", "-nostdin", "-y", "-i", input };
            AddAudioOnlyMaps(a, audio);
            a.AddRange(["-af", filter]);
            a.AddRange(audio.Codec);
            if (audio.Extension != ".opus") a.AddRange(["-ar", Num(rate)]);
            return Tail(a, temp);
        });
    }

    // ---- Comum ----

    /// <param name="KeepCover">O contêiner guarda capa (imagem anexada) e ela é copiada.</param>
    public sealed record AudioOutput(string Extension, string[] Codec, bool KeepCover);

    /// <summary>Formato de saída ao recodificar um áudio: o mesmo da entrada quando dá; senão M4A (AAC).</summary>
    public static AudioOutput AudioOutputFor(string extension) => extension.ToLowerInvariant() switch
    {
        ".mp3" => new(".mp3", ["-c:a", "libmp3lame", "-b:a", "192k"], true),
        ".flac" => new(".flac", ["-c:a", "flac"], true),
        ".wav" => new(".wav", ["-c:a", "pcm_s16le"], false),
        ".aiff" or ".aif" => new(".aiff", ["-c:a", "pcm_s16be"], false),
        ".ogg" or ".oga" => new(".ogg", ["-c:a", "libvorbis", "-q:a", "6"], false),
        ".opus" => new(".opus", ["-c:a", "libopus", "-b:a", "128k"], false),
        _ => new(".m4a", ["-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart"], true),
    };

    private static void AddAudioOnlyMaps(List<string> a, AudioOutput audio)
    {
        a.AddRange(["-map", "0:a:0"]);
        if (audio.KeepCover) a.AddRange(["-map", "0:v?", "-c:v", "copy"]);
        else a.Add("-vn");
    }

    private static List<string> Head(TimeSpan start, TimeSpan? length, string input)
    {
        var a = new List<string> { "-hide_banner", "-nostdin", "-y" };
        if (start > TimeSpan.Zero) a.AddRange(["-ss", MediaTime.ToArgument(start)]);
        if (length is { } l) a.AddRange(["-t", MediaTime.ToArgument(l)]);
        a.AddRange(["-i", input]);
        return a;
    }

    private static IReadOnlyList<string> Tail(List<string> a, string output)
    {
        a.AddRange(["-progress", "pipe:1", "-nostats", output]);
        return a;
    }

    private static string Num(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
