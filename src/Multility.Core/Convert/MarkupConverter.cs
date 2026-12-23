using Multility.Core.Text;

namespace Multility.Core.Conversion;

/// <summary>
/// Motor que imprime HTML em PDF. O Core não depende de WPF nem do WebView2: o App registra a implementação em
/// <see cref="AutoConvert.HtmlToPdf"/> ao iniciar (WebView2 do Windows, <c>PrintToPdfAsync</c>).
/// </summary>
public interface IHtmlToPdf
{
    /// <summary>Por que o PDF não pode ser gerado (ex.: falta o WebView2 Runtime), ou null se pode. Mensagem em pt-BR.</summary>
    string? UnavailableReason { get; }

    /// <summary>
    /// Grava <paramref name="outputPdf"/> (A4) a partir de um documento HTML completo. Endereços relativos usam
    /// <c>&lt;base href="https://multility-base.example/"&gt;</c> (<see cref="MarkupHtml.BaseHref"/>): a implementação deve servir
    /// <paramref name="baseDir"/> nesse host. Erros esperados: <see cref="ConversionException"/>.
    /// </summary>
    Task ConvertAsync(string html, string baseDir, string outputPdf, CancellationToken ct);
}

/// <summary>Markdown → PDF ou HTML, e HTML → PDF.</summary>
public static class MarkupConverter
{
    public static async Task<TextConversionResult> ConvertAsync(string input, OutputFormat format, ConversionOptions options,
        IProgress<double>? progress, CancellationToken ct)
    {
        var markdown = TextTargets.IsMarkdown(input);
        var title = Path.GetFileNameWithoutExtension(input);
        progress?.Report(0.05);

        if (format.Id == TextTargets.MarkupHtml.Id)
        {
            if (!markdown) return TextConversionResult.Nothing("Já é HTML; nada foi criado.");
            var page = MarkupHtml.ToHtml(TextOps.Normalize(TextFiles.Read(input)), title);
            var output = TextOutput.Reserve(input, "", ".html", options.OutputDirectory);
            await TextOutput.WriteAsync(output, new System.Text.UTF8Encoding(false).GetBytes(TextOps.ToWindows(TextOps.Normalize(page))), ct)
                .ConfigureAwait(false);
            progress?.Report(1);
            return new TextConversionResult([output]);
        }

        if (format.Id != TextTargets.MarkupPdf.Id) throw new ConversionException($"{format.Label} não se aplica a Markdown/HTML.");
        if (TextTargets.PdfUnavailableReason is { } reason) throw new ConversionException(reason);
        var engine = AutoConvert.HtmlToPdf!;

        var text = TextFiles.Read(input);
        var html = markdown ? MarkupHtml.ToPrintHtml(TextOps.Normalize(text), title) : MarkupHtml.WithBase(text);
        var baseDir = Path.GetDirectoryName(Path.GetFullPath(input))!;
        progress?.Report(0.2);

        var pdf = TextOutput.Reserve(input, "", ".pdf", options.OutputDirectory);
        var temp = Path.Combine(Path.GetTempPath(), $"multility-{Guid.NewGuid():N}.pdf");
        try
        {
            await engine.ConvertAsync(html, baseDir, temp, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (!File.Exists(temp) || new FileInfo(temp).Length == 0) throw new ConversionException("O PDF não foi gerado.");
            TextOutput.Deliver(temp, pdf);
        }
        catch
        {
            Pdf.ToolWorkspace.TryDelete(temp);
            TextOutput.Discard(pdf);
            throw;
        }
        progress?.Report(1);
        return new TextConversionResult([pdf], MarkupHtml.HasRemoteContent(html) ? MarkupHtml.RemoteNote : null);
    }
}
