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

    public void Dispose() => Directory.Delete(_dir, recursive: true);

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

    public void Dispose() => Directory.Delete(_dir, recursive: true);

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
