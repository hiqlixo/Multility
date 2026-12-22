namespace Multility.Core;

/// <summary>
/// Saídas de documento para PDFs no Conversor: texto, PDF/A e tons de cinza (todas pelo Ghostscript, em
/// <see cref="PdfConverter"/>). Não são imagem, áudio nem vídeo, por isso ficam fora de <see cref="Formats.All"/>.
/// </summary>
public static class PdfTargets
{
    /// <summary>PDF → texto (.txt em UTF-8 com BOM e quebras CRLF, que o Bloco de Notas abre bem).</summary>
    public static readonly OutputFormat Text = new("pdf-txt", "Texto (TXT)", ".txt", MediaKind.Unknown, []);

    /// <summary>PDF → PDF/A-2b (arquivamento de longo prazo: fontes embutidas, perfil de cor sRGB).</summary>
    public static readonly OutputFormat PdfA = new("pdf-pdfa", "PDF/A", ".pdf", MediaKind.Unknown, []);

    /// <summary>PDF → PDF em tons de cinza (texto, desenhos e imagens).</summary>
    public static readonly OutputFormat Gray = new("pdf-gray", "Tons de cinza", ".pdf", MediaKind.Unknown, []);

    public static readonly IReadOnlyList<OutputFormat> All = [Text, PdfA, Gray];

    public static bool Contains(OutputFormat format) => All.Any(f => f.Id == format.Id);

    /// <summary>Sufixo do arquivo gerado: "laudo.txt", "laudo_pdfa.pdf", "laudo_cinza.pdf".</summary>
    public static string SuffixOf(OutputFormat format) => format.Id switch
    {
        "pdf-pdfa" => "_pdfa",
        "pdf-gray" => "_cinza",
        _ => "",
    };
}
