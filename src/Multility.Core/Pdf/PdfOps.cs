using ImageMagick;
using Multility.Core.External;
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
                AddImagePages(result, input, ImagePageSize.FitImage, ct);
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

    /// <summary>
    /// Uma página por imagem, na ordem dada (corrige a orientação EXIF das fotos). TIFF com várias páginas, comum em
    /// digitalizações, vira uma página por quadro.
    /// </summary>
    public static void ImagesToPdf(IReadOnlyList<string> images, string output, ImagePageSize size,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (images.Count == 0) throw new ConversionException("Adicione pelo menos uma imagem.");
        using var result = NewDocument();
        for (var i = 0; i < images.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            AddImagePages(result, images[i], size, ct);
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
        try
        {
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
        catch
        {
            // Cancelado ou com erro no meio: não deixa metade dos arquivos para trás.
            foreach (var path in outputs) ToolWorkspace.TryDelete(path);
            throw;
        }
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
        using var doc = OpenForEditing(input);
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
        using var bitmap = PDFtoImage.Conversion.ToImage(pdf, page: pageIndex, options: ThumbnailOptions(maxPixels));
        return ThumbnailPng(bitmap, maxPixels);
    }

    /// <summary>
    /// Miniaturas PNG de todas as páginas, na ordem, uma de cada vez. O PDF é aberto uma vez só e lido do disco aos
    /// poucos: serve para PDFs grandes sem carregar tudo na memória nem reabrir o arquivo a cada página.
    /// </summary>
    public static IEnumerable<byte[]> Thumbnails(string path, int maxPixels = 220, CancellationToken ct = default)
    {
        using var stream = OpenShared(path);
        using var pages = PDFtoImage.Conversion.ToImages(stream, leaveOpen: true, options: ThumbnailOptions(maxPixels))
            .GetEnumerator();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            byte[] png;
            try
            {
                if (!pages.MoveNext()) yield break;
                using var bitmap = pages.Current;
                png = ThumbnailPng(bitmap, maxPixels);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                throw RenderError(path, ex);
            }
            yield return png;
        }
    }

    /// <summary>Página deitada sai mais larga que a caixa (só a altura é pedida): reduz sem deformar.</summary>
    private static byte[] ThumbnailPng(SkiaSharp.SKBitmap bitmap, int maxPixels)
    {
        var height = Math.Max(1, (int)Math.Round((double)bitmap.Height * maxPixels / bitmap.Width));
        using var smaller = bitmap.Width > maxPixels
            ? bitmap.Resize(new SkiaSharp.SKImageInfo(maxPixels, height), new SkiaSharp.SKSamplingOptions(SkiaSharp.SKCubicResampler.Mitchell))
            : null;
        using var data = (smaller ?? bitmap).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // Só a altura: com largura e altura juntas o PDFtoImage ignora a proporção e deforma a página num quadrado.
    private static PDFtoImage.RenderOptions ThumbnailOptions(int maxPixels) => new()
    {
        Height = maxPixels,
        WithAspectRatio = true,
        WithAnnotations = true,
        AntiAliasing = PDFtoImage.PdfAntiAliasing.All,
        BackgroundColor = SkiaSharp.SKColors.White,
    };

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
        using var doc = OpenForEditing(input);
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
        using var doc = OpenForEditing(input);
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
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(input));
        using var stream = OpenShared(input);
        int count;
        try
        {
            count = PDFtoImage.Conversion.GetPageSizes(stream, leaveOpen: true).Count;
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            throw RenderError(input, ex);
        }
        if (count == 0) throw new ConversionException("O PDF não tem páginas.");

        var pages = string.IsNullOrWhiteSpace(ranges)
            ? Enumerable.Range(1, count).ToList()
            : PageRanges.Flatten(PageRanges.Parse(ranges, count)).ToList();
        var digits = count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        var ext = format == RasterFormat.Png ? ".png" : ".jpg";
        var options = new PDFtoImage.RenderOptions
        {
            Dpi = Math.Clamp(dpi, 36, 600),
            WithAnnotations = true,
            WithFormFill = true,
            BackgroundColor = SkiaSharp.SKColors.White,
        };

        var outputs = new List<string>();
        try
        {
            stream.Position = 0;
            // Uma única abertura do PDF para todas as páginas (antes ele era relido a cada página).
            using var images = PDFtoImage.Conversion.ToImages(stream, pages.Select(p => p - 1), leaveOpen: true, options: options)
                .GetEnumerator();
            for (var i = 0; i < pages.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                SkiaSharp.SKBitmap bitmap;
                try
                {
                    if (!images.MoveNext()) break;
                    bitmap = images.Current;
                }
                catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
                {
                    throw RenderError(input, ex);
                }

                using (bitmap)
                using (var data = bitmap.Encode(format == RasterFormat.Png ? SkiaSharp.SKEncodedImageFormat.Png
                           : SkiaSharp.SKEncodedImageFormat.Jpeg, format == RasterFormat.Png ? 100 : 90))
                {
                    var path = outputFor("_p" + pages[i].ToString().PadLeft(digits, '0'), ext);
                    WriteNew(path, data.ToArray());
                    outputs.Add(path);
                }
                progress?.Report((i + 1) / (double)pages.Count);
            }
            return outputs;
        }
        catch
        {
            // Cancelado ou com erro no meio: não deixa metade das imagens para trás.
            foreach (var path in outputs) ToolWorkspace.TryDelete(path);
            throw;
        }
    }

    // ---- auxiliares ----

    internal static PdfDocument NewDocument()
    {
        var doc = new PdfDocument();
        doc.Info.Creator = "Multility";
        return doc;
    }

    /// <summary>
    /// Abre com o PDFsharp e traduz os problemas para mensagens claras. PDF com senha de abertura é recusado com a dica
    /// de desbloquear; PDF danificado que o PDFsharp não lê passa antes por um reparo com o QPDF (que reconstrói a
    /// tabela de objetos), quando o QPDF está disponível.
    /// </summary>
    internal static PdfDocument Open(string path, PdfDocumentOpenMode mode)
    {
        if (!File.Exists(path)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(path));
        var name = Path.GetFileName(path);
        Exception error;
        try
        {
            return PdfReader.Open(path, mode);
        }
        catch (Exception ex) when (ex is not (ConversionException or OutOfMemoryException))
        {
            error = ex;
        }

        if (IsPasswordError(error)) throw new ConversionException(PasswordMessage(name), error);
        if (error is IOException io && (io.HResult & 0xFFFF) is 32 or 33)
        {
            throw new ConversionException($"{name} está aberto em outro programa que impede a leitura. Feche-o e tente de novo.", io);
        }
        if (error is UnauthorizedAccessException)
        {
            throw new ConversionException($"Sem permissão para ler {name}.", error);
        }
        return OpenRepaired(path, mode) ?? throw new ConversionException(
            $"Não foi possível ler {name}: o arquivo está danificado ou não é um PDF.", error);
    }

    /// <summary>
    /// Abre para alterar no lugar (girar, numerar, marca d'água), mantendo marcadores e formulários. PDF que abre sem
    /// senha mas tem restrições de dono (comum em extratos e documentos oficiais) o PDFsharp não altera; nesse caso
    /// as páginas são copiadas para um documento novo, sem as restrições.
    /// </summary>
    internal static PdfDocument OpenForEditing(string path)
    {
        if (!File.Exists(path)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(path));
        try
        {
            return PdfReader.Open(path, PdfDocumentOpenMode.Modify);
        }
        catch (Exception ex) when (ex.Message.Contains("owner password", StringComparison.OrdinalIgnoreCase))
        {
            using var source = Open(path, PdfDocumentOpenMode.Import);
            var doc = NewDocument();
            foreach (var page in source.Pages) doc.AddPage(page);
            return doc;
        }
        catch (Exception ex) when (ex is not (ConversionException or OutOfMemoryException))
        {
            return Open(path, PdfDocumentOpenMode.Modify);
        }
    }

    /// <summary>Repara com o QPDF numa pasta temporária e abre a cópia reparada (da memória). Nulo se não der.</summary>
    private static PdfDocument? OpenRepaired(string path, PdfDocumentOpenMode mode)
    {
        if (PdfSecurity.LocateQpdf() is not { } qpdf) return null;
        try
        {
            using var ws = ToolWorkspace.Create();
            var name = ws.CopyInputAsync(path, CancellationToken.None).GetAwaiter().GetResult();
            var r = ExternalTool.RunAsync(qpdf, ["--decrypt", "--object-streams=disable", name, ToolWorkspace.OutputName],
                CancellationToken.None, ws.Options).GetAwaiter().GetResult();
            var repaired = ws.PathOf(ToolWorkspace.OutputName);
            if (r.ExitCode is not (0 or 3) || !File.Exists(repaired)) return null;
            return PdfReader.Open(new MemoryStream(File.ReadAllBytes(repaired)), mode);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    internal static string PasswordMessage(string name) =>
        $"{name} pede senha para abrir. Use \"Desbloquear PDF\" antes.";

    internal static bool IsPasswordError(Exception ex) =>
        ex.GetType().Name.Contains("Password", StringComparison.Ordinal) ||
        (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) &&
         !ex.Message.Contains("owner password", StringComparison.OrdinalIgnoreCase)) ||
        ex.Message.Contains("encrypt", StringComparison.OrdinalIgnoreCase);

    /// <summary>Erro do PDFium (miniaturas, PDF → imagens, OCR) em português.</summary>
    internal static ConversionException RenderError(string path, Exception ex) =>
        new(IsPasswordError(ex)
            ? PasswordMessage(Path.GetFileName(path))
            : $"Não foi possível ler {Path.GetFileName(path)}: o arquivo está danificado ou não é um PDF.", ex);

    /// <summary>Leitura que não briga com outro programa que esteja com o arquivo aberto.</summary>
    internal static FileStream OpenShared(string path)
    {
        try
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }
        catch (FileNotFoundException ex)
        {
            throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(path), ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ConversionException($"Não foi possível ler {Path.GetFileName(path)}. Se ele estiver aberto em outro programa, feche-o e tente de novo.", ex);
        }
    }

    internal static void Save(PdfDocument doc, string output)
    {
        if (doc.PageCount == 0) throw new ConversionException("O resultado ficaria sem páginas.");
        // Grava num temporário e renomeia: um erro no meio não deixa PDF corrompido com o nome final.
        var temp = output + ".tmp";
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(output));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            doc.Save(temp);
            File.Move(temp, output, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw ToolWorkspace.WriteError(output, ex);
        }
        finally
        {
            ToolWorkspace.TryDelete(temp);
        }
    }

    /// <summary>Grava bytes num arquivo novo, pelo mesmo caminho seguro (temporário + renomear).</summary>
    private static void WriteNew(string output, byte[] bytes)
    {
        var temp = output + ".tmp";
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(output));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, output, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw ToolWorkspace.WriteError(output, ex);
        }
        finally
        {
            ToolWorkspace.TryDelete(temp);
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
    /// Desenha em coordenadas "como a página aparece na tela": a origem é o canto superior esquerdo da área visível
    /// (CropBox, ou MediaBox se não houver), já considerando /Rotate. Assim números e marcas d'água não saem de lado
    /// nem caem fora da área visível em páginas recortadas ou com MediaBox que não começa em (0, 0).
    /// </summary>
    private static void DrawUpright(PdfPage page, Action<XGraphics, double, double> draw)
    {
        var rotate = Normalize(page.Rotate);
        var media = page.MediaBox;
        var (x1, y1, x2, y2) = Box(media);
        if (page.Elements.ContainsKey("/CropBox"))
        {
            // A área visível é a interseção do CropBox com o MediaBox.
            var (cx1, cy1, cx2, cy2) = Box(page.CropBox);
            var (ix1, iy1, ix2, iy2) = (Math.Max(x1, cx1), Math.Max(y1, cy1), Math.Min(x2, cx2), Math.Min(y2, cy2));
            if (ix2 - ix1 > 1 && iy2 - iy1 > 1) (x1, y1, x2, y2) = (ix1, iy1, ix2, iy2);
        }

        // O XGraphics do PDFsharp usa y para baixo a partir do topo do MediaBox, sem considerar a origem dele:
        // ponto (gx, gy) → espaço do PDF (gx, altura - gy).
        var height = media.Height;
        double left = x1, top = height - y2, w = x2 - x1, h = y2 - y1;
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        switch (rotate)
        {
            case 90:
                gfx.MultiplyTransform(new XMatrix(0, -1, 1, 0, left, top + h));
                draw(gfx, h, w);
                break;
            case 180:
                gfx.MultiplyTransform(new XMatrix(-1, 0, 0, -1, left + w, top + h));
                draw(gfx, w, h);
                break;
            case 270:
                gfx.MultiplyTransform(new XMatrix(0, 1, -1, 0, left + w, top));
                draw(gfx, h, w);
                break;
            default:
                gfx.MultiplyTransform(new XMatrix(1, 0, 0, 1, left, top));
                draw(gfx, w, h);
                break;
        }
    }

    private static (double X1, double Y1, double X2, double Y2) Box(PdfRectangle r) =>
        (Math.Min(r.X1, r.X2), Math.Min(r.Y1, r.Y2), Math.Max(r.X1, r.X2), Math.Max(r.Y1, r.Y2));

    /// <summary>Uma página por imagem (ou por quadro, em TIFF de várias páginas).</summary>
    private static void AddImagePages(PdfDocument doc, string imagePath, ImagePageSize size, CancellationToken ct)
    {
        foreach (var stream in PreparedImages(imagePath))
        {
            ct.ThrowIfCancellationRequested();
            using (stream) AddImagePage(doc, stream, size);
        }
    }

    private static void AddImagePage(PdfDocument doc, MemoryStream stream, ImagePageSize size)
    {
        using var image = XImage.FromStream(stream);
        var (imgW, imgH) = ImageSizeInPoints(image.PixelWidth, image.PixelHeight, image.HorizontalResolution,
            image.VerticalResolution);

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
    /// Tamanho da página "do tamanho da imagem", em pontos, pelo DPI da imagem (sem DPI, 96, como o Windows mostra).
    /// Fotos de celular dizem 72 dpi (ou nada) e virariam páginas de mais de 1 metro; quando o DPI não é de
    /// digitalização (menos de 100) e a página passaria do A4, ela é reduzida para o lado maior caber no A4.
    /// </summary>
    internal static (double Width, double Height) ImageSizeInPoints(int pixelWidth, int pixelHeight, double dpiX, double dpiY)
    {
        var trusted = dpiX >= 100 && dpiY >= 100;
        if (dpiX <= 1) dpiX = 96;
        if (dpiY <= 1) dpiY = 96;
        var w = pixelWidth * 72.0 / dpiX;
        var h = pixelHeight * 72.0 / dpiY;
        var longSide = Math.Max(w, h);
        if (!trusted && longSide > A4Height)
        {
            var scale = A4Height / longSide;
            w *= scale;
            h *= scale;
        }
        return (w, h);
    }

    /// <summary>
    /// Entrega JPEG ou PNG que o PDFsharp entende, um por página. JPEG já de pé vai sem recomprimir;
    /// o resto (HEIC, WebP, foto girada pelo EXIF, TIFF de várias páginas...) passa pelo Magick.NET.
    /// </summary>
    private static List<MemoryStream> PreparedImages(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        Images.ImageLimits.Ensure();
        try
        {
            if (ext is ".tif" or ".tiff")
            {
                using var frames = new MagickImageCollection(path);
                var list = new List<MemoryStream>();
                foreach (var frame in frames) list.Add(Encode(frame, ext));
                if (list.Count == 0) throw new ConversionException($"A imagem {Path.GetFileName(path)} está vazia.");
                return list;
            }

            using var img = Formats.IsCameraRaw(path) ? Images.CameraRaw.Read(path) : new MagickImage(path);
            var upright = img.Orientation is Orientation.Undefined or Orientation.TopLeft;
            if ((ext is ".jpg" or ".jpeg") && upright && img.ColorSpace != ColorSpace.CMYK)
            {
                return [new MemoryStream(File.ReadAllBytes(path))];
            }
            return [Encode(img, ext)];
        }
        catch (MagickException ex)
        {
            throw new ConversionException($"Não foi possível ler a imagem {Path.GetFileName(path)}.", ex);
        }
    }

    private static MemoryStream Encode(IMagickImage<byte> img, string ext)
    {
        img.AutoOrient();
        img.Strip();
        var ms = new MemoryStream();
        if (img.HasAlpha || ext is ".png" or ".gif" or ".bmp")
        {
            img.Format = MagickFormat.Png;
            // O PDFsharp não lê PNG de 1, 2 ou 4 bits (o ImageMagick grava assim imagens em preto e branco, como
            // digitalizações, ou de uma cor só): 8 bits por canal sempre.
            img.Settings.SetDefine(MagickFormat.Png, "bit-depth", "8");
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
}
