using System.Globalization;
using Multility.Core.External;

namespace Multility.Core.Pdf;

public enum CompressionLevel
{
    /// <summary>Imagens a 300 dpi: quase sem perda visível.</summary>
    Light,
    /// <summary>Imagens a 150 dpi: bom para e-mail e sistemas.</summary>
    Recommended,
    /// <summary>Imagens a 72 dpi: o menor arquivo; só para leitura na tela.</summary>
    Strong,
}

public sealed record CompressionResult(string? OutputPath, long InputBytes, long OutputBytes)
{
    /// <summary>false = não reduziu; nenhum arquivo foi criado.</summary>
    public bool Reduced => OutputPath is not null;
}

/// <summary>Compressão de PDF com o Ghostscript (pdfwrite).</summary>
public static class PdfCompressor
{
    public static string? LocateGhostscript() => ExternalTool.Locate("MULTILITY_GHOSTSCRIPT", "ghostscript",
        OperatingSystem.IsWindows() ? ["gswin64c.exe", "gswin32c.exe"] : ["gs"]);

    public static IReadOnlyList<string> BuildArguments(string input, string output, CompressionLevel level)
    {
        var preset = level switch
        {
            CompressionLevel.Light => "/printer",
            CompressionLevel.Strong => "/screen",
            _ => "/ebook",
        };
        return
        [
            "-sDEVICE=pdfwrite",
            "-dCompatibilityLevel=1.6",
            "-dPDFSETTINGS=" + preset,
            "-dDetectDuplicateImages=true",
            "-dCompressFonts=true",
            "-dSubsetFonts=true",
            "-dAutoRotatePages=/None",
            "-dNOPAUSE",
            "-dBATCH",
            "-dQUIET",
            "-dSAFER",
            "-sOutputFile=" + output,
            input,
        ];
    }

    /// <summary>
    /// Comprime. Se o resultado não ficar ao menos 3% menor, apaga-o e devolve <see cref="CompressionResult.Reduced"/> = false.
    /// </summary>
    public static async Task<CompressionResult> CompressAsync(string input, string output, CompressionLevel level,
        CancellationToken ct = default)
    {
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(input));
        var gs = LocateGhostscript()
            ?? throw new ConversionException("Ghostscript não encontrado. Mantenha a pasta \"ghostscript\" ao lado do Multility.exe.");

        if (PdfSecurity.LocateQpdf() is not null && await PdfSecurity.IsEncryptedAsync(input, ct).ConfigureAwait(false))
        {
            throw new ConversionException("O PDF tem senha. Use \"Desbloquear PDF\" antes de comprimir.");
        }

        var inputBytes = new FileInfo(input).Length;
        var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, "." + Guid.NewGuid().ToString("N") + ".pdf.tmp");
        try
        {
            var r = await ExternalTool.RunAsync(gs, BuildArguments(input, temp, level), ct).ConfigureAwait(false);
            if (r.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0)
            {
                throw new ConversionException("Ghostscript falhou: " + PdfSecurity.LastLine(r.Error + "\n" + r.Output));
            }

            var outBytes = new FileInfo(temp).Length;
            if (outBytes > inputBytes * 0.97) return new CompressionResult(null, inputBytes, outBytes);

            File.Move(temp, output, overwrite: false);
            return new CompressionResult(output, inputBytes, outBytes);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
        }
    }

    public static string Percent(long before, long after) =>
        before <= 0 ? "" : (1 - after / (double)before).ToString("P0", CultureInfo.GetCultureInfo("pt-BR"));
}
