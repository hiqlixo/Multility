using ImageMagick;
using Multility.Core.Images;

namespace Multility.Core.Tests;

public sealed class ImageToolTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("multility-img-").FullName;

    public void Dispose() => TestFiles.DeleteDir(_dir);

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

    /// <summary>O ImageMagick troca "%d"/"%o" do caminho pelo número do quadro: "50%desconto" virava outra pasta.</summary>
    [Fact]
    public async Task Percent_in_the_folder_name_is_kept()
    {
        var dir = Directory.CreateDirectory(Out("50%desconto %03d")).FullName;
        var a = Path.Combine(dir, "foto 100%o.jpg");
        File.Move(MakeJpeg("foto.jpg", 200, 100), a);

        Assert.Equal(dir, Path.GetDirectoryName(Assert.Single(await ImageToolRunner.RunPerFileAsync("rotate-image", a, new ImageToolSettings()))));
        foreach (var format in new[] { "webp", "pdf", "ico", "gif" })
        {
            var result = await ConversionService.ConvertAsync(a, Formats.ById(format), new ConversionOptions());
            Assert.Equal(Path.Combine(dir, "foto 100%o." + format), result.OutputPath);
            Assert.True(new FileInfo(result.OutputPath).Length > 0, format);
        }

        // GIF animado passa pela gravação de vários quadros.
        var gif = Path.Combine(dir, "anim%d.gif");
        using (var frames = new MagickImageCollection())
        {
            foreach (var color in new[] { MagickColors.Red, MagickColors.Blue }) frames.Add(new MagickImage(color, 40, 30) { AnimationDelay = 10 });
            using var stream = File.Create(gif);
            frames.Write(stream, MagickFormat.Gif);
        }
        var turned = Assert.Single(await ImageToolRunner.RunPerFileAsync("rotate-image", gif, new ImageToolSettings()));
        Assert.Equal(2, new MagickImageCollection(turned).Count);
        Assert.Equal([dir], Directory.GetDirectories(_dir));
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
                new ImageToolSettings { WatermarkText = "Multility 100%", WatermarkPlace = place });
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

    [Theory]
    [InlineData("arte.psd")]
    [InlineData("logo.svg")]
    [InlineData("foto.jxl")]
    [InlineData("icone.ico")]
    public void Formats_that_cannot_be_written_become_png(string name) => Assert.Equal(".png", ImageOps.KeepExtension(name));

    // ---- Animações ----

    private string MakeGif(string name, int frames = 4, uint w = 120, uint h = 80)
    {
        var path = Out(name);
        using var collection = new MagickImageCollection();
        for (var i = 0; i < frames; i++)
        {
            var frame = new MagickImage(i % 2 == 0 ? MagickColors.SteelBlue : MagickColors.OrangeRed, w, h);
            frame.AddNoise(NoiseType.Gaussian);
            frame.AnimationDelay = 20;
            collection.Add(frame);
        }
        collection[0].AnimationIterations = 0;
        collection.Write(path, MagickFormat.Gif);
        return path;
    }

    private static int Frames(string path)
    {
        using var c = new MagickImageCollection();
        c.Ping(path);
        return c.Count;
    }

    [Theory]
    [InlineData("resize-image")]
    [InlineData("crop-image")]
    [InlineData("rotate-image")]
    [InlineData("strip-exif")]
    [InlineData("watermark-image")]
    public async Task Animated_gif_keeps_every_frame(string toolId)
    {
        var gif = MakeGif("anim.gif");
        var s = new ImageToolSettings { ResizeMode = ResizeMode.MaxSide, ResizeValue = 60, Rotation = 90, WatermarkText = "@multility" };
        var output = Assert.Single(await ImageToolRunner.RunPerFileAsync(toolId, gif, s));
        Assert.EndsWith(".gif", output);
        Assert.Equal(4, Frames(output));
        if (toolId == "resize-image") Assert.Equal((60u, 40u), Size(output));
        if (toolId == "crop-image") Assert.Equal((80u, 80u), Size(output));
        if (toolId == "rotate-image") Assert.Equal((80u, 120u), Size(output));
    }

    [Fact]
    public async Task Compressing_animation_keeps_it_animated_or_explains()
    {
        var gif = MakeGif("grande.gif", frames: 6, w: 600, h: 400);
        var webp = Assert.Single(await ImageToolRunner.RunPerFileAsync("compress-image", gif,
            new ImageToolSettings { Quality = 60, CompressTarget = CompressTarget.WebP }));
        Assert.Equal(6, Frames(webp));

        var smaller = await ImageToolRunner.RunPerFileAsync("compress-image", gif,
            new ImageToolSettings { CompressMaxSide = 300 });
        Assert.Equal(6, Frames(Assert.Single(smaller)));

        // JPG não anima: em vez de salvar só o primeiro quadro calado, explica.
        var ex = await Assert.ThrowsAsync<ConversionException>(() => ImageToolRunner.RunPerFileAsync("compress-image", gif,
            new ImageToolSettings { CompressTarget = CompressTarget.Jpeg }));
        Assert.Contains("animada", ex.Message);
    }

    // ---- Marca d'água: texto literal ----

    [Fact]
    public void Watermark_text_is_never_read_as_a_file()
    {
        var secret = Out("segredo.txt");
        File.WriteAllText(secret, "linha 1\nlinha 2\nlinha 3\nlinha 4\nlinha 5\n");
        var settings = new MagickReadSettings { FontPointsize = 20 };
        using var safe = new MagickImage("label:" + ImageOps.LiteralLabel("@" + secret), settings);
        using var oneLine = new MagickImage("label:x", settings);
        Assert.Equal(oneLine.Height, safe.Height);

        // Sem escape, o ImageMagick abriria o arquivo (Linux) ou recusaria pela política de segurança (Windows).
        try
        {
            using var raw = new MagickImage("label:@" + secret, settings);
            Assert.True(raw.Height > oneLine.Height * 3);
        }
        catch (MagickPolicyErrorException) { }

        Assert.Equal("100%% \\\\n", ImageOps.LiteralLabel("100% \\n"));
    }

    // ---- Cor ----

    private string MakeCmykJpeg(string name)
    {
        var path = Out(name);
        using var image = new MagickImage(MagickColors.SteelBlue, 200, 150);
        image.TransformColorSpace(ColorProfiles.SRGB, ColorProfiles.USWebCoatedSWOP);
        image.Write(path, MagickFormat.Jpeg);
        return path;
    }

    [Fact]
    public async Task Cmyk_becomes_rgb_and_color_profile_is_kept_when_stripping()
    {
        var cmyk = MakeCmykJpeg("grafica.jpg");
        using (var check = new MagickImage(cmyk)) Assert.Equal(ColorSpace.CMYK, check.ColorSpace);
        var rgb = (await ImageToolRunner.RunPerFileAsync("rotate-image", cmyk, new ImageToolSettings { Rotation = 180 }))[0];
        using (var check = new MagickImage(rgb))
        {
            Assert.Equal(ColorSpace.sRGB, check.ColorSpace);
            var pixel = check.GetPixels().GetPixel(100, 75).ToColor()!;
            Assert.InRange(pixel.B, (byte)150, (byte)230); // continua azul (SteelBlue = 70,130,180)
        }

        // Foto com perfil Adobe RGB e GPS: remover metadados tira o GPS, mas não o perfil (as cores mudariam).
        var adobe = Out("adobe.jpg");
        using (var image = new MagickImage(MagickColors.SteelBlue, 200, 150))
        {
            image.SetProfile(ColorProfiles.AdobeRGB1998);
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.GPSLatitudeRef, "S");
            image.SetProfile(exif);
            image.Write(adobe, MagickFormat.Jpeg);
        }
        var stripped = (await ImageToolRunner.RunPerFileAsync("strip-exif", adobe, new ImageToolSettings()))[0];
        using (var check = new MagickImage(stripped))
        {
            Assert.Null(check.GetExifProfile());
            Assert.Contains("Adobe", check.GetColorProfile()?.Description ?? "");
        }
    }

    // ---- Imagens enormes ----

    /// <summary>PNG só com cabeçalho: declara um tamanho enorme sem ocupar memória (como uma "bomba" de descompressão).</summary>
    private string FakeHugePng(string name, uint w, uint h)
    {
        var path = Out(name);
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string type, byte[] data)
        {
            var len = BitConverter.GetBytes((uint)data.Length); Array.Reverse(len); ms.Write(len);
            var body = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            ms.Write(body);
            var crc = BitConverter.GetBytes(Crc32(body)); Array.Reverse(crc); ms.Write(crc);
        }
        byte[] Be(uint v) { var b = BitConverter.GetBytes(v); Array.Reverse(b); return b; }
        Chunk("IHDR", [.. Be(w), .. Be(h), 8, 2, 0, 0, 0]);
        using (var z = new MemoryStream())
        {
            using (var zlib = new System.IO.Compression.ZLibStream(z, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
                zlib.Write(new byte[16]);
            Chunk("IDAT", z.ToArray());
        }
        Chunk("IEND", []);
        File.WriteAllBytes(path, ms.ToArray());
        return path;
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }

    [Fact]
    public async Task Huge_images_are_refused_with_a_clear_message()
    {
        var huge = FakeHugePng("panorama.png", 30_000, 20_000); // 600 MP
        var ex = await Assert.ThrowsAsync<ConversionException>(() =>
            ImageToolRunner.RunPerFileAsync("resize-image", huge, new ImageToolSettings()));
        Assert.Contains("600 megapixels", ex.Message);

        // Juntar confere o tamanho final pelo cabeçalho, antes de abrir qualquer imagem.
        var a = FakeHugePng("a.png", 12_000, 14_000);
        var b = FakeHugePng("b.png", 12_000, 14_000);
        var combined = await Assert.ThrowsAsync<ConversionException>(() =>
            ImageToolRunner.RunCombinedAsync("combine-images", [a, b], new ImageToolSettings()));
        Assert.Contains("imagem final", combined.Message);

        // Ampliar 1000% uma foto de 12 MP daria 1.200 MP.
        Assert.Throws<ConversionException>(() => ImageOps.ResizedSize(4000, 3000, ResizeMode.Percent, 1000));
        Assert.Equal((8000u, 6000u), ImageOps.ResizedSize(4000, 3000, ResizeMode.Percent, 200));
    }

    [Fact]
    public async Task Combine_uses_the_photo_as_it_is_shown()
    {
        // Foto de celular gravada deitada (600x400) com tag para ficar em pé: entra como 400x600.
        var standing = MakeJpeg("empe.jpg", 600, 400, orientation: OrientationTag.RightTop);
        var other = MakeJpeg("outra.jpg", 400, 300);
        var side = await ImageToolRunner.RunCombinedAsync("combine-images", [standing, other],
            new ImageToolSettings { CombineVertical = false });
        // Altura comum = 300: a foto em pé vira 200x300 e a outra fica 400x300.
        Assert.Equal((600u, 300u), Size(side[0]));
    }

    [Fact]
    public void Every_runner_tool_is_available_in_catalog() =>
        Assert.All(ImageToolRunner.ToolIds, id => Assert.True(Multility.Core.Tools.ToolCatalog.ById(id)?.IsAvailable));
}
