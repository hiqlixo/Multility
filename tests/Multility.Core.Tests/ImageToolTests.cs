using ImageMagick;
using Multility.Core.Images;

namespace Multility.Core.Tests;

public sealed class ImageToolTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("multility-img-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Out(string name) => Path.Combine(_dir, name);

    private string MakeJpeg(string name, uint w, uint h, bool withGps = false, OrientationTag? orientation = null, uint quality = 98)
    {
        var path = Out(name);
        using var image = new MagickImage(MagickColors.SteelBlue, w, h);
        image.AddNoise(NoiseType.Gaussian);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Make, "CameraTeste");
        if (withGps) exif.SetValue(ExifTag.GPSLatitudeRef, "S");
        image.SetProfile(exif);
        if (orientation is { } o) { exif.SetValue(ExifTag.Orientation, (ushort)o); image.Orientation = (Orientation)o; }
        image.SetProfile(exif);
        image.Quality = quality;
        image.Write(path, MagickFormat.Jpeg);
        return path;
    }

    public enum OrientationTag { RightTop = 6 }

    private static (uint W, uint H) Size(string path)
    {
        var info = new MagickImageInfo(path);
        return (info.Width, info.Height);
    }

    [Fact]
    public async Task Compress_reduces_and_keeps_format()
    {
        var a = MakeJpeg("foto.jpg", 1200, 900);
        var outs = await ImageToolRunner.RunPerFileAsync("compress-image", a, new ImageToolSettings { Quality = 60 });
        var output = Assert.Single(outs);
        Assert.Equal(Out("foto_comprimida.jpg"), output);
        Assert.True(new FileInfo(output).Length < new FileInfo(a).Length / 2);
    }

    [Fact]
    public async Task Compress_to_webp_and_skip_when_not_smaller()
    {
        var a = MakeJpeg("foto.jpg", 800, 600);
        var webp = await ImageToolRunner.RunPerFileAsync("compress-image", a,
            new ImageToolSettings { Quality = 70, CompressTarget = CompressTarget.WebP });
        Assert.EndsWith(".webp", Assert.Single(webp));

        // JPEG já em qualidade baixa: "comprimir" a 95 aumentaria o arquivo, então nada é criado.
        var low = MakeJpeg("baixa.jpg", 800, 600, quality: 40);
        var none = await ImageToolRunner.RunPerFileAsync("compress-image", low, new ImageToolSettings { Quality = 95 });
        Assert.Empty(none);
        Assert.False(File.Exists(Out("baixa_comprimida.jpg")));
    }

    [Fact]
    public async Task Resize_by_max_side_never_upscales()
    {
        var big = MakeJpeg("big.jpg", 4000, 3000);
        var small = MakeJpeg("small.jpg", 400, 300);
        var s = new ImageToolSettings { ResizeMode = ResizeMode.MaxSide, ResizeValue = 1000 };
        Assert.Equal((1000u, 750u), Size((await ImageToolRunner.RunPerFileAsync("resize-image", big, s))[0]));
        Assert.Equal((400u, 300u), Size((await ImageToolRunner.RunPerFileAsync("resize-image", small, s))[0]));

        var half = await ImageToolRunner.RunPerFileAsync("resize-image", small,
            new ImageToolSettings { ResizeMode = ResizeMode.Percent, ResizeValue = 50 });
        Assert.Equal((200u, 150u), Size(half[0]));
    }

    [Fact]
    public async Task Crop_to_square_and_16_9()
    {
        var a = MakeJpeg("a.jpg", 1200, 800);
        Assert.Equal((800u, 800u), Size((await ImageToolRunner.RunPerFileAsync("crop-image", a, new ImageToolSettings()))[0]));
        var wide = await ImageToolRunner.RunPerFileAsync("crop-image", a, new ImageToolSettings { RatioW = 16, RatioH = 9 });
        Assert.Equal((1200u, 675u), Size(wide[0]));
    }

    [Fact]
    public async Task Rotate_and_strip_apply_exif_orientation()
    {
        // Foto "deitada" no arquivo (600x400) com tag para mostrar em pé: o resultado deve ficar 400x600 e sem EXIF.
        var a = MakeJpeg("celular.jpg", 600, 400, withGps: true, orientation: OrientationTag.RightTop);
        var stripped = (await ImageToolRunner.RunPerFileAsync("strip-exif", a, new ImageToolSettings()))[0];
        Assert.Equal((400u, 600u), Size(stripped));
        using (var img = new MagickImage(stripped)) Assert.Null(img.GetExifProfile());

        var rotated = (await ImageToolRunner.RunPerFileAsync("rotate-image", a, new ImageToolSettings { Rotation = 90 }))[0];
        Assert.Equal((600u, 400u), Size(rotated));
    }

    [Fact]
    public async Task Watermark_and_combine()
    {
        var a = MakeJpeg("a.jpg", 800, 600);
        var b = MakeJpeg("b.jpg", 400, 600);
        foreach (var place in Enum.GetValues<WatermarkPlace>())
        {
            var w = await ImageToolRunner.RunPerFileAsync("watermark-image", a,
                new ImageToolSettings { WatermarkText = "Henrique 100%", WatermarkPlace = place });
            Assert.Equal((800u, 600u), Size(w[0]));
        }

        var side = await ImageToolRunner.RunCombinedAsync("combine-images", [a, b],
            new ImageToolSettings { CombineVertical = false, CombineSpacing = 10 });
        Assert.Equal((1210u, 600u), Size(side[0]));
        Assert.Equal(Out("a_juntas.jpg"), side[0]);

        var stacked = await ImageToolRunner.RunCombinedAsync("combine-images", [a, b], new ImageToolSettings { CombineVertical = true });
        Assert.Equal((400u, 900u), Size(stacked[0]));
    }

    [Fact]
    public void Heic_output_becomes_jpg() => Assert.Equal(".jpg", ImageOps.KeepExtension("foto.HEIC"));

    [Fact]
    public void Every_runner_tool_is_available_in_catalog() =>
        Assert.All(ImageToolRunner.ToolIds, id => Assert.True(Multility.Core.Tools.ToolCatalog.ById(id)?.IsAvailable));
}
