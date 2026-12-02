using HConverter.Core;
using ImageMagick;

namespace HConverter.Core.Tests;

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

    public void Dispose() => Directory.Delete(_dir, recursive: true);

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

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) { lock (this) report(value); }
    }
}
