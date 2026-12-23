namespace Multility.Core.Conversion;

// Namespace "Conversion" (e não "Convert", como a pasta): um namespace Multility.Core.Convert esconderia o System.Convert
// de todo o código em Multility.Core.* (Convert.ToBase64String, Convert.ToHexStringLower...).

/// <summary>
/// Saídas do Conversor para texto, dados e Markdown/HTML. Não entram em <see cref="Formats.All"/> (que é só imagem,
/// áudio e vídeo): têm <see cref="MediaKind.Unknown"/> e ids com prefixo da área.
/// </summary>
public static class TextTargets
{
    // Texto (.txt): troca a codificação. Os dois saem com fim de linha do Windows (CRLF).
    public static readonly OutputFormat TextUtf8 = new("txt-utf8", "UTF-8", ".txt", MediaKind.Unknown, []);
    public static readonly OutputFormat TextAnsi = new("txt-ansi", "ANSI (Windows-1252)", ".txt", MediaKind.Unknown, []);

    // Dados (.csv, .tsv, .json). Cada saída vale para todo arquivo do bloco: CSV → JSON e JSON → JSON formatado;
    // JSON → CSV e CSV → CSV para o Excel (";" e UTF-8 com BOM).
    public static readonly OutputFormat DataJson = new("data-json", "JSON", ".json", MediaKind.Unknown, []);
    public static readonly OutputFormat DataCsv = new("data-csv", "CSV (Excel)", ".csv", MediaKind.Unknown, []);

    // Markdown e HTML. PDF pelo WebView2 do Windows; HTML só para Markdown.
    public static readonly OutputFormat MarkupPdf = new("markup-pdf", "PDF", ".pdf", MediaKind.Unknown, []);
    public static readonly OutputFormat MarkupHtml = new("markup-html", "HTML", ".html", MediaKind.Unknown, []);

    public static readonly IReadOnlyList<OutputFormat> All = [TextUtf8, TextAnsi, DataJson, DataCsv, MarkupPdf, MarkupHtml];

    private static readonly Dictionary<string, SourceKind> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        // Só .txt: .csv, .md, .html, .srt... têm bloco próprio (um arquivo nunca aparece em dois blocos).
        [".txt"] = SourceKind.Text,
        [".csv"] = SourceKind.Data, [".tsv"] = SourceKind.Data, [".json"] = SourceKind.Data,
        [".md"] = SourceKind.Markup, [".markdown"] = SourceKind.Markup, [".html"] = SourceKind.Markup, [".htm"] = SourceKind.Markup,
    };

    /// <summary>Extensões reconhecidas por <see cref="Detect"/>, com ponto.</summary>
    public static IEnumerable<string> InputExtensions => Kinds.Keys;

    /// <summary>Tipo de um arquivo de texto, dados ou Markdown/HTML pela extensão; null se não for um desses.</summary>
    public static SourceKind? Detect(string path) =>
        Kinds.TryGetValue(Path.GetExtension(path), out var kind) ? kind : null;

    public static OutputFormat? ById(string id) => All.FirstOrDefault(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static bool IsMarkdown(string path) => Path.GetExtension(path).ToLowerInvariant() is ".md" or ".markdown";

    public static bool IsJson(string path) => Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase);

    /// <summary>Por que o PDF não pode ser gerado agora (sem WebView2), ou null se pode.</summary>
    public static string? PdfUnavailableReason =>
        AutoConvert.HtmlToPdf is { } engine ? engine.UnavailableReason : "Gerar PDF não está disponível nesta versão.";

    public static IReadOnlyList<TargetGroup> GroupsFor(SourceKind kind) => kind switch
    {
        SourceKind.Text => [new("Codificação", "Fim de linha do Windows; ANSI troca por ? o que não existir nele", [TextUtf8, TextAnsi])],
        SourceKind.Data => [new("Formato", "JSON sai indentado; CSV sai com ; e UTF-8, para abrir no Excel", [DataJson, DataCsv])],
        SourceKind.Markup =>
        [
            new("Documento", PdfUnavailableReason is { } reason ? "Indisponível: " + reason : "A4, pronto para imprimir", [MarkupPdf]),
            new("Página web", "Só para Markdown", [MarkupHtml]),
        ],
        _ => [],
    };

    /// <summary>
    /// Formato inicial: texto → UTF-8, ou ANSI se todos os arquivos já estiverem em UTF-8; dados → CSV se todos forem JSON,
    /// senão JSON; Markdown/HTML → PDF (HTML se o PDF estiver indisponível e houver Markdown).
    /// </summary>
    public static OutputFormat DefaultFor(SourceKind kind, IReadOnlyList<string> inputs) => kind switch
    {
        SourceKind.Text => inputs.Count > 0 && inputs.Take(20).All(p => Text.TextFiles.Sniff(p) is Text.TextEncodingKind.Utf8 or Text.TextEncodingKind.Utf8Bom)
            ? TextAnsi
            : TextUtf8,
        SourceKind.Data => inputs.Count > 0 && inputs.All(IsJson) ? DataCsv : DataJson,
        SourceKind.Markup => PdfUnavailableReason is not null && inputs.Any(IsMarkdown) ? MarkupHtml : MarkupPdf,
        _ => throw new ArgumentException("Tipo sem formatos de texto.", nameof(kind)),
    };
}
