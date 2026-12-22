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

    public const string MissingMessage =
        "Ghostscript não encontrado. Mantenha a pasta \"ghostscript\" ao lado do Multility.exe.";

    /// <summary>
    /// Comprime. Se o resultado não ficar ao menos 3% menor, descarta-o e devolve <see cref="CompressionResult.Reduced"/> = false.
    /// O Ghostscript roda numa pasta temporária com nomes só ASCII (acentos e "%" no caminho atrapalham o Ghostscript).
    /// </summary>
    public static async Task<CompressionResult> CompressAsync(string input, string output, CompressionLevel level,
        CancellationToken ct = default)
    {
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(input));
        var gs = LocateGhostscript() ?? throw new ConversionException(MissingMessage);
        var displayName = Path.GetFileName(input);

        using var ws = ToolWorkspace.Create();
        var name = await ws.CopyInputAsync(input, ct).ConfigureAwait(false);
        // PDF só com restrições (sem senha de abertura) o Ghostscript lê normalmente; com senha de abertura, não.
        if (PdfSecurity.LocateQpdf() is not null &&
            await PdfSecurity.ProtectionAsync(ws, name, displayName, ct).ConfigureAwait(false) == PdfProtection.OpenPassword)
        {
            throw new ConversionException(PasswordMessage);
        }

        var inputBytes = new FileInfo(input).Length;
        var temp = ws.PathOf(ToolWorkspace.OutputName);
        var r = await ExternalTool.RunAsync(gs, BuildArguments(name, ToolWorkspace.OutputName, level), ct, ws.Options)
            .ConfigureAwait(false);
        if (r.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0)
        {
            var all = r.Error + "\n" + r.Output;
            // O Ghostscript às vezes sai com código 0 mesmo sem conseguir ler o arquivo.
            if (all.Contains("password", StringComparison.OrdinalIgnoreCase)) throw new ConversionException(PasswordMessage);
            if (all.Contains("Couldn't initialise file", StringComparison.OrdinalIgnoreCase) ||
                all.Contains("No pages will be processed", StringComparison.OrdinalIgnoreCase))
            {
                throw PdfSecurity.Damaged(displayName);
            }
            throw new ConversionException("Ghostscript falhou: " + PdfSecurity.LastLine(all));
        }

        var outBytes = new FileInfo(temp).Length;
        if (outBytes > inputBytes * 0.97) return new CompressionResult(null, inputBytes, outBytes);

        ToolWorkspace.Deliver(temp, output);
        return new CompressionResult(output, inputBytes, outBytes);
    }

    private const string PasswordMessage = "O PDF pede senha para abrir. Use \"Desbloquear PDF\" antes de comprimir.";

    public static string Percent(long before, long after) =>
        before <= 0 ? "" : (1 - after / (double)before).ToString("P0", CultureInfo.GetCultureInfo("pt-BR"));
}
