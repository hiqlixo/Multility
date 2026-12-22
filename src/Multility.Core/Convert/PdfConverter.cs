using System.Text;
using System.Text.RegularExpressions;
using ImageMagick;
using Multility.Core.External;
using Multility.Core.Pdf;

namespace Multility.Core;

/// <summary>
/// PDF → texto, PDF → PDF/A-2b e PDF → tons de cinza com o Ghostscript que acompanha o Multility. Como na compressão,
/// o Ghostscript roda numa pasta temporária com nomes só ASCII (<see cref="ToolWorkspace"/>), apagada ao terminar,
/// falhar ou cancelar; o resultado só ganha o nome final quando está completo.
/// </summary>
public static partial class PdfConverter
{
    private const string TextName = "saida.txt";
    /// <summary>Um .txt por página ("pagina-00001.txt"...), para separar as páginas no texto final.</summary>
    private const string PageTextPattern = "pagina-%05d.txt";
    private const string IccName = "srgb.icc";
    private const string PdfADefName = "pdfa_def.ps";

    private static readonly Lazy<bool> Available = new(() => PdfCompressor.LocateGhostscript() is not null);

    /// <summary>O Ghostscript foi encontrado (conferido uma vez por execução): sem ele as saídas de documento nem aparecem.</summary>
    public static bool IsAvailable => Available.Value;

    public const string MissingMessage =
        "Ghostscript não encontrado: PDF → texto, PDF/A e tons de cinza precisam dele. Mantenha a pasta \"ghostscript\" ao lado do Multility.exe.";

    /// <summary>Converte e devolve o caminho do arquivo gerado, ao lado do original (ou em <paramref name="outputDirectory"/>).</summary>
    public static Task<string> ConvertAsync(string input, OutputFormat format, string? outputDirectory,
        IProgress<double>? progress = null, CancellationToken ct = default) =>
        ConvertAsync(input, format, outputDirectory, PdfCompressor.LocateGhostscript(), progress, ct);

    internal static async Task<string> ConvertAsync(string input, OutputFormat format, string? outputDirectory, string? gs,
        IProgress<double>? progress, CancellationToken ct)
    {
        if (!PdfTargets.Contains(format)) throw new ArgumentException($"Formato de documento desconhecido: {format.Id}", nameof(format));
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado: " + Path.GetFileName(input));
        if (gs is null) throw new ConversionException(MissingMessage);
        var displayName = Path.GetFileName(input);
        progress?.Report(0.02);

        using var ws = ToolWorkspace.Create();
        var name = await ws.CopyInputAsync(input, ct).ConfigureAwait(false);
        // PDF só com restrições (sem senha de abertura) o Ghostscript lê normalmente; com senha de abertura, não.
        if (PdfSecurity.LocateQpdf() is not null &&
            await PdfSecurity.ProtectionAsync(ws, name, displayName, ct).ConfigureAwait(false) == PdfProtection.OpenPassword)
        {
            throw new ConversionException(PdfOps.PasswordMessage(displayName));
        }

        var isText = format.Id == PdfTargets.Text.Id;
        var outName = isText ? PageTextPattern : ToolWorkspace.OutputName;
        if (format.Id == PdfTargets.PdfA.Id)
        {
            // O pacote leva só o gswin64c.exe e a DLL, sem as pastas lib/ e iccprofiles/ da instalação: o perfil sRGB
            // (o mesmo que o Magick.NET embute) e o arquivo de definição do PDF/A são gravados aqui, na pasta temporária.
            await File.WriteAllBytesAsync(ws.PathOf(IccName), ColorProfiles.SRGB.ToByteArray(), ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(ws.PathOf(PdfADefName), PdfADefinition, Encoding.ASCII, ct).ConfigureAwait(false);
        }

        var pages = 0;
        var options = ws.Options with { OnLine = line => pages = ReportPage(line, pages, progress) };
        var r = await ExternalTool.RunAsync(gs, BuildArguments(format, name, outName), ct, options).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();

        var pageTexts = isText ? Directory.GetFiles(ws.Dir, "pagina-*.txt").Order(StringComparer.Ordinal).ToList() : [];
        var temp = ws.PathOf(isText ? TextName : outName);
        var all = r.Error + "\n" + r.Output;
        // O Ghostscript às vezes sai com código 0 mesmo sem conseguir ler o arquivo (e deixa um .txt vazio).
        var unreadable = all.Contains("Couldn't initialise file", StringComparison.OrdinalIgnoreCase) ||
                         all.Contains("No pages will be processed", StringComparison.OrdinalIgnoreCase);
        if (unreadable || r.ExitCode != 0 || (isText ? pageTexts.Count == 0 : !File.Exists(temp) || !LooksLikePdf(temp)))
        {
            if (all.Contains("password", StringComparison.OrdinalIgnoreCase)) throw new ConversionException(PdfOps.PasswordMessage(displayName));
            if (unreadable) throw PdfSecurity.Damaged(displayName);
            throw new ConversionException("Ghostscript falhou: " + PdfSecurity.LastLine(all));
        }

        if (isText)
        {
            // Páginas separadas por duas linhas em branco; página sem texto (imagem) não deixa buraco.
            var parts = new List<string>();
            foreach (var page in pageTexts)
            {
                var tidy = Tidy(await File.ReadAllTextAsync(page, Encoding.UTF8, ct).ConfigureAwait(false));
                if (tidy.Length > 0) parts.Add(tidy);
            }
            var text = string.Join("\r\n\r\n", parts);
            if (text.Length == 0)
            {
                throw new ConversionException(
                    $"{displayName} não tem texto para copiar: parece um documento escaneado (só imagens). " +
                    "Use \"OCR: PDF pesquisável\" para reconhecer o texto e depois converta o resultado.");
            }
            // UTF-8 com BOM e CRLF: o Bloco de Notas (e o Excel, o Word...) reconhecem os acentos sem perguntar.
            await File.WriteAllTextAsync(temp, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct).ConfigureAwait(false);
        }

        ct.ThrowIfCancellationRequested();
        var output = OutputPaths.WithSuffix(input, PdfTargets.SuffixOf(format), format.Extension, outputDirectory);
        ToolWorkspace.Deliver(temp, output);
        progress?.Report(1);
        return output;
    }

    internal static IReadOnlyList<string> BuildArguments(OutputFormat format, string input, string output)
    {
        List<string> args = format.Id switch
        {
            "pdf-txt" => ["-sDEVICE=txtwrite"],
            "pdf-pdfa" =>
            [
                "-sDEVICE=pdfwrite",
                "-dPDFA=2",
                "-dPDFACompatibilityPolicy=1",
                "-sColorConversionStrategy=RGB",
                "--permit-file-read=" + IccName,
            ],
            "pdf-gray" =>
            [
                "-sDEVICE=pdfwrite",
                "-sColorConversionStrategy=Gray",
                "-dProcessColorModel=/DeviceGray",
            ],
            _ => throw new ArgumentException($"Formato de documento desconhecido: {format.Id}", nameof(format)),
        };
        if (format.Id != "pdf-txt") args.AddRange(["-dAutoRotatePages=/None", "-dDetectDuplicateImages=true"]);
        // Sem -dQUIET: as linhas "Page N" acompanham o progresso.
        args.AddRange(["-dNOPAUSE", "-dBATCH", "-dSAFER", "-sOutputFile=" + output]);
        if (format.Id == "pdf-pdfa") args.Add(PdfADefName);
        args.Add(input);
        return args;
    }

    /// <summary>
    /// Versão enxuta do PDFA_def.ps do Ghostscript, para RGB: embute o perfil sRGB como OutputIntent, exigido pelo PDF/A.
    /// </summary>
    private const string PdfADefinition = """
        %!
        % Multility: PDF/A com perfil de saida sRGB.
        [/_objdef {icc_PDFA} /type /stream /OBJ pdfmark
        [{icc_PDFA} << /N 3 >> /PUT pdfmark
        [{icc_PDFA} (srgb.icc) (r) file /PUT pdfmark
        [/_objdef {OutputIntent_PDFA} /type /dict /OBJ pdfmark
        [{OutputIntent_PDFA} <<
          /Type /OutputIntent
          /S /GTS_PDFA1
          /DestOutputProfile {icc_PDFA}
          /OutputConditionIdentifier (sRGB IEC61966-2.1)
          /Info (sRGB IEC61966-2.1)
        >> /PUT pdfmark
        [{Catalog} << /OutputIntents [ {OutputIntent_PDFA} ] >> /PUT pdfmark

        """;

    /// <summary>"Processing pages 1 through 12." dá o total; cada "Page 3" avança a barra.</summary>
    private static int ReportPage(string line, int pages, IProgress<double>? progress)
    {
        var total = TotalPattern().Match(line);
        if (total.Success && int.TryParse(total.Groups[2].Value, out var last) && int.TryParse(total.Groups[1].Value, out var first))
        {
            return Math.Max(1, last - first + 1);
        }
        var page = PagePattern().Match(line);
        if (page.Success && pages > 0 && int.TryParse(page.Groups[1].Value, out var n))
        {
            progress?.Report(0.05 + 0.9 * Math.Clamp((n - 1) / (double)pages, 0, 1));
        }
        return pages;
    }

    [GeneratedRegex(@"^Processing pages (\d+) through (\d+)\.")]
    private static partial Regex TotalPattern();

    [GeneratedRegex(@"^Page (\d+)\s*$")]
    private static partial Regex PagePattern();

    private static bool LooksLikePdf(string path)
    {
        var info = new FileInfo(path);
        if (info.Length < 8) return false;
        Span<byte> head = stackalloc byte[5];
        using var f = File.OpenRead(path);
        return f.Read(head) == 5 && head.SequenceEqual("%PDF-"u8);
    }

    /// <summary>
    /// Arruma o texto do txtwrite: tira espaços no fim das linhas e a margem esquerda comum a todas, junta sequências
    /// longas de linhas vazias e usa CRLF. Só espaços (PDF escaneado) vira texto vazio.
    /// </summary>
    internal static string Tidy(string raw)
    {
        var lines = raw.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\f', '\n').TrimStart('\uFEFF')
            .Split('\n').Select(l => l.TrimEnd()).ToList();
        while (lines.Count > 0 && lines[0].Length == 0) lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        if (lines.Count == 0) return "";

        var margin = lines.Where(l => l.Length > 0).Min(l => l.Length - l.TrimStart(' ').Length);
        var sb = new StringBuilder();
        var blank = 0;
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                if (++blank > 2) continue;
            }
            else
            {
                blank = 0;
            }
            sb.Append(line.Length >= margin ? line[margin..] : line).Append("\r\n");
        }
        return sb.ToString();
    }
}
