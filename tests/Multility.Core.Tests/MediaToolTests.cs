using Multility.Core.Media;

namespace Multility.Core.Tests;

public class MediaTimeTests
{
    [Theory]
    [InlineData("83", 83.0)]
    [InlineData("83,5", 83.5)]
    [InlineData("83.5", 83.5)]
    [InlineData("1:23", 83.0)]
    [InlineData("1:23,5", 83.5)]
    [InlineData("01:02:03", 3723.0)]
    [InlineData("0:00:04", 4.0)]
    [InlineData(" 90:00 ", 5400.0)]
    public void Parses_what_people_type(string text, double seconds)
    {
        Assert.True(MediaTime.TryParse(text, out var t));
        Assert.Equal(seconds, t!.Value.TotalSeconds, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Empty_is_valid_and_null(string? text)
    {
        Assert.True(MediaTime.TryParse(text, out var t));
        Assert.Null(t);
    }

    [Theory]
    [InlineData("1:75")]
    [InlineData("1:60:00")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("1:2:3:4")]
    [InlineData("1,5:00")]
    public void Rejects_invalid_times(string text) => Assert.False(MediaTime.TryParse(text, out _));

    [Fact]
    public void Formats_like_a_player()
    {
        Assert.Equal("0:04", MediaTime.Format(TimeSpan.FromSeconds(4)));
        Assert.Equal("1:23", MediaTime.Format(TimeSpan.FromSeconds(83)));
        Assert.Equal("1:02:03", MediaTime.Format(TimeSpan.FromSeconds(3723)));
        Assert.Equal("1:23,5", MediaTime.Format(TimeSpan.FromSeconds(83.5), fraction: true));
        Assert.Equal("1:23", MediaTime.Format(TimeSpan.FromSeconds(83), fraction: true));
        Assert.Equal("83.5", MediaTime.ToArgument(TimeSpan.FromSeconds(83.5)));
    }
}

public class MediaProbeParseTests
{
    private const string PhoneVideo = """
        Input #0, mov,mp4,m4a,3gp,3g2,mj2, from 'IMG_0001.MOV':
          Metadata:
            major_brand     : qt
          Duration: 00:01:23.50, start: 0.000000, bitrate: 8000 kb/s
          Stream #0:0[0x1](und): Video: hevc (Main) (hvc1 / 0x31637668), yuv420p(tv, bt709), 1920x1080, 7000 kb/s, 30 fps (default)
            Metadata:
              handler_name    : Core Media Video
            Side data:
              displaymatrix: rotation of -90.00 degrees
          Stream #0:1[0x2](und): Audio: aac (LC) (mp4a / 0x6134706D), 44100 Hz, stereo, fltp, 96 kb/s (default)
          Stream #0:2[0x3](und): Data: none (mebx / 0x7862656D), 0 kb/s (default)
        At least one output file must be specified
        """;

    [Fact]
    public void Reads_duration_size_rotation_and_audio()
    {
        var info = MediaProbe.Parse(PhoneVideo);
        Assert.Equal(TimeSpan.FromSeconds(83.5), info.Duration);
        Assert.True(info.HasVideo);
        Assert.True(info.HasAudio);
        Assert.Equal((1080, 1920), (info.Width, info.Height)); // em pé
        Assert.Equal(44100, info.SampleRate);
        Assert.Equal("1:23 · 1080×1920", info.Describe());
    }

    [Fact]
    public void Cover_art_is_not_video()
    {
        var info = MediaProbe.Parse("""
              Duration: 00:00:02.04, start: 0.025057, bitrate: 66 kb/s
              Stream #0:0: Audio: mp3, 48000 Hz, mono, fltp, 64 kb/s
              Stream #0:1: Video: mjpeg (Baseline), yuvj420p(pc), 64x64 [SAR 1:1 DAR 1:1], 90k tbr, 90k tbn (attached pic)
            """);
        Assert.False(info.HasVideo);
        Assert.True(info.HasAudio);
        Assert.Equal(48000, info.SampleRate);
        Assert.Equal("0:02", info.Describe());
    }

    [Fact]
    public void Detects_hdr_from_iphone()
    {
        var hdr = MediaProbe.Parse(PhoneVideo.Replace("yuv420p(tv, bt709)", "yuv420p10le(tv, bt2020nc/bt2020/arib-std-b67)"));
        Assert.True(hdr.IsHdr);
        Assert.False(MediaProbe.Parse(PhoneVideo).IsHdr);
    }

    [Fact]
    public void Unknown_duration_is_null() =>
        Assert.Null(MediaProbe.Parse("  Duration: N/A, start: 0.000000, bitrate: N/A\n  Stream #0:0: Audio: pcm_s16le, 8000 Hz").Duration);
}

public class MediaToolArgumentTests
{
    private static readonly MediaInfo Video = new(TimeSpan.FromSeconds(60), true, true, 1920, 1080, 48000);
    private static readonly MediaInfo Audio = new(TimeSpan.FromSeconds(60), false, true, 0, 0, 44100);

    [Fact]
    public void Trim_accepts_end_or_duration_and_validates()
    {
        var s = new MediaToolSettings { TrimStart = TimeSpan.FromSeconds(10), TrimEnd = TimeSpan.FromSeconds(25) };
        Assert.Equal((TimeSpan.FromSeconds(10), (TimeSpan?)TimeSpan.FromSeconds(15)), MediaToolRunner.ResolveTrim(s, Video.Duration));

        s = s with { TrimDuration = TimeSpan.FromSeconds(5) };
        Assert.Equal(TimeSpan.FromSeconds(5), MediaToolRunner.ResolveTrim(s, Video.Duration).Length);

        // Fim depois do fim do arquivo = até o fim.
        s = new MediaToolSettings { TrimStart = TimeSpan.FromSeconds(50), TrimEnd = TimeSpan.FromSeconds(90) };
        Assert.Null(MediaToolRunner.ResolveTrim(s, Video.Duration).Length);

        Assert.Throws<ConversionException>(() => MediaToolRunner.ResolveTrim(
            new MediaToolSettings { TrimStart = TimeSpan.FromSeconds(20), TrimEnd = TimeSpan.FromSeconds(10) }, Video.Duration));
        Assert.Throws<ConversionException>(() => MediaToolRunner.ResolveTrim(
            new MediaToolSettings { TrimStart = TimeSpan.FromSeconds(61) }, Video.Duration));
        Assert.Throws<ConversionException>(() => MediaToolRunner.ResolveTrim(new MediaToolSettings(), Video.Duration));
    }

    [Fact]
    public void Fast_trim_copies_and_precise_trim_reencodes()
    {
        var fast = MediaToolRunner.PlanTrim("C:\\v\\aula.mov",
            Video, new MediaToolSettings { TrimStart = TimeSpan.FromSeconds(33.5), TrimEnd = TimeSpan.FromSeconds(40) });
        var args = fast.Arguments("saida.mov");
        Assert.Equal((".mov", "_aparado"), (fast.Extension, fast.Suffix));
        Assert.Equal(["-ss", "33.5", "-t", "6.5", "-i"], args.Skip(3).Take(5));
        Assert.Contains("copy", args);
        Assert.Equal(TimeSpan.FromSeconds(6.5), fast.OutputDuration);

        var precise = MediaToolRunner.PlanTrim("C:\\v\\clip.avi",
            Video, new MediaToolSettings { TrimEnd = TimeSpan.FromSeconds(10), TrimMode = TrimMode.Precise });
        Assert.Equal(".mp4", precise.Extension);
        Assert.Contains("libx264", precise.Arguments("x.mp4"));
        Assert.DoesNotContain("-ss", precise.Arguments("x.mp4"));

        var audio = MediaToolRunner.PlanTrim("ditado.wma", Audio,
            new MediaToolSettings { TrimStart = TimeSpan.FromSeconds(1), TrimMode = TrimMode.Precise });
        Assert.Equal(".m4a", audio.Extension);
        Assert.Equal(TimeSpan.FromSeconds(59), audio.OutputDuration);
    }

    [Fact]
    public void Compress_uses_crf_resolution_limit_and_faststart()
    {
        var plan = MediaToolRunner.PlanCompress("v.mov", Video, new MediaToolSettings { Crf = 28, MaxShortSide = 720, AudioKbps = 96 });
        var args = plan.Arguments("out.mp4");
        Assert.Equal((".mp4", "_comprimido"), (plan.Extension, plan.Suffix));
        Assert.Contains("libx264", args);
        Assert.Equal("28", args[args.ToList().IndexOf("-crf") + 1]);
        Assert.Contains("+faststart", args);
        Assert.Contains("96k", args);
        Assert.Contains(args, a => a.Contains("min(720,ih)"));

        var hevc = MediaToolRunner.PlanCompress("v.mov", Video, new MediaToolSettings { Crf = 26, Codec = VideoCodec.H265 })
            .Arguments("out.mp4");
        Assert.Contains("libx265", hevc);
        Assert.Contains("hvc1", hevc);
        Assert.Equal("30", hevc[hevc.ToList().IndexOf("-crf") + 1]);
    }

    [Fact]
    public void Compress_to_target_size_computes_bitrate()
    {
        // 16 MB em 60 s com áudio de 128 kbps: ~2,1 Mbps de vídeo.
        var kbps = MediaToolRunner.TargetVideoKbps(16, TimeSpan.FromSeconds(60), 128);
        Assert.InRange(kbps, 1900, 2100);

        var args = MediaToolRunner.PlanCompress("v.mp4", Video, new MediaToolSettings { TargetMegabytes = 16 }).Arguments("o.mp4");
        Assert.Contains("-b:v", args);
        Assert.Contains("-maxrate", args);
        Assert.DoesNotContain("-crf", args);

        var tooSmall = Assert.Throws<ConversionException>(() =>
            MediaToolRunner.PlanCompress("v.mp4", Video, new MediaToolSettings { TargetMegabytes = 0.5 }));
        Assert.Contains("Tente pelo menos", tooSmall.Message);
    }

    [Fact]
    public void Gif_uses_palette_in_one_pass_and_limits_duration()
    {
        var plan = MediaToolRunner.PlanGif("v.mp4", Video,
            new MediaToolSettings { GifStart = TimeSpan.FromSeconds(50), GifDuration = TimeSpan.FromSeconds(20), GifFps = 10, GifWidth = 320 });
        var args = plan.Arguments("o.gif");
        Assert.Equal((".gif", ""), (plan.Extension, plan.Suffix));
        Assert.Equal(TimeSpan.FromSeconds(10), plan.OutputDuration); // cortado no fim do vídeo
        var graph = args[args.ToList().IndexOf("-filter_complex") + 1];
        Assert.Contains("fps=10", graph);
        Assert.Contains("min(320,iw)", graph);
        Assert.Contains("palettegen=stats_mode=diff", graph);
        Assert.Contains("paletteuse=dither=bayer:bayer_scale=5", graph);
        Assert.Equal("0", args[args.ToList().IndexOf("-loop") + 1]);

        var webp = MediaToolRunner.PlanGif("v.mp4", Video,
            new MediaToolSettings { GifDuration = TimeSpan.FromMinutes(5), GifFormat = AnimationFormat.WebP, GifLoop = false });
        Assert.Equal(".webp", webp.Extension);
        Assert.Equal(MediaToolRunner.MaxGifDuration, webp.OutputDuration);
        Assert.Contains("libwebp_anim", webp.Arguments("o.webp"));
    }

    [Fact]
    public void Volume_filters()
    {
        Assert.Equal("loudnorm=I=-16:TP=-1.5:LRA=11", MediaToolRunner.VolumeFilter(new MediaToolSettings()));
        Assert.Equal("loudnorm=I=-14:TP=-1:LRA=11", MediaToolRunner.VolumeFilter(new MediaToolSettings { LoudnessTarget = -14 }));
        Assert.Equal("volume=6dB,alimiter=limit=0.891:level=0:latency=1",
            MediaToolRunner.VolumeFilter(new MediaToolSettings { VolumeMode = VolumeMode.Adjust, GainDb = 6 }));
        Assert.Equal("volume=-3.5dB", MediaToolRunner.VolumeFilter(new MediaToolSettings { VolumeMode = VolumeMode.Adjust, GainDb = -3.5 }));

        var video = MediaToolRunner.PlanVolume("aula.mp4", Video, new MediaToolSettings()).Arguments("o.mp4");
        Assert.Equal(["-c:v", "copy"], video.SkipWhile(a => a != "-c:v").Take(2));
        Assert.Contains("48000", video);

        var mp3 = MediaToolRunner.PlanVolume("musica.mp3", Audio, new MediaToolSettings { VolumeMode = VolumeMode.Adjust, GainDb = 3 });
        Assert.Equal((".mp3", "_volume"), (mp3.Extension, mp3.Suffix));
        Assert.Contains("44100", mp3.Arguments("o.mp3"));
        Assert.Equal("_normalizado", MediaToolRunner.PlanVolume("a.wav", Audio, new MediaToolSettings()).Suffix);
    }
}

/// <summary>Gera clipes curtos com o ffmpeg local; sem ffmpeg os testes de execução não fazem nada.</summary>
public sealed class MediaSamples : IDisposable
{
    public string? Ffmpeg { get; } = MediaConverter.LocateFfmpeg();
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "multility-media-" + Guid.NewGuid().ToString("N"));
    public string Video => Path.Combine(Dir, "clipe.mp4");
    public string Heavy => Path.Combine(Dir, "pesado.mp4");
    public string Tone => Path.Combine(Dir, "tom.wav");

    public MediaSamples()
    {
        Directory.CreateDirectory(Dir);
        if (Ffmpeg is null) return;
        Make("-f", "lavfi", "-i", "testsrc2=size=320x240:rate=25:duration=2", "-f", "lavfi", "-i", "sine=frequency=440:duration=2",
            "-c:v", "libx264", "-preset", "ultrafast", "-crf", "30", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "64k", "-shortest", Video);
        // Quase sem compressão, para "Comprimir vídeo" ter o que reduzir.
        Make("-f", "lavfi", "-i", "testsrc2=size=640x360:rate=25:duration=2", "-f", "lavfi", "-i", "sine=frequency=330:duration=2",
            "-c:v", "libx264", "-preset", "ultrafast", "-crf", "4", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest", Heavy);
        Make("-f", "lavfi", "-i", "sine=frequency=440:duration=2", "-af", "volume=-20dB", Tone);
    }

    private void Make(params string[] args)
    {
        using var p = System.Diagnostics.Process.Start(Ffmpeg!, new[] { "-hide_banner", "-loglevel", "error", "-y" }.Concat(args))!;
        p.WaitForExit();
    }

    public void Dispose()
    {
        try { Directory.Delete(Dir, recursive: true); } catch (IOException) { }
    }
}

public class MediaToolRunTests(MediaSamples samples) : IClassFixture<MediaSamples>
{
    private sealed class SyncProgress : IProgress<double>
    {
        public List<double> Values { get; } = [];
        public void Report(double value) { lock (Values) Values.Add(value); }
    }

    private static async Task<MediaInfo> Probe(string path) => await MediaProbe.ProbeAsync(path);

    [Fact]
    public async Task Probe_reads_generated_clip()
    {
        if (samples.Ffmpeg is null) return;
        var info = await Probe(samples.Video);
        Assert.True(info.HasVideo && info.HasAudio);
        Assert.Equal((320, 240), (info.Width, info.Height));
        Assert.InRange(info.Duration!.Value.TotalSeconds, 1.9, 2.2);
    }

    [Theory]
    [InlineData(TrimMode.Fast)]
    [InlineData(TrimMode.Precise)]
    public async Task Trims_video(TrimMode mode)
    {
        if (samples.Ffmpeg is null) return;
        var progress = new SyncProgress();
        var outputs = await MediaToolRunner.RunAsync("trim-media", samples.Video,
            new MediaToolSettings { TrimStart = TimeSpan.FromSeconds(0.5), TrimEnd = TimeSpan.FromSeconds(1.5), TrimMode = mode }, progress);
        var output = Assert.Single(outputs);
        try
        {
            Assert.StartsWith("clipe_aparado", Path.GetFileName(output));
            var info = await Probe(output);
            Assert.True(info.HasVideo);
            Assert.InRange(info.Duration!.Value.TotalSeconds, 0.8, 1.6);
            Assert.Equal(1, progress.Values[^1]);
        }
        finally { File.Delete(output); }
    }

    [Fact]
    public async Task Trims_audio_precisely()
    {
        if (samples.Ffmpeg is null) return;
        var output = Assert.Single(await MediaToolRunner.RunAsync("trim-media", samples.Tone,
            new MediaToolSettings { TrimStart = TimeSpan.FromSeconds(1), TrimMode = TrimMode.Precise }));
        try
        {
            Assert.EndsWith("tom_aparado.wav", output);
            Assert.InRange((await Probe(output)).Duration!.Value.TotalSeconds, 0.95, 1.05);
        }
        finally { File.Delete(output); }
    }

    [Fact]
    public async Task Compresses_heavy_video_and_skips_small_one()
    {
        if (samples.Ffmpeg is null) return;
        var s = new MediaToolSettings { Crf = 30, MaxShortSide = 240 };
        var output = Assert.Single(await MediaToolRunner.RunAsync("compress-video", samples.Heavy, s));
        try
        {
            Assert.EndsWith("pesado_comprimido.mp4", output);
            Assert.True(new FileInfo(output).Length < new FileInfo(samples.Heavy).Length * 0.97);
            var info = await Probe(output);
            Assert.Equal((426, 240), (info.Width, info.Height));
        }
        finally { File.Delete(output); }

        // Um vídeo já pequeno não fica 3% menor com qualidade alta: nada é criado.
        var none = await MediaToolRunner.RunAsync("compress-video", samples.Video,
            new MediaToolSettings { Crf = 16, MaxShortSide = 0 });
        Assert.Empty(none);
        Assert.Empty(Directory.GetFiles(samples.Dir, "*.tmp*"));
        Assert.Empty(Directory.GetFiles(samples.Dir, "clipe_comprimido*"));
    }

    [Fact]
    public async Task Hdr_video_is_tone_mapped_to_sdr()
    {
        if (samples.Ffmpeg is null) return;
        // Clipe HLG 10 bits como os do iPhone (marcado bt2020/arib-std-b67), com nome acentuado.
        var hlg = Path.Combine(samples.Dir, "vídeo hdr.mp4");
        using (var p = System.Diagnostics.Process.Start(samples.Ffmpeg, ["-hide_banner", "-loglevel", "error", "-y", "-f", "lavfi",
                   "-i", "testsrc2=size=320x240:rate=10:duration=1", "-c:v", "libx265", "-preset", "ultrafast", "-pix_fmt", "yuv420p10le",
                   "-x265-params", "log-level=error", "-color_primaries", "bt2020", "-color_trc", "arib-std-b67",
                   "-colorspace", "bt2020nc", hlg])!)
        {
            await p.WaitForExitAsync();
        }
        var source = await Probe(hlg);
        if (!source.IsHdr) return; // ffmpeg local sem libx265 10 bits

        var output = Assert.Single(await MediaToolRunner.RunAsync("compress-video", hlg, new MediaToolSettings { Crf = 40 }));
        try
        {
            var text = await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-i", output], throwOnError: false);
            Assert.False(MediaProbe.Parse(text).IsHdr);
            Assert.Contains("yuv420p(", text);
        }
        finally { File.Delete(output); File.Delete(hlg); }
    }

    [Theory]
    [InlineData(AnimationFormat.Gif, ".gif")]
    [InlineData(AnimationFormat.WebP, ".webp")]
    public async Task Makes_animation(AnimationFormat format, string ext)
    {
        if (samples.Ffmpeg is null) return;
        var output = Assert.Single(await MediaToolRunner.RunAsync("video-to-gif", samples.Video,
            new MediaToolSettings { GifStart = TimeSpan.FromSeconds(0.5), GifDuration = TimeSpan.FromSeconds(1), GifFps = 10, GifWidth = 160, GifFormat = format }));
        try
        {
            Assert.Equal("clipe" + ext, Path.GetFileName(output));
            Assert.True(new FileInfo(output).Length > 1000);
            if (format == AnimationFormat.Gif) Assert.Equal((160, 120), ((await Probe(output)).Width, (await Probe(output)).Height));
        }
        finally { File.Delete(output); }
    }

    [Fact]
    public async Task Normalizes_quiet_audio()
    {
        if (samples.Ffmpeg is null) return;
        var output = Assert.Single(await MediaToolRunner.RunAsync("audio-volume", samples.Tone, new MediaToolSettings()));
        try
        {
            Assert.EndsWith("tom_normalizado.wav", output);
            var info = await Probe(output);
            Assert.Equal(44100, info.SampleRate); // não fica nos 192 kHz do loudnorm
            Assert.True(await MeanVolume(output) > await MeanVolume(samples.Tone) + 6);
        }
        finally { File.Delete(output); }
    }

    [Fact]
    public async Task Adjusts_video_volume_copying_the_picture()
    {
        if (samples.Ffmpeg is null) return;
        var output = Assert.Single(await MediaToolRunner.RunAsync("audio-volume", samples.Video,
            new MediaToolSettings { VolumeMode = VolumeMode.Adjust, GainDb = -10 }));
        try
        {
            Assert.EndsWith("clipe_volume.mp4", output);
            var info = await Probe(output);
            Assert.True(info.HasVideo && info.HasAudio);
            Assert.True(await MeanVolume(output) < await MeanVolume(samples.Video) - 6);
        }
        finally { File.Delete(output); }
    }

    [Fact]
    public async Task Cancel_kills_ffmpeg_and_leaves_nothing()
    {
        if (samples.Ffmpeg is null) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        var s = new MediaToolSettings { Codec = VideoCodec.H265, Crf = 20, MaxShortSide = 0 };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            // Repete até o cancelamento pegar o FFmpeg no meio (máquinas rápidas terminam um clipe de 2 s depressa).
            for (var i = 0; i < 20; i++)
            {
                foreach (var o in await MediaToolRunner.RunAsync("compress-video", samples.Heavy, s, null, cts.Token)) File.Delete(o);
            }
        });
        await Task.Delay(200);
        Assert.Empty(Directory.GetFiles(samples.Dir, "*.tmp*"));
    }

    private async Task<double> MeanVolume(string path)
    {
        var text = await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-i", path, "-map", "0:a:0", "-af", "volumedetect", "-f", "null", "-"]);
        var m = System.Text.RegularExpressions.Regex.Match(text, @"mean_volume: (-?\d+(?:\.\d+)?) dB");
        Assert.True(m.Success, text);
        return double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }
}
