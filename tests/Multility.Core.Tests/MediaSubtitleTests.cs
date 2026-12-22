using System.Diagnostics;
using System.Text;
using Multility.Core.Media;

namespace Multility.Core.Tests;

/// <summary>
/// Conversor, área de áudio/vídeo/legendas: AIFF, ALAC, toque de iPhone, WMA, AVI, AV1, áudio + capa → MP4 e legendas
/// (SRT/VTT/ASS e extração de MKV/MP4). As conversões reais usam mídia gerada pelo ffmpeg e são puladas sem ele.
/// </summary>
public sealed class MediaSubtitleTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mlt-midia-leg-").FullName;

    public void Dispose() => TestFiles.DeleteDir(_dir);

    private static readonly string? Ffmpeg = MediaConverter.LocateFfmpeg();

    // ---------- Formatos oferecidos ----------

    [Fact]
    public void Audio_offers_the_new_formats_and_a_video_with_cover()
    {
        var groups = AutoConvert.GroupsFor(SourceKind.Audio);
        var audio = groups[0].Formats.Select(f => f.Id).ToList();
        foreach (var id in new[] { "aiff", "alac", "m4r", "wma" }) Assert.Contains(id, audio);
        Assert.Equal("mp4-cover", Assert.Single(groups[1].Formats).Id);

        // Também em "Só o áudio" dos vídeos.
        var fromVideo = AutoConvert.GroupsFor(SourceKind.Video)[1].Formats.Select(f => f.Id).ToList();
        foreach (var id in new[] { "aiff", "alac", "m4r", "wma" }) Assert.Contains(id, fromVideo);
        // O vídeo com capa é só para áudio.
        Assert.False(AutoConvert.CanConvert(SourceKind.Video, AudioCoverVideo.Format));

        // ALAC e M4A (AAC) têm a mesma extensão, mas ids e rótulos distintos.
        Assert.Equal(".m4a", Formats.ById("alac").Extension);
        Assert.NotEqual(Formats.ById("m4a").Label, Formats.ById("alac").Label);
    }

    [Fact]
    public void Video_offers_avi_av1_and_subtitle_extraction()
    {
        var groups = AutoConvert.GroupsFor(SourceKind.Video);
        var video = groups[0].Formats.Select(f => f.Id).ToList();
        Assert.Contains("avi", video);
        Assert.Contains("mp4-av1", video);
        Assert.Equal("Legendas", groups[2].Label);
        Assert.Equal("video-srt", Assert.Single(groups[2].Formats).Id);
    }

    [Theory]
    [InlineData("toque.m4r", SourceKind.Audio)]
    [InlineData("voz.caf", SourceKind.Audio)]
    [InlineData("musica.alac", SourceKind.Audio)]
    [InlineData("filme.srt", SourceKind.Subtitle)]
    [InlineData("aula.VTT", SourceKind.Subtitle)]
    [InlineData("anime.ass", SourceKind.Subtitle)]
    [InlineData("antigo.ssa", SourceKind.Subtitle)]
    public void Detects_new_inputs(string path, SourceKind kind) => Assert.Equal(kind, AutoConvert.Detect(path));

    [Fact]
    public void Subtitles_have_their_own_block_outside_media_formats()
    {
        Assert.Equal(["sub-srt", "sub-vtt", "sub-ass"], AutoConvert.TargetsFor(SourceKind.Subtitle).Select(f => f.Id));
        Assert.DoesNotContain(Formats.All, f => f.Id.StartsWith("sub-", StringComparison.Ordinal) || f.Id == "mp4-cover");
        Assert.Equal("Legendas · 2 arquivos", AutoConvert.Title(SourceKind.Subtitle, 2));
        Assert.Equal("Legenda · 1 arquivo", AutoConvert.Title(SourceKind.Subtitle, 1));

        // Não sugere o formato que as legendas já têm.
        Assert.Equal("sub-vtt", AutoConvert.DefaultFor(SourceKind.Subtitle, ["a.srt", "b.SRT"]).Id);
        Assert.Equal("sub-srt", AutoConvert.DefaultFor(SourceKind.Subtitle, ["a.vtt", "b.srt"]).Id);
        Assert.Equal("sub-ass", AutoConvert.DefaultFor(SourceKind.Subtitle, ["a.srt"], "sub-ass").Id);

        var summary = AutoConvert.Summarize(["a.srt", "b.mp4", "c.vtt"]);
        Assert.Equal([(SourceKind.Video, 1), (SourceKind.Subtitle, 2)], summary.ToArray());
    }

    [Fact]
    public void Diagnostic_mode_reaches_the_new_targets()
    {
        var choices = AutoConvert.ParseChoices("legenda:sub-vtt,audio:mp4-cover,video:video-srt");
        Assert.Equal("sub-vtt", choices[SourceKind.Subtitle].Id);
        Assert.Equal("mp4-cover", choices[SourceKind.Audio].Id);
        Assert.Equal("video-srt", choices[SourceKind.Video].Id);

        var single = AutoConvert.ParseChoices("sub-ass");
        Assert.Equal([SourceKind.Subtitle], single.Keys);
        Assert.Equal([SourceKind.Audio, SourceKind.Video], AutoConvert.ParseChoices("wma").Keys.OrderBy(k => k));
    }

    // ---------- Argumentos do FFmpeg ----------

    private static List<string> Args(string id, int quality = 80, TimeSpan? duration = null, string av1 = "libsvtav1") =>
        MediaConverter.BuildArguments("in", "out", Formats.ById(id), new ConversionOptions { Quality = quality }, av1Encoder: av1,
            inputDuration: duration).ToList();

    [Fact]
    public void Ringtone_is_cut_at_40_seconds_with_fade_only_when_longer()
    {
        var longer = Args("m4r", duration: TimeSpan.FromMinutes(3));
        Assert.Equal("40", longer[longer.IndexOf("-t") + 1]);
        Assert.Contains("afade=t=out:st=38:d=2", longer);
        Assert.Equal("ipod", longer[longer.IndexOf("-f") + 1]); // o FFmpeg não conhece a extensão .m4r
        Assert.Equal("aac", longer[longer.IndexOf("-c:a") + 1]);

        var shorter = Args("m4r", duration: TimeSpan.FromSeconds(25));
        Assert.DoesNotContain("-af", shorter);
        Assert.Contains("-t", shorter); // inofensivo e garante o limite
    }

    [Fact]
    public void New_audio_and_video_codecs()
    {
        Assert.Equal("pcm_s16be", Next(Args("aiff"), "-c:a"));
        var alac = Args("alac");
        Assert.Equal("alac", Next(alac, "-c:a"));
        Assert.Equal("ipod", Next(alac, "-f"));
        var wma = Args("wma");
        Assert.Equal("wmav2", Next(wma, "-c:a"));
        Assert.Equal("2", Next(wma, "-ac")); // WMA 2 não aceita 5.1

        var avi = Args("avi");
        Assert.Equal("mpeg4", Next(avi, "-c:v"));
        Assert.Equal("XVID", Next(avi, "-vtag"));
        Assert.Equal("libmp3lame", Next(avi, "-c:a"));
        Assert.Contains(MediaConverter.EvenSize, Next(avi, "-vf"));
        Assert.Equal("2", Next(Args("avi", 100), "-q:v"));
        Assert.Equal("10", Next(Args("avi", 10), "-q:v"));

        var svt = Args("mp4-av1");
        Assert.Equal("libsvtav1", Next(svt, "-c:v"));
        Assert.Equal("8", Next(svt, "-preset"));
        Assert.Contains(MediaConverter.EvenSize, Next(svt, "-vf"));
        var aom = Args("mp4-av1", av1: "libaom-av1");
        Assert.Equal("libaom-av1", Next(aom, "-c:v"));
        Assert.Equal("6", Next(aom, "-cpu-used"));
        Assert.Equal("0", Next(aom, "-b:v"));
    }

    [Fact]
    public void Cover_video_arguments()
    {
        var options = new ConversionOptions();
        var cover = AudioCoverVideo.BuildArguments("m.mp3", "m.mp4", options, hasCover: true, null, TimeSpan.FromSeconds(12.5)).ToList();
        var graph = Next(cover, "-filter_complex");
        Assert.Contains("[0:v:0]scale=1280:720:force_original_aspect_ratio=decrease", graph);
        Assert.Contains("overlay=(W-w)/2:(H-h)/2", graph);
        Assert.Equal("stillimage", Next(cover, "-tune"));
        Assert.Contains("-shortest", cover);
        Assert.Equal("12.5", Next(cover, "-t"));
        Assert.Contains("color=c=0x16181d:s=1280x720:r=2", cover);

        var titled = AudioCoverVideo.BuildArguments("m.mp3", "m.mp4", options, false, "capa.png", null).ToList();
        Assert.Equal("[1:v][2:v]overlay=0:0:eof_action=repeat,format=yuv420p[v]", Next(titled, "-filter_complex"));
        Assert.Equal("capa.png", titled[titled.LastIndexOf("-i") + 1]);
        Assert.DoesNotContain("-t", titled);

        var plain = AudioCoverVideo.BuildArguments("m.mp3", "m.mp4", options, false, null, null).ToList();
        Assert.Equal("[1:v]format=yuv420p[v]", Next(plain, "-filter_complex"));

        // O cartão do título aceita acentos e caracteres que o ImageMagick trataria como comando (@arquivo, %).
        var card = AudioCoverVideo.TryRenderTitleCard("@D'Ávila: aula 50% [1]");
        Assert.NotNull(card);
        using (var img = new ImageMagick.MagickImage(card!))
        {
            Assert.Equal(1280u, img.Width);
            Assert.Equal(720u, img.Height);
        }
        File.Delete(card!);

        Assert.Equal("gravacao aula 01", AudioCoverVideo.TitleFrom(Path.Combine("x", "gravacao_aula_01.m4a")));
        Assert.Equal(60, AudioCoverVideo.TitleFrom(new string('a', 100) + ".mp3").Length);
    }

    private static string Next(List<string> args, string flag) => args[args.IndexOf(flag) + 1];

    [Fact]
    public void Reads_encoders_filters_and_subtitle_tracks_from_ffmpeg_output()
    {
        var encoders = FfmpegFeatures.ParseEncoders([
            "Encoders:",
            " V..... = Video",
            " ------",
            " V....D libaom-av1           libaom AV1 (codec av1)",
            " V..... libsvtav1            SVT-AV1(Scalable Video Technology for AV1) encoder (codec av1)",
            " A....D wmav2                Windows Media Audio 2",
            " S..... srt                  SubRip subtitle (codec subrip)",
        ]);
        Assert.Equal(new HashSet<string> { "libaom-av1", "libsvtav1", "wmav2", "srt" }, encoders.ToHashSet());

        var filters = FfmpegFeatures.ParseFilters([
            "Filters:",
            "  T.. = Timeline support",
            " T.C drawtext          V->V       Draw text on top of video frames using libfreetype library.",
            " ... color             |->V       Provide an uniformly colored input.",
            " TSC overlay           VV->V      Overlay a video source on top of the input.",
        ]);
        Assert.Equal(new HashSet<string> { "drawtext", "color", "overlay" }, filters.ToHashSet());

        var tracks = SubtitleConverter.ParseTracks("""
            Input #0, matroska,webm, from 'filme.mkv':
              Stream #0:0: Video: h264 (High), yuv420p(progressive), 1920x1080, 23.98 fps
              Stream #0:1(por): Audio: aac (LC), 48000 Hz, stereo, fltp (default)
              Stream #0:2(por): Subtitle: subrip (default)
              Stream #0:3[0x4](eng): Subtitle: mov_text (tx3g / 0x67337874)
              Stream #0:4(und): Subtitle: hdmv_pgs_subtitle, 1920x1080
              Stream #0:5: Subtitle: ass
              Stream #0:6: Attachment: ttf
            Output #0, srt, to 'x.srt':
              Stream #0:0: Subtitle: subrip
            """);
        Assert.Equal(
            [new SubtitleTrack(0, "subrip", "por"), new SubtitleTrack(1, "mov_text", "eng"), new SubtitleTrack(2, "hdmv_pgs_subtitle", null),
             new SubtitleTrack(3, "ass", null)],
            tracks);
        Assert.Equal([true, true, false, true], tracks.Select(t => t.IsText));
    }

    [Fact]
    public void Probe_notices_embedded_cover_art()
    {
        var info = MediaProbe.Parse("""
            Input #0, mp3, from 'musica.mp3':
              Duration: 00:03:10.00, start: 0.025057, bitrate: 320 kb/s
              Stream #0:0: Audio: mp3, 44100 Hz, stereo, fltp, 320 kb/s
              Stream #0:1: Video: mjpeg (Baseline), yuvj420p(pc, bt470bg/unknown/unknown), 600x600, 90k tbr, 90k tbn (attached pic)
            """);
        Assert.True(info.HasCoverArt);
        Assert.False(info.HasVideo);
        Assert.True(info.HasAudio);
    }

    // ---------- Conversões reais ----------

    private async Task<string> Generate(string name, params string[] args)
    {
        var path = Path.Combine(_dir, name);
        var psi = new ProcessStartInfo(Ffmpeg!) { RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { "-hide_banner", "-loglevel", "error", "-y" }.Concat(args).Append(path)) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var err = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        Assert.True(p.ExitCode == 0, err);
        return path;
    }

    [Fact]
    public async Task Converts_to_aiff_alac_ringtone_and_wma()
    {
        if (Ffmpeg is null) return;
        var wav = await Generate("tom longo.wav", "-f", "lavfi", "-i", "sine=frequency=440:duration=45");

        var outputs = new Dictionary<string, string>();
        foreach (var id in new[] { "aiff", "m4a", "alac", "m4r", "wma" })
        {
            outputs[id] = Assert.Single(await AutoConvert.ConvertAsync(wav, Formats.ById(id), new ConversionOptions()));
        }
        Assert.Equal("tom longo.aiff", Path.GetFileName(outputs["aiff"]));
        // ALAC depois do M4A (AAC) na mesma pasta: nome livre, sem sobrescrever.
        Assert.Equal("tom longo.m4a", Path.GetFileName(outputs["m4a"]));
        Assert.Equal("tom longo (1).m4a", Path.GetFileName(outputs["alac"]));
        Assert.Equal("tom longo.m4r", Path.GetFileName(outputs["m4r"]));
        Assert.Equal("tom longo.wma", Path.GetFileName(outputs["wma"]));

        var ringtone = await MediaProbe.ProbeAsync(outputs["m4r"]);
        Assert.InRange(ringtone.Duration!.Value.TotalSeconds, 39.5, 40.1);
        Assert.Contains("alac", await Describe(outputs["alac"]));
        Assert.Contains("aac", await Describe(outputs["m4a"]));
        Assert.Contains("wmav2", await Describe(outputs["wma"]));
        Assert.Contains("pcm_s16be", await Describe(outputs["aiff"]));

        // Um .m4r também entra como áudio.
        var back = Assert.Single(await AutoConvert.ConvertAsync(outputs["m4r"], Formats.ById("mp3"), new ConversionOptions()));
        Assert.True(new FileInfo(back).Length > 0);

        // E dá para aparar o toque sem recodificar (o FFmpeg não conhece a extensão .m4r sozinho).
        var trimmed = Assert.Single(await MediaToolRunner.RunAsync("trim-media", outputs["m4r"],
            new MediaToolSettings { TrimStart = TimeSpan.FromSeconds(5), TrimEnd = TimeSpan.FromSeconds(20), TrimMode = TrimMode.Fast }));
        Assert.Equal("tom longo_aparado.m4r", Path.GetFileName(trimmed));
        Assert.InRange((await MediaProbe.ProbeAsync(trimmed)).Duration!.Value.TotalSeconds, 14, 16);
    }

    private static async Task<string> Describe(string path) =>
        await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-i", path], throwOnError: false);

    [Fact]
    public async Task Converts_video_to_avi_and_av1()
    {
        if (Ffmpeg is null) return;
        var mp4 = await Generate("clipe.mp4", "-f", "lavfi", "-i", "testsrc2=size=161x121:rate=10:duration=1", "-f", "lavfi", "-i",
            "sine=duration=1", "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest");

        var avi = Assert.Single(await AutoConvert.ConvertAsync(mp4, Formats.ById("avi"), new ConversionOptions()));
        Assert.Equal("clipe.avi", Path.GetFileName(avi));
        var aviInfo = await Describe(avi);
        Assert.Contains("mpeg4", aviInfo);
        Assert.Contains("mp3", aviInfo);

        if (await FfmpegFeatures.Av1EncoderAsync() is null)
        {
            var ex = await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(mp4, Formats.ById("mp4-av1"), new ConversionOptions()));
            Assert.Contains("AV1", ex.Message);
            return;
        }
        var av1 = Assert.Single(await AutoConvert.ConvertAsync(mp4, Formats.ById("mp4-av1"), new ConversionOptions()));
        Assert.Equal("clipe (1).mp4", Path.GetFileName(av1));
        Assert.Contains("Video: av1", await Describe(av1));
        var info = await MediaProbe.ProbeAsync(av1);
        Assert.Equal((160, 120), (info.Width, info.Height));
    }

    [Fact]
    public async Task Audio_becomes_a_720p_video_with_its_cover_or_a_dark_background()
    {
        if (Ffmpeg is null) return;
        var cover = await Generate("capa.png", "-f", "lavfi", "-i", "testsrc2=size=301x301:duration=1", "-frames:v", "1");
        var song = await Generate("música.mp3", "-f", "lavfi", "-i", "sine=duration=3", "-i", cover, "-map", "0:a", "-map", "1:v",
            "-c:a", "libmp3lame", "-c:v", "mjpeg", "-disposition:v", "attached_pic");
        Assert.True((await MediaProbe.ProbeAsync(song)).HasCoverArt);

        var withCover = Assert.Single(await AutoConvert.ConvertAsync(song, AudioCoverVideo.Format, new ConversionOptions()));
        Assert.Equal("música.mp4", Path.GetFileName(withCover));
        var info = await MediaProbe.ProbeAsync(withCover);
        Assert.Equal((1280, 720), (info.Width, info.Height));
        Assert.True(info.HasAudio);
        Assert.InRange(info.Duration!.Value.TotalSeconds, 2.5, 3.6);

        // Sem capa: fundo escuro (com o nome, se houver fonte e drawtext).
        var voice = await Generate("ditado: consulta.wav", "-f", "lavfi", "-i", "sine=duration=2");
        var plain = Assert.Single(await AutoConvert.ConvertAsync(voice, AudioCoverVideo.Format, new ConversionOptions()));
        var plainInfo = await MediaProbe.ProbeAsync(plain);
        Assert.Equal((1280, 720), (plainInfo.Width, plainInfo.Height));
        Assert.True(plainInfo.HasAudio);

        // Vídeo com capa não se aplica a vídeos.
        await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(withCover, AudioCoverVideo.Format, new ConversionOptions()));
    }

    private const string Sample = "1\r\n00:00:01,500 --> 00:00:03,250\r\nOlá, coração! Ação à vista.\r\n\r\n" +
                                  "2\r\n00:01:04,000 --> 00:01:06,120\r\nSegunda <i>linha</i>\r\ncom “aspas” – e € no fim\r\n\r\n";

    [Fact]
    public async Task Subtitle_round_trip_keeps_accents_and_times_even_from_windows_1252()
    {
        if (Ffmpeg is null) return;
        var srt = Path.Combine(_dir, "aula.srt");
        File.WriteAllBytes(srt, CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes(Sample));

        var vtt = Assert.Single(await AutoConvert.ConvertAsync(srt, SubtitleTargets.Vtt, new ConversionOptions()));
        Assert.Equal("aula.vtt", Path.GetFileName(vtt));
        var vttText = File.ReadAllText(vtt, Encoding.UTF8);
        Assert.StartsWith("WEBVTT", vttText);
        Assert.Contains("00:01.500 --> 00:03.250", vttText);
        Assert.Contains("Olá, coração! Ação à vista.", vttText);

        var ass = Assert.Single(await AutoConvert.ConvertAsync(vtt, SubtitleTargets.Ass, new ConversionOptions()));
        var assText = File.ReadAllText(ass, Encoding.UTF8);
        Assert.Contains("Dialogue: 0,0:00:01.50,0:00:03.25", assText);
        Assert.Contains("com “aspas” – e € no fim", assText);

        var back = Assert.Single(await AutoConvert.ConvertAsync(ass, SubtitleTargets.Srt, new ConversionOptions()));
        Assert.Equal("aula (1).srt", Path.GetFileName(back)); // o original continua lá
        Assert.Equal(Cues(Sample), Cues(File.ReadAllText(back, Encoding.UTF8)));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp*"));
    }

    /// <summary>Tempos e texto das falas, sem numeração e com fim de linha uniforme.</summary>
    private static List<string> Cues(string srt) =>
        srt.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(block => string.Join("\n", block.Split('\n').Skip(1)))
            .ToList();

    [Fact]
    public async Task Subtitle_errors_are_clear()
    {
        if (Ffmpeg is null) return;
        var srt = Path.Combine(_dir, "filme.srt");
        File.WriteAllText(srt, Sample);
        var same = await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(srt, SubtitleTargets.Srt, new ConversionOptions()));
        Assert.Contains("já está em SRT", same.Message);

        var junk = Path.Combine(_dir, "lixo.vtt");
        File.WriteAllText(junk, "isto não é uma legenda");
        var ex = await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(junk, SubtitleTargets.Srt, new ConversionOptions()));
        Assert.Contains("lixo.vtt", ex.Message);
        Assert.Equal(["filme.srt", "lixo.vtt"], Directory.GetFiles(_dir).Select(Path.GetFileName).Order());

        // Vídeo sem legendas.
        var mp4 = await Generate("sem legenda.mp4", "-f", "lavfi", "-i", "testsrc2=size=64x64:rate=5:duration=1", "-c:v", "libx264",
            "-pix_fmt", "yuv420p");
        var none = await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(mp4, SubtitleTargets.FromVideo, new ConversionOptions()));
        Assert.Contains("não tem legendas", none.Message);
    }

    [Fact]
    public async Task Extracts_each_text_subtitle_track_with_its_language()
    {
        if (Ffmpeg is null) return;
        var por = Path.Combine(_dir, "por.srt");
        File.WriteAllText(por, Sample);
        var eng = Path.Combine(_dir, "eng.srt");
        File.WriteAllText(eng, "1\n00:00:00,500 --> 00:00:01,000\nHello\n\n");

        var mkv = await Generate("filme.mkv", "-f", "lavfi", "-i", "testsrc2=size=64x64:rate=5:duration=2", "-i", por, "-i", eng,
            "-map", "0:v", "-map", "1:s", "-map", "2:s", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:s", "ass",
            "-metadata:s:s:0", "language=por", "-metadata:s:s:1", "language=eng");
        var outputs = await AutoConvert.ConvertAsync(mkv, SubtitleTargets.FromVideo, new ConversionOptions());
        Assert.Equal(["filme.por.srt", "filme.eng.srt"], outputs.Select(Path.GetFileName));
        Assert.Contains("Olá, coração! Ação à vista.", File.ReadAllText(outputs[0]));
        Assert.Contains("00:01:04,000 --> 00:01:06,120", File.ReadAllText(outputs[0]));
        Assert.Contains("Hello", File.ReadAllText(outputs[1]));

        // MP4 com mov_text e sem língua: "clipe.srt".
        var mp4 = await Generate("clipe.mp4", "-f", "lavfi", "-i", "testsrc2=size=64x64:rate=5:duration=2", "-i", eng,
            "-map", "0:v", "-map", "1:s", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:s", "mov_text");
        var single = Assert.Single(await AutoConvert.ConvertAsync(mp4, SubtitleTargets.FromVideo, new ConversionOptions()));
        Assert.Contains("Hello", File.ReadAllText(single));
        Assert.Equal("clipe.srt", Path.GetFileName(single)); // MP4 sem língua ("und")
    }
}
