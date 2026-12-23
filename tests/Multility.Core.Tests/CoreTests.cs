using Multility.Core;
using ImageMagick;

namespace Multility.Core.Tests;

public class FormatsTests
{
    [Theory]
    [InlineData("foto.HEIC", MediaKind.Image)]
    [InlineData("C:\\x\\eco.mov", MediaKind.Video)]
    [InlineData("ditado.m4a", MediaKind.Audio)]
    [InlineData("laudo.pdf", MediaKind.Unknown)]
    [InlineData("sem_extensao", MediaKind.Unknown)]
    public void KindOf_detects_by_extension(string path, MediaKind expected) =>
        Assert.Equal(expected, Formats.KindOf(path));

    /// <summary>"Procure no computador" oferece as mesmas extensões que arrastar e soltar.</summary>
    [Fact]
    public void Browse_filter_matches_what_can_be_dropped()
    {
        Assert.Equal("PDF|*.pdf|Todos os arquivos|*.*", FileKinds.BrowseFilter("PDF", FileKind.Pdf));
        foreach (var kind in new[] { FileKind.Image, FileKind.Audio, FileKind.Video, FileKind.Document })
        {
            Assert.NotEmpty(FileKinds.ExtensionsOf(kind));
            Assert.All(FileKinds.ExtensionsOf(kind), e => Assert.Equal(kind, FileKinds.Detect("arquivo" + e)));
        }
        Assert.Contains("*.cr3;", FileKinds.BrowseFilter("Imagens", FileKind.Image, FileKind.Pdf));
    }

    [Fact]
    public void Audio_formats_accept_video_for_extraction()
    {
        Assert.True(Formats.ById("mp3").CanConvert(MediaKind.Video));
        Assert.False(Formats.ById("mp4").CanConvert(MediaKind.Audio));
        Assert.False(Formats.ById("png").CanConvert(MediaKind.Video));
    }

    [Fact]
    public void Format_ids_are_unique() =>
        Assert.Equal(Formats.All.Count, Formats.All.Select(f => f.Id).Distinct().Count());
}

public class OutputPathsTests
{
    [Fact]
    public void Uses_same_folder_and_new_extension()
    {
        var input = Path.Combine(Path.GetTempPath(), "ecg.heic");
        var result = OutputPaths.Resolve(input, Formats.ById("png"), null, _ => false);
        Assert.Equal(Path.Combine(Path.GetTempPath(), "ecg.png"), result);
    }

    [Fact]
    public void Never_overwrites_existing_files()
    {
        var existing = new HashSet<string> { Path.Combine("out", "ecg.png"), Path.Combine("out", "ecg (1).png") };
        var result = OutputPaths.Resolve("ecg.heic", Formats.ById("png"), "out", existing.Contains);
        Assert.Equal(Path.Combine("out", "ecg (2).png"), result);
    }

    [Fact]
    public void Same_format_does_not_target_the_input_itself()
    {
        var input = Path.Combine(Path.GetTempPath(), "foto.png");
        var result = OutputPaths.Resolve(input, Formats.ById("png"), null, _ => false);
        Assert.Equal(Path.Combine(Path.GetTempPath(), "foto (1).png"), result);
    }
}

public class MediaArgumentsTests
{
    private static readonly ConversionOptions Default = new();

    [Fact]
    public void Mp4_uses_h264_crf_and_faststart()
    {
        var args = MediaConverter.BuildArguments("in.mov", "out.mp4", Formats.ById("mp4"), Default);
        Assert.Contains("libx264", args);
        Assert.Contains("+faststart", args);
        Assert.Equal("out.mp4", args[^1]);
        Assert.Equal("in.mov", args[args.ToList().IndexOf("-i") + 1]);
    }

    [Fact]
    public void Audio_output_drops_video_stream()
    {
        var args = MediaConverter.BuildArguments("in.mp4", "out.mp3", Formats.ById("mp3"), Default);
        Assert.Contains("-vn", args);
        Assert.Contains("libmp3lame", args);
    }

    [Fact]
    public void Strip_metadata_is_optional()
    {
        var with = MediaConverter.BuildArguments("a.wav", "a.flac", Formats.ById("flac"), Default with { StripMetadata = true });
        var without = MediaConverter.BuildArguments("a.wav", "a.flac", Formats.ById("flac"), Default with { StripMetadata = false });
        Assert.Contains("-map_metadata", with);
        Assert.DoesNotContain("-map_metadata", without);
    }

    [Theory]
    [InlineData(100, 18)]
    [InlineData(10, 35)]
    public void Quality_maps_to_crf_range(int quality, int crf) =>
        Assert.Equal(crf, MediaConverter.X264Crf(quality));

    [Fact]
    public void Video_output_keeps_even_size_and_skips_subtitles()
    {
        foreach (var id in new[] { "mp4", "mp4-hevc", "webm", "mov", "mkv" })
        {
            var args = MediaConverter.BuildArguments("in.mkv", "out", Formats.ById(id), Default).ToList();
            Assert.Contains("-sn", args);
            Assert.Equal(MediaConverter.EvenSize, args[args.IndexOf("-vf") + 1]);
        }
    }

    [Theory]
    [InlineData("[out#0/mp4 @ 0x1] Error opening output file C:\\x.mp4.\nC:\\x.mp4: Permission denied", "Sem permissão")]
    [InlineData("[mov,mp4 @ 0x2] moov atom not found\nC:\\v.mp4: Invalid data found when processing input", "corrompido")]
    [InlineData("Output file does not contain any stream", "trilha")]
    [InlineData("av_interleaved_write_frame(): No space left on device", "Disco cheio")]
    [InlineData("algo estranho", "código 1")]
    public void Ffmpeg_errors_are_explained_in_portuguese(string tail, string expected)
    {
        var msg = Multility.Core.Media.FfmpegRunner.Explain(1, tail);
        Assert.Contains(expected, msg);
        Assert.DoesNotContain("\n", msg); // uma linha só na barra de resultado
    }

    [Fact]
    public void Image_format_is_rejected() =>
        Assert.Throws<ConversionException>(() =>
            MediaConverter.BuildArguments("a.mov", "a.png", Formats.ById("png"), Default));

    [Theory]
    [InlineData("  Duration: 00:01:02.50, start: 0.000000, bitrate: 1411 kb/s", 62.5)]
    [InlineData("  Duration: 01:00:00.00, start: 0", 3600)]
    public void Parses_duration(string line, double seconds)
    {
        Assert.True(MediaConverter.TryParseDuration(line, out var d));
        Assert.Equal(seconds, d.TotalSeconds, 3);
    }

    [Fact]
    public void Parses_progress_time()
    {
        Assert.True(MediaConverter.TryParseOutTime("out_time_us=2500000", out var t));
        Assert.Equal(2.5, t.TotalSeconds, 3);
        Assert.False(MediaConverter.TryParseOutTime("out_time_us=N/A", out _));
    }
}

public class RealConversionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("hconv-").FullName;

    public void Dispose() => TestFiles.DeleteDir(_dir);

    private string MakePng(bool alpha = true)
    {
        var path = Path.Combine(_dir, "amostra.png");
        using var img = new MagickImage(alpha ? MagickColors.Transparent : MagickColors.SteelBlue, 64, 48);
        img.Format = MagickFormat.Png;
        img.Write(path);
        return path;
    }

    [Theory]
    [InlineData("jpg")]
    [InlineData("webp")]
    [InlineData("bmp")]
    [InlineData("ico")]
    [InlineData("tiff")]
    [InlineData("avif")]
    [InlineData("gif")]
    [InlineData("png")]
    public async Task Converts_png_to_image_formats(string id)
    {
        var png = MakePng();
        var result = await ConversionService.ConvertAsync(png, Formats.ById(id), new ConversionOptions());
        Assert.True(File.Exists(result.OutputPath));
        Assert.True(result.OutputBytes > 0);
        using var check = new MagickImage(result.OutputPath);
        Assert.True(check.Width > 0);
    }

    [Fact]
    public async Task Rejects_wrong_category()
    {
        var png = MakePng();
        await Assert.ThrowsAsync<ConversionException>(() =>
            ConversionService.ConvertAsync(png, Formats.ById("mp3"), new ConversionOptions()));
    }

    [Fact]
    public async Task Converts_audio_with_ffmpeg_when_available()
    {
        var ffmpeg = MediaConverter.LocateFfmpeg();
        if (ffmpeg is null) return; // CI sem ffmpeg: os testes de argumentos já cobrem a montagem.

        var wav = Path.Combine(_dir, "tom.wav");
        var gen = System.Diagnostics.Process.Start(ffmpeg,
            ["-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "sine=frequency=440:duration=2", wav])!;
        await gen.WaitForExitAsync();

        var reports = new List<double>();
        var progress = new SyncProgress(reports.Add);
        var result = await ConversionService.ConvertAsync(wav, Formats.ById("flac"), new ConversionOptions(), progress);
        Assert.EndsWith(".flac", result.OutputPath);
        Assert.True(result.OutputBytes > 0);
        Assert.Equal(1, reports[^1]);
    }

    [Fact]
    public async Task Transparency_becomes_white_in_jpg()
    {
        var png = MakePng(alpha: true);
        var result = await ConversionService.ConvertAsync(png, Formats.ById("jpg"), new ConversionOptions());
        using var check = new MagickImage(result.OutputPath);
        var pixel = check.GetPixels().GetPixel(10, 10).ToColor()!;
        Assert.True(pixel.R > 240 && pixel.G > 240 && pixel.B > 240, $"esperado branco, veio {pixel}");
    }

    [Fact]
    public async Task Parallel_conversions_with_same_name_never_overwrite_each_other()
    {
        // "foto.jpg" e "foto.bmp" para PNG ao mesmo tempo: antes as duas escolhiam "foto.png" e uma sumia.
        var jpg = Path.Combine(_dir, "foto.jpg");
        var bmp = Path.Combine(_dir, "foto.bmp");
        using (var a = new MagickImage(MagickColors.Red, 300, 200)) a.Write(jpg, MagickFormat.Jpeg);
        using (var b = new MagickImage(MagickColors.Blue, 200, 300)) b.Write(bmp, MagickFormat.Bmp);

        var results = await Task.WhenAll(
            Enumerable.Range(0, 3).SelectMany(_ => new[] { jpg, bmp })
                .Select(p => ConversionService.ConvertAsync(p, Formats.ById("png"), new ConversionOptions())));
        Assert.Equal(6, results.Select(r => r.OutputPath).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(results, r => Assert.True(new FileInfo(r.OutputPath).Length > 0));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public async Task Animated_gif_stays_animated_as_webp_and_icc_survives_metadata_removal()
    {
        var gif = Path.Combine(_dir, "anim.gif");
        using (var frames = new MagickImageCollection())
        {
            for (var i = 0; i < 3; i++) frames.Add(new MagickImage(i == 1 ? MagickColors.Red : MagickColors.Blue, 40, 30) { AnimationDelay = 10 });
            frames.Write(gif, MagickFormat.Gif);
        }
        var webp = await ConversionService.ConvertAsync(gif, Formats.ById("webp"), new ConversionOptions());
        using (var check = new MagickImageCollection(webp.OutputPath)) Assert.Equal(3, check.Count);

        var adobe = Path.Combine(_dir, "adobe.jpg");
        using (var image = new MagickImage(MagickColors.SteelBlue, 64, 48))
        {
            image.SetProfile(ColorProfiles.AdobeRGB1998);
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Make, "CameraTeste");
            image.SetProfile(exif);
            image.Write(adobe, MagickFormat.Jpeg);
        }
        var png = await ConversionService.ConvertAsync(adobe, Formats.ById("png"), new ConversionOptions { StripMetadata = true });
        using (var check = new MagickImage(png.OutputPath))
        {
            Assert.Null(check.GetExifProfile());
            Assert.Contains("Adobe", check.GetColorProfile()?.Description ?? "");
        }
    }

    [Fact]
    public async Task Odd_sized_video_converts_and_missing_audio_is_explained()
    {
        var ffmpeg = MediaConverter.LocateFfmpeg();
        if (ffmpeg is null) return;

        // Gravação de tela com medidas ímpares e sem áudio, com acento e espaço no nome.
        var video = Path.Combine(_dir, "gravação de tela.mkv");
        var gen = System.Diagnostics.Process.Start(ffmpeg, ["-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i",
            "testsrc2=size=321x241:rate=10:duration=1", "-c:v", "ffv1", video])!;
        await gen.WaitForExitAsync();

        var mp4 = await ConversionService.ConvertAsync(video, Formats.ById("mp4"), new ConversionOptions());
        Assert.True(mp4.OutputBytes > 0);
        var info = await Multility.Core.Media.MediaProbe.ProbeAsync(mp4.OutputPath);
        Assert.Equal((320, 240), (info.Width, info.Height));

        var ex = await Assert.ThrowsAsync<ConversionException>(() =>
            ConversionService.ConvertAsync(video, Formats.ById("mp3"), new ConversionOptions()));
        Assert.Contains("não tem áudio", ex.Message);
        Assert.False(File.Exists(Path.Combine(_dir, "gravação de tela.mp3"))); // a reserva do nome é apagada
    }

    [Fact]
    public async Task Canceling_a_media_conversion_leaves_no_file()
    {
        var ffmpeg = MediaConverter.LocateFfmpeg();
        if (ffmpeg is null) return;
        var video = Path.Combine(_dir, "longo.mkv");
        var gen = System.Diagnostics.Process.Start(ffmpeg, ["-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i",
            "testsrc2=size=1280x720:rate=25:duration=20", "-c:v", "ffv1", video])!;
        await gen.WaitForExitAsync();

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ConversionService.ConvertAsync(video, Formats.ById("mp4-hevc"), new ConversionOptions { Quality = 100 }, null, cts.Token));
        Assert.Equal(["longo.mkv"], Directory.GetFiles(_dir).Select(Path.GetFileName));
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) { lock (this) report(value); }
    }
}
