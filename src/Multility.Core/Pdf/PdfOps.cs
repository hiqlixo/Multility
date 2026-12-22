using ImageMagick;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Multility.Core.Pdf;

public enum SplitMode
{
    /// <summary>Um arquivo por página.</summary>
    EachPage,
    /// <summary>Um arquivo por intervalo informado ("1-3, 4-6").</summary>
    Ranges,
    /// <summary>Blocos de N páginas.</summary>
    EveryN,
    /// <summary>Junta as páginas informadas num só arquivo.</summary>
    Extract,
}

public enum ImagePageSize
{
    /// <summary>A página fica do tamanho da imagem.</summary>
    FitImage,
    /// <summary>A4, com retrato ou paisagem conforme a imagem, e margem.</summary>
    A4,
}

public enum NumberPosition
{
    BottomCenter,
    BottomRight,
    TopRight,
}

public enum RasterFormat
{
    Png,
    Jpeg,
}

/// <summary>Operações de PDF que rodam localmente (PDFsharp para editar, PDFium para renderizar).</summary>
public static class PdfOps
{
    private const double A4Width = 595.28;
    private const double A4Height = 841.89;
    private const double A4Margin = 28.35; // 1 cm

    public static int PageCount(string path)
    {
        using var doc = Open(path, PdfDocumentOpenMode.Import);
        return doc.PageCount;
    }

    /// <summary>Junta PDFs e imagens, na ordem dada, num só PDF.</summary>
    public static void Merge(IReadOnlyList<string> inputs, string output, IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (inputs.Count == 0) throw new ConversionException("Adicione pelo menos um arquivo.");
        using var result = NewDocument();
        for (var i = 0; i < inputs.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var input = inputs[i];
            if (FileKinds.Detect(input) == FileKind.Image)
            {
                AddImagePage(result, input, ImagePageSize.FitImage);
            }
            else
            {
                using var source = Open(input, PdfDocumentOpenMode.Import);
                foreach (var page in source.Pages) result.AddPage(page);
            }
            progress?.Report((i + 1) / (double)inputs.Count);
        }
        Save(result, output);
    }

    /// <summary>Uma página por imagem, na ordem dada (corrige a orientação EXIF das fotos).</summary>
    public static void ImagesToPdf(IReadOnlyList<string> images, string output, ImagePageSize size,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (images.Count == 0) throw new ConversionException("Adicione pelo menos uma imagem.");
        using var result = NewDocument();
        for (var i = 0; i < images.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            AddImagePage(result, images[i], size);
            progress?.Report((i + 1) / (double)images.Count);
        }
        Save(result, output);
    }

    /// <summary>Divide um PDF; devolve os arquivos criados. <paramref name="outputFor"/> recebe o sufixo do nome.</summary>
    public static IReadOnlyList<string> Split(string input, SplitMode mode, string? ranges, int everyN,
        Func<string, string> outputFor, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        using var source = Open(input, PdfDocumentOpenMode.Import);
        var count = source.PageCount;
        var groups = mode switch
        {
            SplitMode.EachPage => PageRanges.Chunks(count, 1),
            SplitMode.EveryN => PageRanges.Chunks(count, everyN),
            SplitMode.Ranges => PageRanges.Parse(ranges, count),
            SplitMode.Extract => [new PageRange(0, 0)], // tratado abaixo
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };

        var outputs = new List<string>();
        if (mode == SplitMode.Extract)
        {
            var pages = PageRanges.Flatten(PageRanges.Parse(ranges, count));
            using var doc = NewDocument();
            foreach (var p in pages) doc.AddPage(source.Pages[p - 1]);
            var path = outputFor("_p" + Describe(pages));
            Save(doc, path);
            outputs.Add(path);
            progress?.Report(1);
            return outputs;
        }

        var digits = count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        for (var i = 0; i < groups.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var range = groups[i];
            using var doc = NewDocument();
            foreach (var p in range.Pages) doc.AddPage(source.Pages[p - 1]);
            var label = range.From == range.To
                ? range.From.ToString().PadLeft(digits, '0')
                : $"{range.From.ToString().PadLeft(digits, '0')}-{range.To.ToString().PadLeft(digits, '0')}";
            var path = outputFor("_p" + label);
            Save(doc, path);
            outputs.Add(path);
            progress?.Report((i + 1) / (double)groups.Count);
        }
        return outputs;
    }

    /// <summary>Remove as páginas informadas. Não deixa apagar todas.</summary>
    public static void DeletePages(string input, string? ranges, string output)
    {
        using var source = Open(input, PdfDocumentOpenMode.Import);
        var remove = PageRanges.Flatten(PageRanges.Parse(ranges, source.PageCount));
        if (remove.Count >= source.PageCount) throw new ConversionException("Isso apagaria todas as páginas do PDF.");
        using var doc = NewDocument();
        for (var p = 1; p <= source.PageCount; p++)
        {
            if (!remove.Contains(p)) doc.AddPage(source.Pages[p - 1]);
        }
        Save(doc, output);
    }

    /// <summary>Gira páginas em múltiplos de 90° no sentido horário. Intervalo vazio = todas.</summary>
    public static void Rotate(string input, int degrees, string? ranges, string output)
    {
        if (degrees % 90 != 0) throw new ConversionException("A rotação deve ser de 90, 180 ou 270 graus.");
        using var doc = Open(input, PdfDocumentOpenMode.Modify);
        var pages = string.IsNullOrWhiteSpace(ranges)
            ? Enumerable.Range(1, doc.PageCount).ToHashSet()
            : PageRanges.Flatten(PageRanges.Parse(ranges, doc.PageCount)).ToHashSet();
        for (var p = 1; p <= doc.PageCount; p++)
        {
            if (!pages.Contains(p)) continue;
            var page = doc.Pages[p - 1];
            page.Rotate = Normalize(page.Rotate + degrees);
        }
        Save(doc, output);
    }

    /// <summary>
    /// Monta um PDF novo com as páginas na ordem do plano (número da página original, a partir de 1, e rotação extra
    /// em graus). Páginas fora do plano são descartadas; uma página pode aparecer mais de uma vez.
    /// </summary>
    public static void Rearrange(string input, IReadOnlyList<(int Page, int Rotation)> plan, string output)
    {
        if (plan.Count == 0) throw new ConversionException("O resultado ficaria sem páginas.");
        using var source = Open(input, PdfDocumentOpenMode.Import);
        using var doc = NewDocument();
        foreach (var (pageNumber, rotation) in plan)
        {
            if (pageNumber < 1 || pageNumber > source.PageCount)
            {
                throw new ConversionException($"Página {pageNumber} não existe.");
            }
            var page = doc.AddPage(source.Pages[pageNumber - 1]);
            if (rotation % 360 != 0) page.Rotate = Normalize(page.Rotate + rotation);
        }
        Save(doc, output);
    }

    /// <summary>Miniatura PNG de uma página (índice a partir de 0), cabendo em <paramref name="maxPixels"/>.</summary>
    public static byte[] Thumbnail(byte[] pdf, int pageIndex, int maxPixels = 220)
    {
        using var ms = new MemoryStream();
        var options = new PDFtoImage.RenderOptions
        {
            Width = maxPixels,
            Height = maxPixels,
            WithAspectRatio = true,
            WithAnnotations = true,
            AntiAliasing = PDFtoImage.PdfAntiAliasing.All,
        };
        PDFtoImage.Conversion.SavePng(ms, pdf, pageIndex, options: options);
        return ms.ToArray();
    }

    /// <summary>
    /// Intercala digitalizações de frente e verso feitas em duas passadas:
    /// frente 1, verso 1, frente 2, verso 2... Com <paramref name="backReversed"/>, o verso veio da última para a primeira.
    /// </summary>
    public static void Interleave(string front, string back, bool backReversed, string output)
    {
        using var a = Open(front, PdfDocumentOpenMode.Import);
        using var b = Open(back, PdfDocumentOpenMode.Import);
        using var doc = NewDocument();
        var n = Math.Max(a.PageCount, b.PageCount);
        for (var i = 0; i < n; i++)
        {
            if (i < a.PageCount) doc.AddPage(a.Pages[i]);
            var j = backReversed ? b.PageCount - 1 - i : i;
            if (j >= 0 && j < b.PageCount) doc.AddPage(b.Pages[j]);
        }
        Save(doc, output);
    }

    /// <summary>Numera as páginas. <paramref name="pattern"/> aceita {n} e {total}.</summary>
    public static void AddPageNumbers(string input, string output, NumberPosition position, string pattern, int startAt = 1,
        bool skipFirst = false)
    {
        PdfFonts.EnsureConfigured();
        using var doc = Open(input, PdfDocumentOpenMode.Modify);
        var font = new XFont(PdfFonts.Family, 10);
        var brush = new XSolidBrush(XColor.FromArgb(255, 40, 40, 40));
        var total = doc.PageCount - (skipFirst ? 1 : 0) + startAt - 1;
        var number = startAt;
        for (var i = 0; i < doc.PageCount; i++)
        {
            if (skipFirst && i == 0) continue;
            var text = pattern.Replace("{n}", number.ToString()).Replace("{total}", total.ToString());
            number++;
            DrawUpright(doc.Pages[i], (gfx, w, h) =>
            {
                var size = gfx.MeasureString(text, font);
                const double margin = 24;
                var (x, y) = position switch
                {
                    NumberPosition.BottomCenter => ((w - size.Width) / 2, h - margin),
                    NumberPosition.BottomRight => (w - margin - size.Width, h - margin),
                    _ => (w - margin - size.Width, margin + size.Height * 0.8),
                };
                gfx.DrawString(text, font, brush, x, y);
            });
        }
        Save(doc, output);
    }

    /// <summary>Marca d'água de texto, cinza e semitransparente, no centro de cada página.</summary>
    public static void AddWatermark(string input, string output, string text, double opacity, bool diagonal)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ConversionException("Digite o texto da marca d'água.");
        PdfFonts.EnsureConfigured();
        using var doc = Open(input, PdfDocumentOpenMode.Modify);
        var alpha = (int)Math.Round(Math.Clamp(opacity, 0.05, 1) * 255);
        var brush = new XSolidBrush(XColor.FromArgb(alpha, 128, 128, 128));
        foreach (var page in doc.Pages)
        {
            DrawUpright(page, (gfx, w, h) =>
            {
                // Tamanho da fonte proporcional à página: o texto ocupa ~70% da largura (ou da diagonal).
                var span = diagonal ? Math.Sqrt(w * w + h * h) : w;
                var probe = new XFont(PdfFonts.Family, 100, XFontStyleEx.Bold);
                var probeWidth = gfx.MeasureString(text, probe).Width;
                var fontSize = Math.Clamp(100 * span * 0.7 / Math.Max(1, probeWidth), 12, 160);
                var font = new XFont(PdfFonts.Family, fontSize, XFontStyleEx.Bold);
                var state = gfx.Save();
                gfx.TranslateTransform(w / 2, h / 2);
                if (diagonal) gfx.RotateTransform(-Math.Atan2(h, w) * 180 / Math.PI);
                var size = gfx.MeasureString(text, font);
                gfx.DrawString(text, font, brush, -size.Width / 2, size.Height * 0.35);
                gfx.Restore(state);
            });
        }
        Save(doc, output);
    }

    /// <summary>Renderiza cada página como imagem. <paramref name="outputFor"/> recebe o sufixo e a extensão.</summary>
    public static IReadOnlyList<string> ToImages(string input, RasterFormat format, int dpi, string? ranges,
        Func<string, string, string> outputFor, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var bytes = File.ReadAllBytes(input);
        int count;
        try
        {
            count = PDFtoImage.Conversion.GetPageCount(bytes);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new ConversionException(IsPasswordError(ex)
                ? "O PDF está protegido por senha. Use \"Desbloquear PDF\" antes."
                : "Não foi possível ler o PDF: " + ex.Message, ex);
        }

        var pages = string.IsNullOrWhiteSpace(ranges)
            ? Enumerable.Range(1, count).ToList()
            : PageRanges.Flatten(PageRanges.Parse(ranges, count)).ToList();
        var digits = count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        var ext = format == RasterFormat.Png ? ".png" : ".jpg";
        var options = new PDFtoImage.RenderOptions { Dpi = Math.Clamp(dpi, 36, 600), WithAnnotations = true, WithFormFill = true };

        var outputs = new List<string>();
        for (var i = 0; i < pages.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var p = pages[i];
            var path = outputFor("_p" + p.ToString().PadLeft(digits, '0'), ext);
            if (format == RasterFormat.Png) PDFtoImage.Conversion.SavePng(path, bytes, p - 1, options: options);
            else PDFtoImage.Conversion.SaveJpeg(path, bytes, p - 1, options: options);
            outputs.Add(path);
            progress?.Report((i + 1) / (double)pages.Count);
        }
        return outputs;
    }

    // ---- auxiliares ----

    internal static PdfDocument NewDocument()
    {
        var doc = new PdfDocument();
        doc.Info.Creator = "Multility";
        return doc;
    }

    internal static PdfDocument Open(string path, PdfDocumentOpenMode mode)
    {
        if (!File.Exists(path)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(path));
        try
        {
            return PdfReader.Open(path, mode);
        }
        catch (Exception ex) when (ex is not ConversionException)
        {
            throw new ConversionException(IsPasswordError(ex)
                ? $"{Path.GetFileName(path)} está protegido por senha. Use \"Desbloquear PDF\" antes."
                : $"Não foi possível ler {Path.GetFileName(path)}: {ex.Message}", ex);
        }
    }

    internal static bool IsPasswordError(Exception ex) =>
        ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("encrypt", StringComparison.OrdinalIgnoreCase);

    internal static void Save(PdfDocument doc, string output)
    {
        if (doc.PageCount == 0) throw new ConversionException("O resultado ficaria sem páginas.");
        var dir = Path.GetDirectoryName(Path.GetFullPath(output));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        // Grava num temporário e renomeia: um erro no meio não deixa PDF corrompido com o nome final.
        var temp = output + ".tmp";
        try
        {
            doc.Save(temp);
            File.Move(temp, output, overwrite: false);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static int Normalize(int degrees) => ((degrees % 360) + 360) % 360;

    private static string Describe(SortedSet<int> pages)
    {
        // 1,2,3,5 → "1-3_5"
        var parts = new List<string>();
        int? start = null, prev = null;
        foreach (var p in pages)
        {
            if (start is null) { start = prev = p; continue; }
            if (p == prev + 1) { prev = p; continue; }
            parts.Add(start == prev ? $"{start}" : $"{start}-{prev}");
            start = prev = p;
        }
        if (start is not null) parts.Add(start == prev ? $"{start}" : $"{start}-{prev}");
        var text = string.Join("_", parts);
        return text.Length <= 40 ? text : text[..40];
    }

    /// <summary>
    /// Desenha em coordenadas "como a página aparece na tela", mesmo em páginas com /Rotate,
    /// para que números e marcas d'água não saiam de lado.
    /// </summary>
    private static void DrawUpright(PdfPage page, Action<XGraphics, double, double> draw)
    {
        var rotate = Normalize(page.Rotate);
        var box = page.MediaBox;
        double w = box.Width, h = box.Height;
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        switch (rotate)
        {
            case 90:
                gfx.MultiplyTransform(new XMatrix(0, -1, 1, 0, 0, h));
                draw(gfx, h, w);
                break;
            case 180:
                gfx.MultiplyTransform(new XMatrix(-1, 0, 0, -1, w, h));
                draw(gfx, w, h);
                break;
            case 270:
                gfx.MultiplyTransform(new XMatrix(0, 1, -1, 0, w, 0));
                draw(gfx, h, w);
                break;
            default:
                draw(gfx, w, h);
                break;
        }
    }

    private static void AddImagePage(PdfDocument doc, string imagePath, ImagePageSize size)
    {
        using var stream = PreparedImage(imagePath);
        using var image = XImage.FromStream(stream);
        // Tamanho em pontos pelo DPI da imagem; sem DPI, 96 (como o Windows mostra).
        var dpiX = image.HorizontalResolution > 1 ? image.HorizontalResolution : 96;
        var dpiY = image.VerticalResolution > 1 ? image.VerticalResolution : 96;
        var imgW = image.PixelWidth * 72.0 / dpiX;
        var imgH = image.PixelHeight * 72.0 / dpiY;

        var page = doc.AddPage();
        double pageW, pageH, x, y, w, h;
        if (size == ImagePageSize.A4)
        {
            var landscape = imgW > imgH;
            pageW = landscape ? A4Height : A4Width;
            pageH = landscape ? A4Width : A4Height;
            var scale = Math.Min((pageW - 2 * A4Margin) / imgW, (pageH - 2 * A4Margin) / imgH);
            w = imgW * scale;
            h = imgH * scale;
            x = (pageW - w) / 2;
            y = (pageH - h) / 2;
        }
        else
        {
            pageW = imgW;
            pageH = imgH;
            x = y = 0;
            w = imgW;
            h = imgH;
        }

        page.Width = XUnit.FromPoint(pageW);
        page.Height = XUnit.FromPoint(pageH);
        using var gfx = XGraphics.FromPdfPage(page);
        gfx.DrawImage(image, x, y, w, h);
    }

    /// <summary>
    /// Entrega JPEG ou PNG que o PDFsharp entende. JPEG já de pé vai sem recomprimir;
    /// o resto (HEIC, WebP, foto girada pelo EXIF...) passa pelo Magick.NET.
    /// </summary>
    private static MemoryStream PreparedImage(string path)
    {
        try
        {
            using var img = new MagickImage(path);
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var upright = img.Orientation is Orientation.Undefined or Orientation.TopLeft;
            if ((ext is ".jpg" or ".jpeg") && upright && img.ColorSpace != ColorSpace.CMYK)
            {
                return new MemoryStream(File.ReadAllBytes(path));
            }

            img.AutoOrient();
            img.Strip();
            var ms = new MemoryStream();
            if (img.HasAlpha || ext is ".png" or ".gif" or ".bmp")
            {
                img.Format = MagickFormat.Png;
            }
            else
            {
                if (img.ColorSpace == ColorSpace.CMYK) img.TransformColorSpace(ColorProfiles.SRGB);
                img.Format = MagickFormat.Jpeg;
                img.Quality = 90;
            }
            img.Write(ms);
            ms.Position = 0;
            return ms;
        }
        catch (MagickException ex)
        {
            throw new ConversionException($"Não foi possível ler a imagem {Path.GetFileName(path)}.", ex);
        }
    }
}
