using ImageMagick;
using ImageMagick.Drawing;
using Multility.Core.Ocr;
using Multility.Core.Pdf;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Multility.Core.Tests;

/// <summary>Roda só se o Tesseract estiver instalado (no Linux: tesseract-ocr e tesseract-ocr-por).</summary>
public sealed class TesseractFactAttribute : FactAttribute
{
    public TesseractFactAttribute()
    {
        if (OcrEngine.LocateTesseract() is null) Skip = "Tesseract não encontrado (defina MULTILITY_TESSERACT ou instale tesseract-ocr).";
    }
}

internal static class OcrSamples
{
    public static string FontFile()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        string[] candidates =
        [
            Path.Combine(windows, "arial.ttf"),
            Path.Combine(windows, "segoeui.ttf"),
            "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
            "/usr/share/fonts/dejavu/DejaVuSans.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
        ];
        return candidates.First(File.Exists);
    }

    /// <summary>Página branca com linhas de texto preto, como uma digitalização limpa a 300 dpi.</summary>
    public static MagickImage TextImage(params string[] lines)
    {
        var image = new MagickImage(MagickColors.White, 1800, (uint)(300 + 110 * lines.Length));
        var draw = new Drawables().Font(FontFile()).FontPointSize(56).FillColor(MagickColors.Black);
        for (var i = 0; i < lines.Length; i++) draw.Text(120, 200 + 110 * i, lines[i]);
        draw.Draw(image);
        image.Density = new Density(300, 300, DensityUnit.PixelsPerInch);
        return image;
    }

    public static string TextImageFile(string path, params string[] lines)
    {
        using var image = TextImage(lines);
        image.Write(path);
        return path;
    }

    /// <summary>PDF com texto de verdade (não imagem) em cada página.</summary>
    public static string TextPdf(string path, params string[] pages)
    {
        PdfFonts.EnsureConfigured();
        using var doc = new PdfDocument();
        foreach (var text in pages)
        {
            var page = doc.AddPage();
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawString(text, new XFont(PdfFonts.Family, 14), XBrushes.Black, new XPoint(72, 100));
        }
        doc.Save(path);
        return path;
    }
}

public sealed class OcrTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("multility-ocr-test-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Out(string name) => Path.Combine(_dir, name);

    [Theory]
    [InlineData("por+eng", "por+eng")]
    [InlineData(" POR ", "por")]
    [InlineData("chi_sim+eng", "chi_sim+eng")]
    public void Normalizes_languages(string input, string expected) =>
        Assert.Equal(expected, OcrEngine.NormalizeLanguages(input));

    [Theory]
    [InlineData("")]
    [InlineData("por;rm -rf")]
    [InlineData("por+")]
    [InlineData("../x")]
    public void Rejects_invalid_languages(string input) =>
        Assert.Throws<ConversionException>(() => OcrEngine.NormalizeLanguages(input));

    [Fact]
    public void Formats_text_with_page_headers_and_kept_pages()
    {
        var text = OcrEngine.FormatText("primeira\n\n\fterceira\n\f", 3, new HashSet<int> { 2 });
        var lines = text.Split(Environment.NewLine);
        Assert.Equal("--- Página 1 ---", lines[0]);
        Assert.Equal("primeira", lines[1]);
        Assert.Contains("--- Página 2 ---", lines);
        Assert.Contains(lines, l => l.Contains("já tinha texto"));
        Assert.Equal("terceira", lines[Array.IndexOf(lines, "--- Página 3 ---") + 1]);
    }

    [Fact]
    public void Single_page_text_has_no_header() =>
        Assert.Equal("olá" + Environment.NewLine, OcrEngine.FormatText("olá\n\f", 1, new HashSet<int>()));

    [Fact]
    public void Image_dpi_uses_scan_resolution_or_fits_a4()
    {
        using var scan = new MagickImage(MagickColors.White, 2480, 3508) { Density = new Density(300, 300, DensityUnit.PixelsPerInch) };
        Assert.Equal(300, OcrEngine.ImageDpi(scan));

        // Foto de celular "72 dpi": a página fica com o lado maior de um A4 (11,69").
        using var photo = new MagickImage(MagickColors.White, 3000, 4000) { Density = new Density(72, 72, DensityUnit.PixelsPerInch) };
        Assert.Equal(342, OcrEngine.ImageDpi(photo));

        using var cm = new MagickImage(MagickColors.White, 100, 100) { Density = new Density(118.11, 118.11, DensityUnit.PixelsPerCentimeter) };
        Assert.Equal(300, OcrEngine.ImageDpi(cm));
    }

    [Fact]
    public void Detects_pages_with_text()
    {
        var text = OcrSamples.TextPdf(Out("texto.pdf"), "Página com texto");
        var scan = Out("scan.pdf");
        OcrSamples.TextImageFile(Out("scan.png"), "Imagem sem texto");
        PdfOps.ImagesToPdf([Out("scan.png"), Out("scan.png")], scan, ImagePageSize.A4);
        var merged = Out("misto.pdf");
        PdfOps.Merge([scan, text], merged);

        Assert.Equal([true], OcrEngine.PagesWithText(text)!);
        Assert.Equal([false, false], OcrEngine.PagesWithText(scan)!);
        Assert.Equal([false, false, true], OcrEngine.PagesWithText(merged)!);
    }

    [Fact]
    public void Unreadable_pdf_has_unknown_text()
    {
        File.WriteAllText(Out("x.pdf"), "não é PDF");
        Assert.Null(OcrEngine.PagesWithText(Out("x.pdf")));
    }

    [Fact]
    public void Ocr_tool_is_available_and_accepts_pdf_and_images()
    {
        var tool = Multility.Core.Tools.ToolCatalog.ById("ocr-pdf")!;
        Assert.True(tool.IsAvailable);
        Assert.True(tool.AcceptsKind(FileKind.Pdf));
        Assert.True(tool.AcceptsKind(FileKind.Image));
    }

    /// <summary>No CI o script baixa o Tesseract; se ele sumir, os testes abaixo seriam pulados sem ninguém notar.</summary>
    [Fact]
    public void Tesseract_is_found_on_ci()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return;
        Assert.NotNull(OcrEngine.LocateTesseract());
    }

    // ---- Com o Tesseract ----

    [TesseractFact]
    public async Task Image_becomes_searchable_pdf_and_text()
    {
        var img = OcrSamples.TextImageFile(Out("receita.png"), "Hipertensão arterial controlada", "Retorno em trinta dias");
        var reports = new List<double>();
        var outputs = await OcrEngine.RunAsync(img, new OcrSettings { SaveText = true }, new SyncProgress(reports.Add));

        Assert.Equal([Out("receita_ocr.pdf"), Out("receita_ocr.txt")], outputs);
        Assert.Equal(1, PdfOps.PageCount(outputs[0]));
        Assert.Equal([true], OcrEngine.PagesWithText(outputs[0])!);
        var text = await File.ReadAllTextAsync(outputs[1]);
        Assert.Contains("arterial", text);
        Assert.Contains("controlada", text);
        Assert.Contains("Retorno", text);
        Assert.Contains("Hipertensão", text);
        Assert.Equal(1, reports[^1]);
        Assert.Equal(reports.Order(), reports);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [TesseractFact]
    public async Task Scanned_pdf_keeps_page_count_and_size()
    {
        OcrSamples.TextImageFile(Out("p1.png"), "Primeira página do exame");
        OcrSamples.TextImageFile(Out("p2.png"), "Segunda página do laudo");
        var scan = Out("exame.pdf");
        PdfOps.ImagesToPdf([Out("p1.png"), Out("p2.png")], scan, ImagePageSize.A4);

        var outputs = await OcrEngine.RunAsync(scan, new OcrSettings { Dpi = 200, SaveText = true });

        Assert.Equal(2, outputs.Count);
        Assert.Equal(2, PdfOps.PageCount(outputs[0]));
        Assert.Equal([true, true], OcrEngine.PagesWithText(outputs[0])!);
        using (var original = PdfSharp.Pdf.IO.PdfReader.Open(scan, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
        using (var ocr = PdfSharp.Pdf.IO.PdfReader.Open(outputs[0], PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
        {
            // Mesmo tamanho de página (A4), com tolerância de arredondamento da renderização.
            Assert.InRange(ocr.Pages[0].Width.Point, original.Pages[0].Width.Point - 2, original.Pages[0].Width.Point + 2);
            Assert.InRange(ocr.Pages[0].Height.Point, original.Pages[0].Height.Point - 2, original.Pages[0].Height.Point + 2);
        }
        var text = await File.ReadAllTextAsync(outputs[1]);
        Assert.Contains("--- Página 2 ---", text);
        Assert.Contains("Primeira", text);
        Assert.Contains("laudo", text);
        Assert.True(text.IndexOf("Primeira", StringComparison.Ordinal) < text.IndexOf("laudo", StringComparison.Ordinal));
    }

    [TesseractFact]
    public async Task Pages_with_text_are_kept_and_the_rest_recognized()
    {
        OcrSamples.TextImageFile(Out("s.png"), "Digitalizada com carimbo");
        PdfOps.ImagesToPdf([Out("s.png")], Out("s.pdf"), ImagePageSize.A4);
        OcrSamples.TextPdf(Out("t.pdf"), "Texto digital");
        var mixed = Out("misto.pdf");
        PdfOps.Merge([Out("t.pdf"), Out("s.pdf")], mixed);

        var outputs = await OcrEngine.RunAsync(mixed, new OcrSettings { SaveText = true });

        Assert.Equal(2, PdfOps.PageCount(outputs[0]));
        Assert.Equal([true, true], OcrEngine.PagesWithText(outputs[0])!);
        var text = await File.ReadAllTextAsync(outputs[1]);
        Assert.Contains("já tinha texto", text);
        Assert.Contains("carimbo", text);
    }

    [TesseractFact]
    public async Task Pdf_that_already_has_text_is_skipped_unless_asked()
    {
        var pdf = OcrSamples.TextPdf(Out("digital.pdf"), "Documento digital");
        Assert.Empty(await OcrEngine.RunAsync(pdf, new OcrSettings()));
        Assert.False(File.Exists(Out("digital_ocr.pdf")));

        var forced = await OcrEngine.RunAsync(pdf, new OcrSettings { SkipPagesWithText = false, Dpi = 200 });
        Assert.Equal([Out("digital_ocr.pdf")], forced);
        Assert.Equal(1, PdfOps.PageCount(forced[0]));
    }

    [TesseractFact]
    public async Task Never_overwrites_previous_result()
    {
        var img = OcrSamples.TextImageFile(Out("nota.png"), "Nota fiscal");
        var first = await OcrEngine.RunAsync(img, new OcrSettings { SaveText = true });
        var second = await OcrEngine.RunAsync(img, new OcrSettings { SaveText = true });
        Assert.Equal([Out("nota_ocr (1).pdf"), Out("nota_ocr (1).txt")], second);
        Assert.All(first.Concat(second), p => Assert.True(File.Exists(p)));
    }

    [TesseractFact]
    public async Task Cancel_stops_and_leaves_nothing()
    {
        var img = OcrSamples.TextImageFile(Out("c.png"), "Cancelar");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OcrEngine.RunAsync(img, new OcrSettings(), ct: cts.Token));
        Assert.False(File.Exists(Out("c_ocr.pdf")));
    }

    [TesseractFact]
    public async Task Cancel_during_recognition_kills_tesseract()
    {
        var pages = Enumerable.Range(1, 4).Select(i => OcrSamples.TextImageFile(Out($"k{i}.png"), $"Página {i} do prontuário")).ToList();
        PdfOps.ImagesToPdf(pages, Out("k.pdf"), ImagePageSize.A4);
        using var cts = new CancellationTokenSource();
        // Cancela quando o Tesseract já passou da primeira página (progresso acima de 30%).
        var progress = new SyncProgress(v => { if (v > 0.31) cts.Cancel(); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            OcrEngine.RunAsync(Out("k.pdf"), new OcrSettings { SaveText = true }, progress, cts.Token));
        Assert.True(cts.IsCancellationRequested);
        Assert.False(File.Exists(Out("k_ocr.pdf")));
        Assert.False(File.Exists(Out("k_ocr.txt")));
    }

    [TesseractFact]
    public async Task Missing_language_has_clear_message()
    {
        var img = OcrSamples.TextImageFile(Out("l.png"), "Idioma");
        var ex = await Assert.ThrowsAsync<ConversionException>(() =>
            OcrEngine.RunAsync(img, new OcrSettings { Languages = "xyz" }));
        Assert.Contains("\"xyz\"", ex.Message);
    }

    [TesseractFact]
    public async Task Rejects_password_protected_pdf()
    {
        if (PdfSecurity.LocateQpdf() is null) return;
        var pdf = OcrSamples.TextPdf(Out("a.pdf"), "x");
        await PdfSecurity.ProtectAsync(pdf, Out("p.pdf"), "senha", true, true);
        var ex = await Assert.ThrowsAsync<ConversionException>(() => OcrEngine.RunAsync(Out("p.pdf"), new OcrSettings()));
        Assert.Contains("senha", ex.Message);
    }

    [TesseractFact]
    public async Task Damaged_pdf_has_clear_message()
    {
        File.WriteAllText(Out("ruim.pdf"), "%PDF-1.4\nlixo\n");
        var ex = await Assert.ThrowsAsync<ConversionException>(() => OcrEngine.RunAsync(Out("ruim.pdf"), new OcrSettings()));
        Assert.Contains("danificado", ex.Message);
        Assert.Equal(["ruim.pdf"], Directory.GetFiles(_dir).Select(Path.GetFileName));
    }

    /// <summary>Progress&lt;T&gt; publica em outra thread; este chama na hora, para conferir a sequência.</summary>
    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        private readonly object _gate = new();
        public void Report(double value) { lock (_gate) report(value); }
    }
}
