using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ImageMagick;
using Multility.Core.External;
using Multility.Core.Pdf;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace Multility.Core.Ocr;

/// <summary>Opções do OCR, preenchidas pela tela.</summary>
public sealed record OcrSettings
{
    /// <summary>Idiomas do Tesseract, ex.: "por", "eng", "por+eng".</summary>
    public string Languages { get; init; } = "por+eng";
    /// <summary>Resolução com que as páginas do PDF são renderizadas para o reconhecimento.</summary>
    public int Dpi { get; init; } = 300;
    /// <summary>Também grava o texto reconhecido em "_ocr.txt".</summary>
    public bool SaveText { get; init; }
    /// <summary>Páginas de PDF que já têm texto são copiadas como estão, sem OCR.</summary>
    public bool SkipPagesWithText { get; init; } = true;
    /// <summary>Nulo = ao lado do original.</summary>
    public string? OutputDirectory { get; init; }
}

/// <summary>
/// OCR com o Tesseract (programa externo, como o QPDF e o Ghostscript). Cada página vira uma imagem JPEG numa pasta
/// temporária; o Tesseract lê a lista e gera um único PDF com a imagem e o texto invisível por cima, e o .txt.
/// </summary>
public static class OcrEngine
{
    /// <summary>Qualidade do JPEG das páginas renderizadas: é a imagem que fica no PDF final.</summary>
    private const int JpegQuality = 85;

    public static string? LocateTesseract() =>
        ExternalTool.Locate("MULTILITY_TESSERACT", "tesseract", OperatingSystem.IsWindows() ? "tesseract.exe" : "tesseract");

    private static string Tesseract() => LocateTesseract()
        ?? throw new ConversionException("Tesseract não encontrado. Mantenha a pasta \"tesseract\" ao lado do Multility.exe.");

    /// <summary>
    /// Reconhece o texto de um PDF ou imagem. Devolve o PDF pesquisável (e o .txt, se pedido) ou lista vazia quando
    /// todas as páginas já tinham texto e <see cref="OcrSettings.SkipPagesWithText"/> está ligado.
    /// </summary>
    public static async Task<IReadOnlyList<string>> RunAsync(string input, OcrSettings settings,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(input));
        var languages = NormalizeLanguages(settings.Languages);
        var tesseract = Tesseract();
        var kind = FileKinds.Detect(input);
        if (kind is not (FileKind.Pdf or FileKind.Image))
        {
            throw new ConversionException("O OCR aceita PDF ou imagem.");
        }

        var work = Directory.CreateTempSubdirectory("multility-ocr-").FullName;
        try
        {
            // 1) Páginas como imagens (0–30%).
            var render = new Progress01(progress, 0, 0.3);
            Prepared prepared = kind == FileKind.Pdf
                ? await Task.Run(() => PreparePdf(input, settings, work, render, ct), ct).ConfigureAwait(false)
                : await Task.Run(() => PrepareImage(input, work, render, ct), ct).ConfigureAwait(false);

            if (prepared.Images.Count == 0) return [];

            // 2) Tesseract (30–95%): uma chamada para o arquivo todo, o modelo é carregado uma vez só.
            await File.WriteAllLinesAsync(Path.Combine(work, "paginas.txt"), prepared.Images, ct).ConfigureAwait(false);
            await RunTesseractAsync(tesseract, languages, prepared.Dpi, work, prepared.Images.Count,
                new Progress01(progress, 0.3, 0.95), ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            var ocrPdf = Path.Combine(work, "saida.pdf");
            var ocrTxt = Path.Combine(work, "saida.txt");
            if (!File.Exists(ocrPdf) || new FileInfo(ocrPdf).Length == 0)
            {
                throw new ConversionException("O Tesseract terminou sem gerar o PDF.");
            }

            // 3) Saída ao lado do original (95–100%).
            var output = OutputPaths.WithSuffix(input, "_ocr", ".pdf", settings.OutputDirectory);
            var outputs = new List<string>();
            try
            {
                if (prepared.KeptPages.Count == 0)
                {
                    ToolWorkspace.Deliver(ocrPdf, output);
                }
                else
                {
                    await Task.Run(() => Assemble(input, ocrPdf, prepared.KeptPages, output), ct).ConfigureAwait(false);
                }
                outputs.Add(output);

                if (settings.SaveText)
                {
                    var txt = Path.ChangeExtension(output, ".txt");
                    if (File.Exists(txt)) txt = OutputPaths.WithSuffix(input, "_ocr", ".txt", settings.OutputDirectory);
                    var pages = File.Exists(ocrTxt) ? await File.ReadAllTextAsync(ocrTxt, ct).ConfigureAwait(false) : "";
                    var text = FormatText(pages, prepared.PageCount, prepared.KeptPages);
                    var temp = Path.Combine(work, "texto.txt");
                    await File.WriteAllTextAsync(temp, text, new UTF8Encoding(false), ct).ConfigureAwait(false);
                    ToolWorkspace.Deliver(temp, txt);
                    outputs.Add(txt);
                }
            }
            catch
            {
                // Cancelado ou com erro na reta final: não deixa um "_ocr.pdf" sem o .txt pedido, nem vice-versa.
                foreach (var path in outputs) ToolWorkspace.TryDelete(path);
                throw;
            }

            progress?.Report(1);
            return outputs;
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // ---- Preparação das páginas ----

    /// <param name="Images">Nomes dos JPEGs na pasta de trabalho, na ordem.</param>
    /// <param name="PageCount">Páginas do arquivo original.</param>
    /// <param name="KeptPages">Páginas (a partir de 1) que já tinham texto e ficam como estão.</param>
    private sealed record Prepared(List<string> Images, int Dpi, int PageCount, IReadOnlySet<int> KeptPages);

    private static Prepared PreparePdf(string input, OcrSettings settings, string work, IProgress<double> progress,
        CancellationToken ct)
    {
        using var stream = PdfOps.OpenShared(input);
        int count;
        try
        {
            count = PDFtoImage.Conversion.GetPageSizes(stream, leaveOpen: true).Count;
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            throw PdfOps.RenderError(input, ex);
        }
        if (count == 0) throw new ConversionException("O PDF não tem páginas.");

        var kept = new HashSet<int>();
        if (settings.SkipPagesWithText)
        {
            var withText = PagesWithText(input);
            if (withText is not null && withText.Length == count)
            {
                for (var p = 1; p <= count; p++) if (withText[p - 1]) kept.Add(p);
            }
        }

        var dpi = Math.Clamp(settings.Dpi, 72, 600);
        var options = new PDFtoImage.RenderOptions
        {
            Dpi = dpi,
            WithAnnotations = true,
            WithFormFill = true,
            BackgroundColor = SKColors.White,
        };
        var images = new List<string>();
        var toRender = Enumerable.Range(1, count).Where(p => !kept.Contains(p)).ToList();
        if (toRender.Count == 0) return new Prepared(images, dpi, count, kept);

        // O PDF é aberto uma vez só para todas as páginas (e lido do disco aos poucos).
        stream.Position = 0;
        using var bitmaps = PDFtoImage.Conversion.ToImages(stream, toRender.Select(p => p - 1), leaveOpen: true, options: options)
            .GetEnumerator();
        for (var i = 0; i < toRender.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            SKBitmap bitmap;
            try
            {
                if (!bitmaps.MoveNext()) break;
                bitmap = bitmaps.Current;
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                throw PdfOps.RenderError(input, ex);
            }
            var name = $"p{toRender[i]:D5}.jpg";
            using (bitmap)
            using (var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, JpegQuality))
            using (var file = File.Create(Path.Combine(work, name)))
            {
                data.SaveTo(file);
            }
            images.Add(name);
            progress.Report((i + 1) / (double)toRender.Count);
        }
        return new Prepared(images, dpi, count, kept);
    }

    /// <summary>
    /// Imagem (todas as páginas, no caso de TIFF): aplica a rotação EXIF, tira a transparência e grava em JPEG,
    /// que o Tesseract embute no PDF como está.
    /// </summary>
    private static Prepared PrepareImage(string input, string work, IProgress<double> progress, CancellationToken ct)
    {
        Images.ImageLimits.Ensure();
        using var frames = new MagickImageCollection();
        try
        {
            frames.Read(input);
        }
        catch (MagickException ex)
        {
            throw new ConversionException("Não foi possível ler a imagem: " + ex.Message, ex);
        }
        if (frames.Count == 0) throw new ConversionException("A imagem está vazia.");

        var dpi = ImageDpi(frames[0]);
        var images = new List<string>();
        for (var i = 0; i < frames.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var frame = frames[i];
            frame.AutoOrient();
            if (frame.HasAlpha)
            {
                frame.BackgroundColor = MagickColors.White;
                frame.Alpha(AlphaAction.Remove);
            }
            if (frame.ColorSpace == ColorSpace.CMYK) frame.TransformColorSpace(ColorProfiles.SRGB);
            frame.Strip();
            frame.Density = new Density(dpi, dpi, DensityUnit.PixelsPerInch);
            frame.Quality = 90;
            var name = $"p{i + 1:D5}.jpg";
            frame.Write(Path.Combine(work, name), MagickFormat.Jpeg);
            images.Add(name);
            progress.Report((i + 1) / (double)frames.Count);
        }
        return new Prepared(images, dpi, frames.Count, new HashSet<int>());
    }

    /// <summary>
    /// Resolução usada para o tamanho da página no PDF. Digitalizações trazem a sua; fotos de celular costumam dizer
    /// 72 dpi, o que faria uma página enorme: nesse caso a página fica com o lado maior de um A4.
    /// </summary>
    internal static int ImageDpi(IMagickImage image)
    {
        var d = image.Density;
        var x = d.Units == DensityUnit.PixelsPerCentimeter ? d.X * 2.54 : d.X;
        if (d.Units != DensityUnit.Undefined && x is >= 100 and <= 1200) return (int)Math.Round(x);
        var longSide = Math.Max(image.Width, image.Height);
        return Math.Clamp((int)Math.Round(longSide / 11.69), 70, 1200);
    }

    // ---- Tesseract ----

    private static async Task RunTesseractAsync(string tesseract, string languages, int dpi, string work, int pages,
        IProgress<double> progress, CancellationToken ct)
    {
        // Caminhos relativos à pasta de trabalho (só ASCII): o Tesseract no Windows não lida bem com acentos nos caminhos.
        List<string> args = ["paginas.txt", "saida", "-l", languages, "--dpi", dpi.ToString(CultureInfo.InvariantCulture)];
        Dictionary<string, string?> env = [];
        var tessdata = Path.Combine(Path.GetDirectoryName(tesseract)!, "tessdata");
        if (Directory.Exists(tessdata))
        {
            if (IsAscii(tessdata)) args.AddRange(["--tessdata-dir", tessdata]);
            // Sem a variável, o Tesseract do Windows procura a pasta tessdata ao lado do executável.
            env["TESSDATA_PREFIX"] = null;
        }
        args.AddRange(["pdf", "txt"]);

        var started = 0;
        var options = new ExternalTool.RunOptions
        {
            WorkingDirectory = work,
            Environment = env,
            // "Page 3 : p00003.jpg" — o Tesseract avisa ao começar cada página da lista.
            OnLine = line =>
            {
                if (!line.StartsWith("Page ", StringComparison.Ordinal)) return;
                var n = Interlocked.Increment(ref started);
                progress.Report(Math.Clamp((n - 1) / (double)pages, 0, 1));
            },
        };
        var r = await ExternalTool.RunAsync(tesseract, args, ct, options).ConfigureAwait(false);
        if (r.ExitCode != 0)
        {
            var all = r.Error + "\n" + r.Output;
            if (Regex.Match(all, @"Failed loading language '([^']+)'") is { Success: true } m)
            {
                throw new ConversionException(
                    $"Modelo do idioma \"{m.Groups[1].Value}\" não encontrado. Mantenha a pasta \"tesseract\\tessdata\" ao lado do Multility.exe.");
            }
            throw new ConversionException("Tesseract falhou: " + PdfSecurity.LastLine(all));
        }
        progress.Report(1);
    }

    /// <summary>"por+eng" e afins; recusa qualquer coisa que não seja código de idioma.</summary>
    internal static string NormalizeLanguages(string? languages)
    {
        var value = (languages ?? "").Trim().ToLowerInvariant().Replace(" ", "");
        if (!Regex.IsMatch(value, "^[a-z_]{3,}(\\+[a-z_]{3,})*$"))
        {
            throw new ConversionException("Escolha o idioma do texto.");
        }
        return value;
    }

    private static bool IsAscii(string s) => s.All(c => c < 128);

    // ---- Páginas que já têm texto ----

    /// <summary>
    /// true para cada página cujo conteúdo desenha texto (operadores Tj, TJ, ' e "), inclusive dentro de formulários
    /// XObject. Nulo se o PDFsharp não conseguir ler o arquivo (aí todas as páginas passam pelo OCR).
    /// </summary>
    internal static bool[]? PagesWithText(string path)
    {
        try
        {
            using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            var result = new bool[doc.PageCount];
            for (var i = 0; i < doc.PageCount; i++)
            {
                var page = doc.Pages[i];
                result[i] = HasText(ContentReader.ReadContent(page)) || FormsHaveText(page.Elements.GetDictionary("/Resources"), 0);
            }
            return result;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static bool HasText(CSequence sequence)
    {
        foreach (var item in sequence)
        {
            switch (item)
            {
                case COperator op when op.OpCode.OpCodeName is OpCodeName.Tj or OpCodeName.TJ
                    or OpCodeName.QuoteSingle or OpCodeName.QuoteDouble:
                    return true;
                case CSequence inner when HasText(inner):
                    return true;
            }
        }
        return false;
    }

    private static bool FormsHaveText(PdfDictionary? resources, int depth)
    {
        if (resources is null || depth > 4) return false;
        var xobjects = resources.Elements.GetDictionary("/XObject");
        if (xobjects is null) return false;
        foreach (var name in xobjects.Elements.Keys)
        {
            if (xobjects.Elements.GetDictionary(name) is not { } form) continue;
            if (form.Elements.GetName("/Subtype") != "/Form" || form.Stream is null) continue;
            if (HasText(ContentReader.ReadContent(form.Stream.UnfilteredValue))) return true;
            if (FormsHaveText(form.Elements.GetDictionary("/Resources"), depth + 1)) return true;
        }
        return false;
    }

    /// <summary>Junta as páginas que já tinham texto (do original) com as que passaram pelo OCR, na ordem original.</summary>
    private static void Assemble(string original, string ocrPdf, IReadOnlySet<int> kept, string output)
    {
        using var source = PdfOps.Open(original, PdfDocumentOpenMode.Import);
        using var ocr = PdfOps.Open(ocrPdf, PdfDocumentOpenMode.Import);
        using var doc = PdfOps.NewDocument();
        var next = 0;
        for (var p = 1; p <= source.PageCount; p++)
        {
            doc.AddPage(kept.Contains(p) ? source.Pages[p - 1] : ocr.Pages[next++]);
        }
        PdfOps.Save(doc, output);
    }

    // ---- Texto ----

    /// <summary>
    /// O .txt do Tesseract separa as páginas com quebra de página (\f). Aqui cada página ganha um cabeçalho, e as que
    /// já tinham texto no PDF aparecem indicadas.
    /// </summary>
    internal static string FormatText(string tesseractText, int pageCount, IReadOnlySet<int> kept)
    {
        var ocrPages = tesseractText.Replace("\r\n", "\n").Split('\f');
        var sb = new StringBuilder();
        var next = 0;
        for (var p = 1; p <= pageCount; p++)
        {
            string body;
            if (kept.Contains(p)) body = "[Esta página já tinha texto no PDF e não passou pelo OCR.]";
            else body = next < ocrPages.Length ? ocrPages[next++].Trim('\n', ' ') : "";

            if (pageCount > 1)
            {
                if (p > 1) sb.Append('\n');
                sb.Append("--- Página ").Append(p).Append(" ---\n");
            }
            sb.Append(body).Append('\n');
        }
        return sb.ToString().Replace("\n", Environment.NewLine);
    }

    /// <summary>Repassa o progresso de uma etapa (0 a 1) para uma faixa do total.</summary>
    private sealed class Progress01(IProgress<double>? target, double from, double to) : IProgress<double>
    {
        public void Report(double value) => target?.Report(from + (to - from) * Math.Clamp(value, 0, 1));
    }
}
