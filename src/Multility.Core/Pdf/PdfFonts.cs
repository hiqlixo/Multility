using PdfSharp.Fonts;

namespace Multility.Core.Pdf;

/// <summary>
/// O PDFsharp 6 (build Core) não acha fontes sozinho. Este resolvedor entrega uma família sans-serif
/// do sistema: Segoe UI ou Arial no Windows, DejaVu Sans ou Liberation Sans no Linux (testes).
/// </summary>
internal sealed class PdfFonts : IFontResolver
{
    public const string Family = "Multility Sans";

    private static readonly object Gate = new();
    private static bool _configured;

    private readonly string _regular;
    private readonly string _bold;

    private PdfFonts(string regular, string bold)
    {
        _regular = regular;
        _bold = bold;
    }

    public static void EnsureConfigured()
    {
        lock (Gate)
        {
            if (_configured) return;
            if (GlobalFontSettings.FontResolver is null)
            {
                var regular = FirstExisting(Candidates(bold: false))
                    ?? throw new ConversionException("Nenhuma fonte do sistema encontrada para escrever no PDF.");
                var bold = FirstExisting(Candidates(bold: true)) ?? regular;
                GlobalFontSettings.FontResolver = new PdfFonts(regular, bold);
            }
            _configured = true;
        }
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
        new(isBold ? "bold" : "regular", mustSimulateBold: false, mustSimulateItalic: isItalic);

    public byte[]? GetFont(string faceName) => File.ReadAllBytes(faceName == "bold" ? _bold : _regular);

    private static IEnumerable<string> Candidates(bool bold)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (!string.IsNullOrEmpty(windows))
        {
            yield return Path.Combine(windows, bold ? "segoeuib.ttf" : "segoeui.ttf");
            yield return Path.Combine(windows, bold ? "arialbd.ttf" : "arial.ttf");
        }
        foreach (var dir in new[] { "/usr/share/fonts/truetype/dejavu", "/usr/share/fonts/dejavu" })
        {
            yield return Path.Combine(dir, bold ? "DejaVuSans-Bold.ttf" : "DejaVuSans.ttf");
        }
        yield return Path.Combine("/usr/share/fonts/truetype/liberation", bold ? "LiberationSans-Bold.ttf" : "LiberationSans-Regular.ttf");
    }

    private static string? FirstExisting(IEnumerable<string> paths) => paths.FirstOrDefault(File.Exists);
}
