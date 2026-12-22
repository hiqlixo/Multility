using System.Text;
using ImageMagick;
using Multility.Core.Images;
using Multility.Core.Pdf;
using PdfSharp.Drawing;

namespace Multility.Core.Tests;

/// <summary>Roda só se o Ghostscript estiver instalado (no Linux: pacote ghostscript).</summary>
public sealed class GhostscriptFactAttribute : FactAttribute
{
    public GhostscriptFactAttribute()
    {
        if (PdfCompressor.LocateGhostscript() is null) Skip = "Ghostscript não encontrado (defina MULTILITY_GHOSTSCRIPT ou instale ghostscript).";
    }
}

/// <summary>
/// Roda só com fotos RAW reais à mão: arquivos em .github/amostras/raw/ ou na pasta de MULTILITY_RAW_SAMPLES.
/// Sem amostra, a leitura fica coberta pelo DNG mínimo montado no próprio teste.
/// </summary>
public sealed class RawSamplesFactAttribute : FactAttribute
{
    public RawSamplesFactAttribute()
    {
        if (ConversoesImagemPdfTests.RawSamples().Count == 0)
        {
            Skip = "Sem fotos RAW de amostra (.github/amostras/raw/ ou MULTILITY_RAW_SAMPLES).";
        }
    }
}

/// <summary>Conversor: fotos RAW, saídas novas de imagem (JPEG XL, JPEG 2000, TGA, QOI) e PDF → texto, PDF/A e cinza.</summary>
public sealed class ConversoesImagemPdfTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mlt-conv-a-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Out(string name) => Path.Combine(_dir, name);

    // ---- Reconhecimento ----

    [Theory]
    [InlineData("IMG_0001.CR2")]
    [InlineData("IMG_0002.cr3")]
    [InlineData("DSC_0003.NEF")]
    [InlineData("DSC_0004.nrw")]
    [InlineData("DSC00005.ARW")]
    [InlineData("DSCF0006.RAF")]
    [InlineData("P0007.ORF")]
    [InlineData("P1000008.RW2")]
    [InlineData("IMGP0009.PEF")]
    [InlineData("SAM_0010.SRW")]
    [InlineData("foto.dng")]
    [InlineData("textura.jp2")]
    [InlineData("sprite.TGA")]
    [InlineData("quadro.qoi")]
    public void New_image_inputs_are_images(string path)
    {
        Assert.Equal(SourceKind.Image, AutoConvert.Detect(path));
        Assert.Equal(FileKind.Image, FileKinds.Detect(path));
        Assert.Equal(MediaKind.Image, Formats.KindOf(path));
    }

    [Theory]
    [InlineData("a.nef", true)]
    [InlineData("C:\\Fotos\\b.DNG", true)]
    [InlineData("c.tif", false)]
    [InlineData("d.raw", false)]
    [InlineData("e.jpg", false)]
    public void Recognizes_camera_raw(string path, bool expected) => Assert.Equal(expected, Formats.IsCameraRaw(path));

    [Fact]
    public void Image_block_offers_the_new_outputs_and_raw_defaults_to_jpg()
    {
        var ids = AutoConvert.TargetsFor(SourceKind.Image).Select(f => f.Id).ToList();
        Assert.Contains("jxl", ids);
        Assert.Contains("jp2", ids);
        Assert.Contains("tga", ids);
        Assert.Contains("qoi", ids);
        Assert.All(ids.Where(i => i is "jxl" or "jp2" or "tga" or "qoi"), id => Assert.Equal(MediaKind.Image, Formats.ById(id).Kind));

        // Foto RAW: JPG, como no HEIC (um PNG de 24 MP passaria de 50 MB).
        Assert.Equal("jpg", AutoConvert.DefaultFor(SourceKind.Image, ["IMG_1.CR2"]).Id);
        Assert.Equal("jpg", AutoConvert.DefaultFor(SourceKind.Image, ["a.png", "b.nef"]).Id);
        Assert.Equal("png", AutoConvert.DefaultFor(SourceKind.Image, ["a.jp2"]).Id);
    }

    [Theory]
    [InlineData("raw")]
    [InlineData("dng")]
    [InlineData("jpeg xl")]
    [InlineData("pdf/a")]
    [InlineData("pdf para texto")]
    public void Search_finds_the_converter_for_the_new_conversions(string query) =>
        Assert.Contains(Tools.ToolCatalog.Search(query).Take(3), t => t.Id == Tools.ToolCatalog.ConverterId);

    // ---- Saídas novas de imagem ----

    [Theory]
    [InlineData("jxl", MagickFormat.Jxl)]
    [InlineData("jp2", MagickFormat.Jp2)]
    [InlineData("tga", MagickFormat.Tga)]
    [InlineData("qoi", MagickFormat.Qoi)]
    public async Task Writes_new_image_formats_keeping_transparency(string id, MagickFormat expected)
    {
        var png = Out("logo.png");
        using (var img = new MagickImage(new MagickColor("#FF000080"), 120, 80))
        {
            img.Draw(new ImageMagick.Drawing.DrawableFillColor(MagickColors.Blue), new ImageMagick.Drawing.DrawableRectangle(10, 10, 60, 40));
            img.Write(png, MagickFormat.Png);
        }

        var output = Assert.Single(await AutoConvert.ConvertAsync(png, Formats.ById(id), new ConversionOptions { Quality = 80 }));
        Assert.Equal("logo." + id, Path.GetFileName(output));

        using var back = new MagickImage(output);
        Assert.Equal(expected, back.Format);
        Assert.Equal((120u, 80u), (back.Width, back.Height));
        Assert.True(back.HasAlpha);
        var corner = back.GetPixels().GetPixel(100, 70).ToColor()!;
        Assert.InRange(corner.A, 110, 145); // meio transparente continua meio transparente
        var blue = back.GetPixels().GetPixel(30, 25).ToColor()!;
        Assert.True(blue.B > 200 && blue.R < 60, $"azul virou {blue}");
    }

    [Theory]
    [InlineData(MagickFormat.Jp2, "jp2")]
    [InlineData(MagickFormat.Tga, "tga")]
    [InlineData(MagickFormat.Qoi, "qoi")]
    public async Task Reads_new_image_inputs(MagickFormat format, string ext)
    {
        var input = Out("entrada." + ext);
        using (var img = new MagickImage(MagickColors.SeaGreen, 50, 30)) img.Write(input, format);

        var output = Assert.Single(await AutoConvert.ConvertAsync(input, Formats.ById("png"), new ConversionOptions()));
        using var back = new MagickImage(output);
        Assert.Equal(MagickFormat.Png, back.Format);
        Assert.Equal((50u, 30u), (back.Width, back.Height));
    }

    // ---- Fotos RAW ----

    [Fact]
    public async Task Develops_a_dng_upright_in_srgb_8_bit()
    {
        // Orientação 6 (girar 90° no sentido horário): o quadrado vermelho de cima à esquerda vai para cima à direita.
        var dng = Out("foto.dng");
        File.WriteAllBytes(dng, MinimalDng(64, 48, orientation: 6));
        Assert.Equal(SourceKind.Image, AutoConvert.Detect(dng));
        Assert.Equal(1, ImageLimits.Check(dng));

        var png = Assert.Single(await AutoConvert.ConvertAsync(dng, Formats.ById("png"), new ConversionOptions()));
        using (var img = new MagickImage(png))
        {
            Assert.Equal((48u, 64u), (img.Width, img.Height));
            Assert.True(img.Depth <= 8, $"PNG com {img.Depth} bits por canal"); // o RAW vem em 16 bits; o PNG não precisa
            var pixels = img.GetPixels();
            var red = pixels.GetPixel(44, 3).ToColor()!;
            var gray = pixels.GetPixel(3, 3).ToColor()!;
            Assert.True(red.R > 180 && red.G < 100 && red.B < 100, $"esperava vermelho em cima à direita, veio {red}");
            Assert.True(Math.Abs(gray.R - gray.B) < 25, $"esperava cinza em cima à esquerda, veio {gray}");
        }

        var jpg = Assert.Single(await AutoConvert.ConvertAsync(dng, Formats.ById("jpg"), new ConversionOptions()));
        using var j = new MagickImage(jpg);
        Assert.Equal(MagickFormat.Jpeg, j.Format);
        Assert.Equal((48u, 64u), (j.Width, j.Height));
    }

    [Fact]
    public async Task Damaged_raw_gives_a_clear_message()
    {
        var bad = Out("IMG_9999.CR2");
        File.WriteAllBytes(bad, [0x49, 0x49, 0x2A, 0x00, 0x08, 0, 0, 0, 0, 0, 0, 0]);
        var ex = await Assert.ThrowsAsync<ConversionException>(() =>
            AutoConvert.ConvertAsync(bad, Formats.ById("jpg"), new ConversionOptions()));
        Assert.Contains("RAW", ex.Message);
        Assert.Contains("IMG_9999.CR2", ex.Message);
        Assert.Equal(["IMG_9999.CR2"], Directory.GetFiles(_dir).Select(Path.GetFileName));
    }

    [RawSamplesFact]
    public async Task Develops_real_raw_samples()
    {
        foreach (var sample in RawSamples())
        {
            var input = Out(Path.GetFileName(sample));
            File.Copy(sample, input);
            var jpg = Assert.Single(await AutoConvert.ConvertAsync(input, Formats.ById("jpg"), new ConversionOptions()));
            using var img = new MagickImage(jpg);
            Assert.True(img.Width > 640 && img.Height > 480, $"{Path.GetFileName(sample)} saiu com {img.Width}x{img.Height} (miniatura?)");
        }
    }

    internal static IReadOnlyList<string> RawSamples()
    {
        var dirs = new List<string>();
        if (Environment.GetEnvironmentVariable("MULTILITY_RAW_SAMPLES") is { Length: > 0 } env) dirs.Add(env);
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ".github", "amostras", "raw");
            if (Directory.Exists(candidate)) { dirs.Add(candidate); break; }
        }
        return dirs.Where(Directory.Exists).SelectMany(Directory.GetFiles).Where(Formats.IsCameraRaw).ToList();
    }

    /// <summary>
    /// DNG "LinearRaw" mínimo (já demosaicado, 16 bits por canal, sem compressão), que o LibRaw abre como qualquer DNG:
    /// fundo cinza com um quadrado vermelho no quarto de cima à esquerda. O ImageMagick não grava DNG, por isso é montado à mão.
    /// </summary>
    internal static byte[] MinimalDng(int w, int h, ushort orientation)
    {
        var pixels = new byte[w * h * 6];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var red = x < w / 2 && y < h / 2;
                ushort[] rgb = red ? [50000, 2000, 2000] : [12000, 12000, 12000];
                var i = (y * w + x) * 6;
                for (var c = 0; c < 3; c++) BitConverter.GetBytes(rgb[c]).CopyTo(pixels, i + 2 * c);
            }
        }

        static byte[] Shorts(params ushort[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();
        static byte[] Longs(params uint[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();
        static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s + "\0");
        static byte[] SRationals(params double[] v) =>
            v.SelectMany(d => BitConverter.GetBytes((int)Math.Round(d * 10000)).Concat(BitConverter.GetBytes(10000))).ToArray();
        static byte[] Rationals(params double[] v) =>
            v.SelectMany(d => BitConverter.GetBytes((uint)Math.Round(d * 10000)).Concat(BitConverter.GetBytes(10000u))).ToArray();

        const ushort Byte = 1, AsciiType = 2, Short = 3, Long = 4, Rational = 5, SRational = 10;
        const ushort StripOffsets = 273;
        var make = Ascii("Multility");
        var model = Ascii("Teste");
        var unique = Ascii("Multility Teste");
        // Etiquetas em ordem crescente, como o TIFF exige.
        (ushort Tag, ushort Type, uint Count, byte[] Data)[] entries =
        [
            (254, Long, 1, Longs(0)),
            (256, Long, 1, Longs((uint)w)),
            (257, Long, 1, Longs((uint)h)),
            (258, Short, 3, Shorts(16, 16, 16)),
            (259, Short, 1, Shorts(1)),
            (262, Short, 1, Shorts(34892)), // LinearRaw
            (271, AsciiType, (uint)make.Length, make),
            (272, AsciiType, (uint)model.Length, model),
            (StripOffsets, Long, 1, Longs(0)),
            (274, Short, 1, Shorts(orientation)),
            (277, Short, 1, Shorts(3)),
            (278, Long, 1, Longs((uint)h)),
            (279, Long, 1, Longs((uint)pixels.Length)),
            (284, Short, 1, Shorts(1)),
            (50706, Byte, 4, [1, 4, 0, 0]), // DNGVersion 1.4
            (50708, AsciiType, (uint)unique.Length, unique),
            (50717, Long, 1, Longs(65535)), // WhiteLevel
            // ColorMatrix1 (XYZ → câmera): a matriz do sRGB linear, para a "câmera" já ser sRGB.
            (50721, SRational, 9, SRationals(3.2406, -1.5372, -0.4986, -0.9689, 1.8758, 0.0415, 0.0557, -0.2040, 1.0570)),
            (50728, Rational, 3, Rationals(1, 1, 1)), // AsShotNeutral
            (50778, Short, 1, Shorts(21)), // CalibrationIlluminant1 = D65
        ];

        var dataOffset = 8u + 2u + (uint)entries.Length * 12u + 4u;
        using var blobs = new MemoryStream();
        var values = new List<byte[]>();
        foreach (var e in entries)
        {
            if (e.Data.Length <= 4)
            {
                var v = new byte[4];
                e.Data.CopyTo(v, 0);
                values.Add(v);
            }
            else
            {
                values.Add(BitConverter.GetBytes(dataOffset + (uint)blobs.Length));
                blobs.Write(e.Data);
                if (blobs.Length % 2 == 1) blobs.WriteByte(0);
            }
        }
        var pixelOffset = dataOffset + (uint)blobs.Length;

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write("II"u8);
        bw.Write((ushort)42);
        bw.Write(8u);
        bw.Write((ushort)entries.Length);
        for (var i = 0; i < entries.Length; i++)
        {
            bw.Write(entries[i].Tag);
            bw.Write(entries[i].Type);
            bw.Write(entries[i].Count);
            bw.Write(entries[i].Tag == StripOffsets ? BitConverter.GetBytes(pixelOffset) : values[i]);
        }
        bw.Write(0u);
        bw.Write(blobs.ToArray());
        bw.Write(pixels);
        bw.Flush();
        return ms.ToArray();
    }

    // ---- PDF: grupo "Documento" ----

    [Fact]
    public void Pdf_block_has_documento_group_only_with_ghostscript()
    {
        var with = AutoConvert.PdfGroups(hasGhostscript: true);
        Assert.Equal(["Imagens", "Documento"], with.Select(g => g.Label));
        Assert.Equal(["pdf-txt", "pdf-pdfa", "pdf-gray"], with[1].Formats.Select(f => f.Id));
        Assert.All(with[1].Formats, f => Assert.Equal(MediaKind.Unknown, f.Kind));
        Assert.DoesNotContain(Formats.All, f => f.Id.StartsWith("pdf-", StringComparison.Ordinal));

        var without = AutoConvert.PdfGroups(hasGhostscript: false);
        Assert.Equal(["Imagens"], without.Select(g => g.Label));

        Assert.False(AutoConvert.CanConvert(SourceKind.Image, PdfTargets.Text));
        Assert.Equal("png", AutoConvert.DefaultFor(SourceKind.Pdf, ["a.pdf"]).Id); // o padrão continua imagem
    }

    [GhostscriptFact]
    public void Parses_diagnostic_choices_for_documento()
    {
        Assert.Equal("pdf-txt", AutoConvert.ParseChoices("pdf:pdf-txt")[SourceKind.Pdf].Id);
        var bare = AutoConvert.ParseChoices("pdf-pdfa");
        Assert.Equal([SourceKind.Pdf], bare.Keys);
        Assert.Empty(AutoConvert.ParseChoices("image:pdf-gray"));
        Assert.Same(PdfTargets.Gray, AutoConvert.FindFormat("PDF-GRAY"));
        Assert.Equal("webp", AutoConvert.FindFormat("webp")?.Id);
    }

    [GhostscriptFact]
    public async Task Pdf_to_text_is_utf8_with_bom_and_crlf()
    {
        var pdf = OcrSamples.TextPdf(Out("laudo.pdf"), "Paciente: José Antônio — ação nº 3", "Conclusão: exame sem alterações");

        var output = Assert.Single(await AutoConvert.ConvertAsync(pdf, PdfTargets.Text, new ConversionOptions()));
        Assert.Equal(Out("laudo.txt"), output);

        var bytes = File.ReadAllBytes(output);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Contains("José Antônio", text);
        Assert.Contains("Conclusão: exame sem alterações", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
        Assert.False(text.StartsWith(' '), "a margem esquerda comum deveria sair");
        Assert.Contains("nº 3\r\n\r\n\r\nConclusão", text); // páginas separadas por duas linhas em branco

        // De novo: não sobrescreve.
        var second = Assert.Single(await AutoConvert.ConvertAsync(pdf, PdfTargets.Text, new ConversionOptions()));
        Assert.Equal(Out("laudo (1).txt"), second);
    }

    [GhostscriptFact]
    public async Task Pdf_without_text_suggests_ocr()
    {
        var pdf = Out("escaneado.pdf");
        var png = Out("pagina.png");
        using (var img = new MagickImage(MagickColors.White, 200, 280)) img.Write(png, MagickFormat.Png);
        PdfOps.ImagesToPdf([png], pdf, ImagePageSize.FitImage);

        var ex = await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(pdf, PdfTargets.Text, new ConversionOptions()));
        Assert.Contains("escaneado", ex.Message);
        Assert.Contains("OCR", ex.Message);
        Assert.False(File.Exists(Out("escaneado.txt")));
    }

    [Fact]
    public void Images_to_pdf_accepts_black_and_white_png()
    {
        // O ImageMagick grava PNG de 1 bit para imagens em preto e branco (digitalizações), que o PDFsharp não lia.
        var png = Out("digitalizacao.png");
        using (var img = new MagickImage(MagickColors.White, 200, 280))
        {
            img.Draw(new ImageMagick.Drawing.DrawableFillColor(MagickColors.Black), new ImageMagick.Drawing.DrawableRectangle(20, 20, 180, 60));
            img.Write(png, MagickFormat.Png);
        }
        PdfOps.ImagesToPdf([png], Out("digitalizacao.pdf"), ImagePageSize.A4);
        Assert.Equal(1, PdfOps.PageCount(Out("digitalizacao.pdf")));
    }

    [GhostscriptFact]
    public async Task Pdf_to_pdfa_embeds_the_output_intent()
    {
        var pdf = OcrSamples.TextPdf(Out("contrato.pdf"), "Página um", "Página dois");

        var output = Assert.Single(await AutoConvert.ConvertAsync(pdf, PdfTargets.PdfA, new ConversionOptions()));
        Assert.Equal(Out("contrato_pdfa.pdf"), output);
        var raw = Encoding.Latin1.GetString(File.ReadAllBytes(output));
        Assert.StartsWith("%PDF-", raw);
        Assert.Matches("pdfaid:part=['\"]2['\"]", raw);
        Assert.Matches("pdfaid:conformance=['\"]B['\"]", raw);
        Assert.Equal(2, PdfOps.PageCount(output));

        // O Ghostscript mais novo (o do Windows) guarda o OutputIntent num fluxo de objetos comprimido:
        // procura pela estrutura do PDF, não pelo texto cru.
        using var doc = PdfSharp.Pdf.IO.PdfReader.Open(output, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        var intents = doc.Internals.Catalog.Elements.GetArray("/OutputIntents");
        Assert.NotNull(intents);
        var intent = intents!.Elements.GetDictionary(0);
        Assert.NotNull(intent);
        Assert.Equal("/GTS_PDFA1", intent!.Elements.GetName("/S"));
    }

    [GhostscriptFact]
    public async Task Pdf_to_gray_removes_color()
    {
        var pdf = Out("colorido.pdf");
        using (var doc = new PdfSharp.Pdf.PdfDocument())
        {
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(200);
            page.Height = XUnit.FromPoint(200);
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawRectangle(XBrushes.Red, 0, 0, 200, 100);
            gfx.DrawRectangle(XBrushes.Blue, 0, 100, 200, 100);
            doc.Save(pdf);
        }

        var output = Assert.Single(await AutoConvert.ConvertAsync(pdf, PdfTargets.Gray, new ConversionOptions()));
        Assert.Equal(Out("colorido_cinza.pdf"), output);
        Assert.Equal(1, PdfOps.PageCount(output));

        var pngs = PdfOps.ToImages(output, RasterFormat.Png, 36, null,
            (suffix, ext) => Out("render" + suffix + ext), null, CancellationToken.None);
        using var img = new MagickImage(Assert.Single(pngs));
        var pixels = img.GetPixels();
        foreach (var (x, y) in new[] { (img.Width / 2, img.Height / 4), (img.Width / 2, img.Height * 3 / 4) })
        {
            var c = pixels.GetPixel((int)x, (int)y).ToColor()!;
            Assert.True(Math.Abs(c.R - c.G) <= 3 && Math.Abs(c.G - c.B) <= 3, $"pixel ({x},{y}) ainda colorido: {c}");
        }
    }

    [GhostscriptFact]
    public async Task Password_protected_pdf_gets_a_clear_message()
    {
        var plain = OcrSamples.TextPdf(Out("plain.pdf"), "Sigiloso");
        var locked = Out("trancado.pdf");
        await PdfSecurity.ProtectAsync(plain, locked, "segredo", allowPrint: true, allowCopy: true);

        foreach (var target in PdfTargets.All)
        {
            var ex = await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(locked, target, new ConversionOptions()));
            Assert.Contains("senha", ex.Message);
            Assert.Contains("Desbloquear PDF", ex.Message);
        }
        Assert.Equal(["plain.pdf", "trancado.pdf"], Directory.GetFiles(_dir).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task Missing_ghostscript_gives_a_clear_message()
    {
        var pdf = OcrSamples.TextPdf(Out("a.pdf"), "x");
        var ex = await Assert.ThrowsAsync<ConversionException>(() =>
            PdfConverter.ConvertAsync(pdf, PdfTargets.Text, null, gs: null, null, CancellationToken.None));
        Assert.Contains("Ghostscript", ex.Message);
    }

    [GhostscriptFact]
    public async Task Canceling_kills_ghostscript_and_cleans_up()
    {
        var marker = Guid.NewGuid().ToString("N");
        var pdf = OcrSamples.TextPdf(Out("grande.pdf"), Enumerable.Range(1, 150).Select(i => $"{marker} página {i}").ToArray());
        var size = new FileInfo(pdf).Length;

        using var cts = new CancellationTokenSource();
        // Cancela assim que o Ghostscript começa a processar as páginas (a primeira notícia de progresso depois da cópia).
        var progress = new SyncProgress(v => { if (v > 0.02) cts.Cancel(); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            AutoConvert.ConvertAsync(pdf, PdfTargets.PdfA, new ConversionOptions(), progress, cts.Token));

        Assert.Equal(["grande.pdf"], Directory.GetFiles(_dir).Select(Path.GetFileName));
        // A pasta temporária do Ghostscript (com a cópia "entrada.pdf" deste PDF) foi apagada.
        var leftovers = Directory.GetDirectories(Path.GetTempPath(), "multility-pdf-*")
            .Select(d => Path.Combine(d, ToolWorkspace.InputName))
            .Where(f => File.Exists(f) && new FileInfo(f).Length == size && File.ReadAllBytes(f).AsSpan().SequenceEqual(File.ReadAllBytes(pdf)));
        Assert.Empty(leftovers);
    }

    [Theory]
    [InlineData("    Laudo\r\n      item\r\n", "Laudo\r\n  item\r\n")]
    [InlineData("   \n \f  \n", "")]
    [InlineData("a\n\n\n\n\nb\n", "a\r\n\r\n\r\nb\r\n")]
    public void Tidies_txtwrite_output(string raw, string expected) => Assert.Equal(expected, PdfConverter.Tidy(raw));

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
