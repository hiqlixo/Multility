using ImageMagick;
using Multility.Core.Pdf;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Multility.Core.Tests;

public class PageRangesTests
{
    [Theory]
    [InlineData("1-3, 5", 10, "1-3|5")]
    [InlineData("8-", 10, "8-10")]
    [InlineData("-2", 10, "1-2")]
    [InlineData("2 a 4; 7", 10, "2-4|7")]
    [InlineData(" 3 ", 3, "3")]
    [InlineData("1 - 3", 10, "1-3")]          // antes virava "1", "todas" e "3"
    [InlineData("2 -5, 8 -", 10, "2-5|8-10")]
    [InlineData("2 até 4 e 7", 10, "2-4|7")]
    public void Parses_ranges(string text, int count, string expected) =>
        Assert.Equal(expected, string.Join("|", PageRanges.Parse(text, count)));

    [Theory]
    [InlineData("", 5)]
    [InlineData("0", 5)]
    [InlineData("6", 5)]
    [InlineData("4-2", 5)]
    [InlineData("x", 5)]
    public void Rejects_invalid(string text, int count) =>
        Assert.Throws<ConversionException>(() => PageRanges.Parse(text, count));

    [Fact]
    public void Chunks_cover_all_pages() =>
        Assert.Equal("1-3|4-6|7", string.Join("|", PageRanges.Chunks(7, 3)));
}

public class OutputSuffixTests
{
    [Fact]
    public void Adds_suffix_beside_original_and_never_overwrites()
    {
        var dir = Path.GetTempPath();
        var input = Path.Combine(dir, "exame.pdf");
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(dir, "exame_juntado.pdf") };
        Assert.Equal(Path.Combine(dir, "exame_juntado (1).pdf"), OutputPaths.WithSuffix(input, "_juntado", ".pdf", null, taken.Contains));
        Assert.Equal(Path.Combine(dir, "exame_p1.png"), OutputPaths.WithSuffix(input, "_p1", "png", null, _ => false));
    }
}

public sealed class PdfOpsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("multility-pdf-").FullName;

    public void Dispose() => TestFiles.DeleteDir(_dir);

    /// <summary>PDF de teste: a página i tem largura 100 + i, para identificar a ordem depois.</summary>
    private string MakePdf(string name, int pages, int widthBase = 100)
    {
        var path = Path.Combine(_dir, name);
        using var doc = new PdfDocument();
        for (var i = 1; i <= pages; i++)
        {
            var page = doc.AddPage();
            page.Width = PdfSharp.Drawing.XUnit.FromPoint(widthBase + i);
            page.Height = PdfSharp.Drawing.XUnit.FromPoint(400);
        }
        doc.Save(path);
        return path;
    }

    private static int[] Widths(string path)
    {
        using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        return doc.Pages.Cast<PdfPage>().Select(p => (int)Math.Round(p.MediaBox.Width)).ToArray();
    }

    private string Out(string name) => Path.Combine(_dir, name);

    [Fact]
    public void Merge_keeps_order_and_accepts_images()
    {
        var a = MakePdf("a.pdf", 2, 100);
        var b = MakePdf("b.pdf", 1, 200);
        var img = Path.Combine(_dir, "foto.png");
        using (var image = new MagickImage(MagickColors.Red, 96, 48)) image.Write(img);

        PdfOps.Merge([b, a, img], Out("m.pdf"));

        var widths = Widths(Out("m.pdf"));
        Assert.Equal([201, 101, 102, 72], widths); // 96 px a 96 dpi = 72 pt
    }

    [Fact]
    public void Split_each_page_and_ranges()
    {
        var a = MakePdf("a.pdf", 5);
        var each = PdfOps.Split(a, SplitMode.EachPage, null, 0, s => Out("a" + s + ".pdf"));
        Assert.Equal(5, each.Count);
        Assert.EndsWith("a_p1.pdf", each[0]);

        var ranges = PdfOps.Split(a, SplitMode.Ranges, "1-2, 4-", 0, s => Out("r" + s + ".pdf"));
        Assert.Equal([101, 102], Widths(ranges[0]));
        Assert.Equal([104, 105], Widths(ranges[1]));

        var extract = PdfOps.Split(a, SplitMode.Extract, "5, 1", 0, s => Out("e" + s + ".pdf"));
        Assert.Single(extract);
        Assert.Equal([101, 105], Widths(extract[0]));
        Assert.EndsWith("e_p1_5.pdf", extract[0]);
    }

    [Fact]
    public void Delete_pages_and_refuse_deleting_all()
    {
        var a = MakePdf("a.pdf", 4);
        PdfOps.DeletePages(a, "2-3", Out("d.pdf"));
        Assert.Equal([101, 104], Widths(Out("d.pdf")));
        Assert.Throws<ConversionException>(() => PdfOps.DeletePages(a, "1-", Out("d2.pdf")));
        Assert.False(File.Exists(Out("d2.pdf")));
    }

    [Fact]
    public void Rotate_selected_pages()
    {
        var a = MakePdf("a.pdf", 3);
        PdfOps.Rotate(a, 90, "2", Out("rot.pdf"));
        using var doc = PdfReader.Open(Out("rot.pdf"), PdfDocumentOpenMode.Import);
        Assert.Equal([0, 90, 0], doc.Pages.Cast<PdfPage>().Select(p => p.Rotate).ToArray());
    }

    [Fact]
    public void Interleave_front_and_reversed_back()
    {
        var front = MakePdf("f.pdf", 3, 100);   // 101 102 103
        var back = MakePdf("b.pdf", 3, 200);    // digitalizado de trás pra frente: 201 = verso da página 3
        PdfOps.Interleave(front, back, backReversed: true, Out("i.pdf"));
        Assert.Equal([101, 203, 102, 202, 103, 201], Widths(Out("i.pdf")));
    }

    [Fact]
    public void Images_to_pdf_on_a4()
    {
        var img = Path.Combine(_dir, "paisagem.jpg");
        using (var image = new MagickImage(MagickColors.Blue, 1200, 800)) image.Write(img);
        PdfOps.ImagesToPdf([img], Out("a4.pdf"), ImagePageSize.A4);
        Assert.Equal([842], Widths(Out("a4.pdf"))); // A4 paisagem
    }

    [Fact]
    public void Page_numbers_are_drawn_upright_on_rotated_pages()
    {
        var a = MakePdf("a.pdf", 2);
        PdfOps.Rotate(a, 90, "1", Out("rot.pdf"));
        PdfOps.AddPageNumbers(Out("rot.pdf"), Out("num.pdf"), NumberPosition.BottomRight, "{n} de {total}");

        var images = PdfOps.ToImages(Out("num.pdf"), RasterFormat.Png, 72, "1", (s, e) => Out("num" + s + e));
        using var page = new MagickImage(images[0]);
        // Página 1 aparece deitada (400 x 101). O número deve ficar no canto inferior direito, como foi pedido.
        Assert.True(page.Width > page.Height);
        var (cx, cy) = DarkCentroid(page);
        Assert.True(cx > page.Width * 0.6, $"x={cx} de {page.Width}");
        Assert.True(cy > page.Height * 0.5, $"y={cy} de {page.Height}");
    }

    [Fact]
    public void Watermark_and_to_images()
    {
        var a = MakePdf("a.pdf", 2);
        PdfOps.AddWatermark(a, Out("w.pdf"), "CONFIDENCIAL", 0.3, diagonal: true);
        var images = PdfOps.ToImages(Out("w.pdf"), RasterFormat.Jpeg, 96, null, (s, e) => Out("w" + s + e));
        Assert.Equal(2, images.Count);
        Assert.All(images, p => Assert.True(new FileInfo(p).Length > 0));
        using var page = new MagickImage(images[0]);
        var (cx, cy) = DarkCentroid(page, threshold: 0.95);
        Assert.InRange(cx, page.Width * 0.3, page.Width * 0.7);
        Assert.InRange(cy, page.Height * 0.3, page.Height * 0.7);
    }

    [Fact]
    public void Page_numbers_stay_inside_the_crop_box()
    {
        // Página com MediaBox 600x800 recortada (CropBox) para 400x600 no meio: o número ia para fora da área visível.
        var path = Out("crop.pdf");
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            page.Width = PdfSharp.Drawing.XUnit.FromPoint(600);
            page.Height = PdfSharp.Drawing.XUnit.FromPoint(800);
            page.CropBox = new PdfRectangle(new PdfSharp.Drawing.XPoint(100, 100), new PdfSharp.Drawing.XPoint(500, 700));
            doc.Save(path);
        }
        PdfOps.AddPageNumbers(path, Out("crop_n.pdf"), NumberPosition.BottomRight, "{n} de {total}");

        var images = PdfOps.ToImages(Out("crop_n.pdf"), RasterFormat.Png, 72, null, (s, e) => Out("crop" + s + e));
        using var image = new MagickImage(images[0]);
        Assert.Equal(400u, image.Width); // o PDFium mostra só a área recortada
        var (cx, cy) = DarkCentroid(image);
        Assert.True(cx > image.Width * 0.7, $"x={cx}");
        Assert.True(cy > image.Height * 0.8, $"y={cy}");
    }

    [Fact]
    public void Split_and_to_images_leave_nothing_when_canceled()
    {
        var a = MakePdf("a.pdf", 4);
        using var cts = new CancellationTokenSource();
        var cancelAfterFirst = new SyncProgress(_ => cts.Cancel());
        Assert.ThrowsAny<OperationCanceledException>(() =>
            PdfOps.Split(a, SplitMode.EachPage, null, 0, s => Out("s" + s + ".pdf"), cancelAfterFirst, cts.Token));
        Assert.Empty(Directory.GetFiles(_dir, "s_p*"));

        using var cts2 = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => PdfOps.ToImages(a, RasterFormat.Png, 50, null,
            (s, e) => Out("img" + s + e), new SyncProgress(_ => cts2.Cancel()), cts2.Token));
        Assert.Empty(Directory.GetFiles(_dir, "img_p*"));
    }

    [Fact]
    public void Garbage_pdf_has_clear_message_in_every_reader()
    {
        var bad = Out("ruim.pdf");
        File.WriteAllText(bad, "%PDF-1.4\nnão é um PDF de verdade\n");
        var ex1 = Assert.Throws<ConversionException>(() => PdfOps.PageCount(bad));
        var ex2 = Assert.Throws<ConversionException>(() => PdfOps.ToImages(bad, RasterFormat.Png, 50, null, (s, e) => Out("x" + s + e)));
        var ex3 = Assert.Throws<ConversionException>(() => PdfOps.Thumbnails(bad).ToList());
        Assert.All([ex1, ex2, ex3], ex => Assert.Contains("danificado", ex.Message));
    }

    [Fact]
    public void Thumbnails_come_one_per_page_and_fit_the_box()
    {
        var a = MakePdf("a.pdf", 3);
        var thumbs = PdfOps.Thumbnails(a, 120).ToList();
        Assert.Equal(3, thumbs.Count);
        using var first = new MagickImage(thumbs[0]);
        Assert.True(first.Width <= 120 && first.Height == 120);
    }

    [Theory]
    [InlineData(4032, 3024, 72, 72, 842, 631)]    // foto de celular: seria uma página de 1,4 m
    [InlineData(1920, 1080, 0, 0, 842, 474)]      // captura de tela sem DPI
    [InlineData(2480, 3508, 300, 300, 595, 842)]  // A4 digitalizado a 300 dpi: tamanho real
    [InlineData(96, 48, 0, 0, 72, 36)]            // imagem pequena: como antes (96 dpi)
    public void Image_page_size_never_gets_absurdly_large(int w, int h, double dpiX, double dpiY, int expectedW, int expectedH)
    {
        var (pw, ph) = PdfOps.ImageSizeInPoints(w, h, dpiX, dpiY);
        Assert.Equal(expectedW, (int)Math.Round(pw));
        Assert.Equal(expectedH, (int)Math.Round(ph));
    }

    [Fact]
    public void Multi_page_tiff_becomes_one_page_per_frame()
    {
        var tiff = Out("digitalizacao.tif");
        using (var frames = new MagickImageCollection())
        {
            for (var i = 0; i < 3; i++) frames.Add(new MagickImage(MagickColors.White, 200, 280));
            frames.Write(tiff);
        }
        PdfOps.ImagesToPdf([tiff], Out("tiff.pdf"), ImagePageSize.A4);
        Assert.Equal(3, PdfOps.PageCount(Out("tiff.pdf")));
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    [Fact]
    public void Missing_file_gives_friendly_error()
    {
        var ex = Assert.Throws<ConversionException>(() => PdfOps.Rotate(Out("nao-existe.pdf"), 90, null, Out("x.pdf")));
        Assert.Contains("não encontrado", ex.Message);
    }

    private static (double X, double Y) DarkCentroid(MagickImage image, double threshold = 0.6)
    {
        using var pixels = image.GetPixels();
        double sx = 0, sy = 0, n = 0;
        var channels = (int)image.ChannelCount;
        for (var y = 0; y < image.Height; y++)
        {
            var row = pixels.GetArea(0, y, image.Width, 1)!;
            for (var x = 0; x < image.Width; x++)
            {
                var r = row[x * channels] / 255.0;
                if (r < threshold) { sx += x; sy += y; n++; }
            }
        }
        Assert.True(n > 0, "Nada foi desenhado na página.");
        return (sx / n, sy / n);
    }
}

public sealed class PdfToolRunnerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("multility-runner-").FullName;

    public void Dispose() => TestFiles.DeleteDir(_dir);

    private string MakePdf(string name, int pages)
    {
        var path = Path.Combine(_dir, name);
        using var doc = new PdfDocument();
        for (var i = 0; i < pages; i++) doc.AddPage();
        doc.Save(path);
        return path;
    }

    [Fact]
    public async Task Merge_writes_beside_first_file_without_overwriting()
    {
        var a = MakePdf("exame.pdf", 1);
        var b = MakePdf("laudo.pdf", 2);
        var first = await PdfToolRunner.RunCombinedAsync("merge-pdf", [a, b], new PdfToolSettings());
        var second = await PdfToolRunner.RunCombinedAsync("merge-pdf", [a, b], new PdfToolSettings());
        Assert.Equal(Path.Combine(_dir, "exame_juntado.pdf"), first[0]);
        Assert.Equal(Path.Combine(_dir, "exame_juntado (1).pdf"), second[0]);
        Assert.Equal(3, PdfOps.PageCount(first[0]));
    }

    [Theory]
    [InlineData("rotate-pdf", "_girado")]
    [InlineData("page-numbers", "_numerado")]
    [InlineData("watermark-pdf", "_marca_dagua")]
    public async Task Per_file_tools_add_suffix(string tool, string suffix)
    {
        var a = MakePdf("doc.pdf", 2);
        var outputs = await PdfToolRunner.RunPerFileAsync(tool, a, new PdfToolSettings());
        Assert.Equal(Path.Combine(_dir, "doc" + suffix + ".pdf"), Assert.Single(outputs));
        Assert.True(File.Exists(a));
    }

    [Fact]
    public async Task Interleave_requires_two_files()
    {
        var a = MakePdf("f.pdf", 1);
        await Assert.ThrowsAsync<ConversionException>(() =>
            PdfToolRunner.RunCombinedAsync("interleave-pdf", [a], new PdfToolSettings()));
    }

    [Fact]
    public void Every_runner_tool_is_available_in_catalog() =>
        Assert.All(PdfToolRunner.ToolIds, id => Assert.True(Multility.Core.Tools.ToolCatalog.ById(id)?.IsAvailable));
}

/// <summary>Usam QPDF e Ghostscript reais (no CI do Windows, baixados pelo workflow; no Linux, pacotes qpdf e ghostscript).</summary>
public sealed class PdfExternalToolsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("multility-ext-").FullName;

    public void Dispose() => TestFiles.DeleteDir(_dir);

    private string Out(string name) => Path.Combine(_dir, name);

    private string MakePdf(string name, int pages)
    {
        var path = Out(name);
        using var doc = new PdfDocument();
        for (var i = 0; i < pages; i++)
        {
            var page = doc.AddPage();
            page.Width = PdfSharp.Drawing.XUnit.FromPoint(100 + i);
        }
        doc.Save(path);
        return path;
    }

    [Fact]
    public void Tools_are_found()
    {
        Assert.NotNull(PdfSecurity.LocateQpdf());
        Assert.NotNull(PdfCompressor.LocateGhostscript());
    }

    [Fact]
    public async Task Protect_then_unlock_round_trip()
    {
        var a = MakePdf("a.pdf", 2);
        await PdfSecurity.ProtectAsync(a, Out("p.pdf"), "s3nha forte", allowPrint: true, allowCopy: false);
        Assert.True(await PdfSecurity.IsEncryptedAsync(Out("p.pdf")));
        Assert.Throws<ConversionException>(() => PdfOps.PageCount(Out("p.pdf")));

        var wrong = await Assert.ThrowsAsync<ConversionException>(() => PdfSecurity.UnlockAsync(Out("p.pdf"), Out("x.pdf"), "errada"));
        Assert.Equal("Senha incorreta.", wrong.Message);
        Assert.False(File.Exists(Out("x.pdf")));

        await PdfSecurity.UnlockAsync(Out("p.pdf"), Out("u.pdf"), "s3nha forte");
        Assert.False(await PdfSecurity.IsEncryptedAsync(Out("u.pdf")));
        Assert.Equal(2, PdfOps.PageCount(Out("u.pdf")));
    }

    [Fact]
    public async Task Unlock_refuses_pdf_without_password()
    {
        var a = MakePdf("a.pdf", 1);
        var ex = await Assert.ThrowsAsync<ConversionException>(() => PdfSecurity.UnlockAsync(a, Out("u.pdf"), "x"));
        Assert.Contains("não tem senha", ex.Message);
    }

    [Fact]
    public async Task Compress_shrinks_heavy_scan_and_skips_tiny_pdf()
    {
        var img = Out("scan.jpg");
        using (var image = new MagickImage(MagickColors.Gray, 2480, 3508))
        {
            image.AddNoise(NoiseType.Gaussian);
            image.Quality = 95;
            image.Write(img);
        }
        PdfOps.ImagesToPdf([img], Out("scan.pdf"), ImagePageSize.A4);

        var heavy = await PdfCompressor.CompressAsync(Out("scan.pdf"), Out("scan_c.pdf"), CompressionLevel.Recommended);
        Assert.True(heavy.Reduced);
        Assert.True(heavy.OutputBytes < heavy.InputBytes / 2, $"{heavy.InputBytes} → {heavy.OutputBytes}");
        Assert.Equal(1, PdfOps.PageCount(Out("scan_c.pdf")));

        var tiny = await PdfCompressor.CompressAsync(MakePdf("t.pdf", 1), Out("t_c.pdf"), CompressionLevel.Strong);
        Assert.False(tiny.Reduced);
        Assert.False(File.Exists(Out("t_c.pdf")));
    }

    /// <summary>PDF que abre sem senha, mas com restrições de dono (comum em extratos e documentos oficiais).</summary>
    private async Task<string> RestrictedPdf(string name)
    {
        var plain = MakePdf("base_" + name, 2);
        var r = await Multility.Core.External.ExternalTool.RunAsync(PdfSecurity.LocateQpdf()!,
            ["--encrypt", "--user-password=", "--owner-password=dono", "--bits=256", "--print=none", "--", plain, Out(name)]);
        Assert.Equal(0, r.ExitCode);
        return Out(name);
    }

    [Fact]
    public async Task Restricted_pdf_without_open_password_works_in_every_tool()
    {
        var pdf = await RestrictedPdf("restrito.pdf");
        Assert.Equal(PdfProtection.RestrictionsOnly, await PdfSecurity.ProtectionAsync(pdf));

        // Antes: girar, numerar e marca d'água diziam "protegido por senha", e o desbloqueio exigia uma senha.
        foreach (var tool in new[] { "rotate-pdf", "page-numbers", "watermark-pdf", "split-pdf", "compress-pdf" })
        {
            await PdfToolRunner.RunPerFileAsync(tool, pdf, new PdfToolSettings());
        }
        Assert.Equal(2, PdfOps.PageCount(Out("restrito_girado.pdf")));

        var unlocked = await PdfToolRunner.RunPerFileAsync("unlock-pdf", pdf, new PdfToolSettings { Password = "" });
        Assert.Equal(PdfProtection.None, await PdfSecurity.ProtectionAsync(unlocked[0]));

        await PdfSecurity.ProtectAsync(pdf, Out("novo.pdf"), "nova", true, true);
        Assert.Equal(PdfProtection.OpenPassword, await PdfSecurity.ProtectionAsync(Out("novo.pdf")));
    }

    [Fact]
    public async Task Open_password_is_explained_in_every_tool()
    {
        var a = MakePdf("a.pdf", 1);
        await PdfSecurity.ProtectAsync(a, Out("p.pdf"), "segredo", true, true);
        foreach (var tool in new[] { "rotate-pdf", "split-pdf", "pdf-to-images", "page-numbers", "watermark-pdf", "delete-pages", "compress-pdf" })
        {
            var ex = await Assert.ThrowsAsync<ConversionException>(() =>
                PdfToolRunner.RunPerFileAsync(tool, Out("p.pdf"), new PdfToolSettings { Ranges = "1" }));
            Assert.Contains("senha", ex.Message);
        }
        var empty = await Assert.ThrowsAsync<ConversionException>(() => PdfSecurity.UnlockAsync(Out("p.pdf"), Out("u.pdf"), ""));
        Assert.Contains("Digite a senha", empty.Message);
    }

    [Fact]
    public async Task External_tools_handle_accents_spaces_and_percent_in_paths()
    {
        var folder = Directory.CreateDirectory(Out("Relatórios 100% ação")).FullName;
        var img = Path.Combine(folder, "scan.jpg");
        using (var image = new MagickImage(MagickColors.Gray, 1240, 1754))
        {
            image.AddNoise(NoiseType.Gaussian);
            image.Quality = 95;
            image.Write(img);
        }
        var pdf = Path.Combine(folder, "exame de joão 50%.pdf");
        PdfOps.ImagesToPdf([img], pdf, ImagePageSize.A4);

        var compressed = await PdfToolRunner.RunPerFileAsync("compress-pdf", pdf, new PdfToolSettings { Compression = CompressionLevel.Strong });
        Assert.Equal(Path.Combine(folder, "exame de joão 50%_comprimido.pdf"), Assert.Single(compressed));

        var protectedPdf = await PdfToolRunner.RunPerFileAsync("protect-pdf", pdf, new PdfToolSettings { Password = "sênha çã" });
        var unlocked = await PdfToolRunner.RunPerFileAsync("unlock-pdf", protectedPdf[0], new PdfToolSettings { Password = "sênha çã" });
        Assert.Equal(1, PdfOps.PageCount(unlocked[0]));
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
    }

    [Fact]
    public async Task Canceling_compression_leaves_nothing()
    {
        var a = MakePdf("a.pdf", 3);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            PdfCompressor.CompressAsync(a, Out("a_c.pdf"), CompressionLevel.Recommended, cts.Token));
        Assert.Equal(["a.pdf"], Directory.GetFiles(_dir).Select(Path.GetFileName));
    }

    [Fact]
    public void Damaged_pdf_is_repaired_with_qpdf()
    {
        // Lixo no começo desloca todas as posições da tabela de objetos: o PDFsharp sozinho não abre.
        var good = File.ReadAllBytes(MakePdf("bom.pdf", 3));
        var header = Array.IndexOf(good, (byte)'\n') + 1;
        var junk = System.Text.Encoding.ASCII.GetBytes("%lixo lixo lixo lixo\n%mais lixo\n");
        File.WriteAllBytes(Out("danificado.pdf"), [.. good[..header], .. junk, .. good[header..]]);

        Assert.ThrowsAny<Exception>(() => PdfReader.Open(Out("danificado.pdf"), PdfDocumentOpenMode.Import));
        Assert.Equal(3, PdfOps.PageCount(Out("danificado.pdf")));
        PdfOps.Rotate(Out("danificado.pdf"), 90, null, Out("d_girado.pdf"));
        Assert.Equal(3, PdfOps.PageCount(Out("d_girado.pdf")));
    }

    [Fact]
    public void Rearrange_reorders_rotates_and_drops()
    {
        var a = MakePdf("a.pdf", 4); // larguras 100..103
        PdfOps.Rearrange(a, [(3, 0), (1, 90), (4, 0)], Out("r.pdf"));
        using var doc = PdfReader.Open(Out("r.pdf"), PdfDocumentOpenMode.Import);
        Assert.Equal([102, 100, 103], doc.Pages.Cast<PdfPage>().Select(p => (int)Math.Round(p.MediaBox.Width)).ToArray());
        Assert.Equal([0, 90, 0], doc.Pages.Cast<PdfPage>().Select(p => p.Rotate).ToArray());
    }

    [Theory]
    [InlineData(595, 842, 85, 120)]  // em pé
    [InlineData(842, 595, 120, 85)]  // deitada
    public void Thumbnails_keep_the_page_proportion(int pageWidth, int pageHeight, int width, int height)
    {
        var path = Path.Combine(_dir, "proporcao.pdf");
        using (var doc = new PdfSharp.Pdf.PdfDocument())
        {
            var page = doc.AddPage();
            page.Width = PdfSharp.Drawing.XUnit.FromPoint(pageWidth);
            page.Height = PdfSharp.Drawing.XUnit.FromPoint(pageHeight);
            doc.Save(path);
        }
        foreach (var png in new[] { PdfOps.Thumbnails(path, 120).Single(), PdfOps.Thumbnail(File.ReadAllBytes(path), 0, 120) })
        {
            using var thumb = new MagickImage(png);
            Assert.InRange((int)thumb.Width, width - 1, width + 1);
            Assert.InRange((int)thumb.Height, height - 1, height + 1);
        }
    }

    [Fact]
    public void Thumbnail_fits_box()
    {
        var bytes = File.ReadAllBytes(MakePdf("a.pdf", 1));
        using var thumb = new MagickImage(PdfOps.Thumbnail(bytes, 0, 120));
        Assert.True(thumb.Width <= 120 && thumb.Height <= 120);
        Assert.True(thumb.Width == 120 || thumb.Height == 120);
    }
}
