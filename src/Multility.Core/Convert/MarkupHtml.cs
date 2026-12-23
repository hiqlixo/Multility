using System.Net;
using System.Text.RegularExpressions;
using Markdig;

namespace Multility.Core.Conversion;

/// <summary>
/// Markdown → HTML (Markdig): a página do editor ("Exportar HTML") e a versão para impressão que vira PDF no Conversor.
/// </summary>
public static partial class MarkupHtml
{
    /// <summary>Tabelas, listas de tarefas, links automáticos e ~~riscado~~ (o mesmo da prévia do editor).</summary>
    public static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables().UseTaskLists().UseAutoLinks().UseEmphasisExtras().Build();

    /// <summary>
    /// Nome de host virtual em que o motor de PDF serve a pasta do arquivo original: imagens e links relativos do Markdown
    /// ("![](raio-x.png)") são resolvidos contra <c>https://{BaseHost}/</c>. Domínio ".example" (reservado, nunca vai à rede).
    /// </summary>
    public const string BaseHost = "multility-base.example";

    public static string BaseHref => $"https://{BaseHost}/";

    public static string BodyOf(string markdown) => Markdown.ToHtml(markdown ?? "", Pipeline);

    /// <summary>Página para abrir no navegador (exportada pelo editor e pelo Conversor, "Markdown → HTML").</summary>
    public static string ToHtml(string markdown, string title) =>
        $$"""
        <!DOCTYPE html>
        <html lang="pt-BR">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{{WebUtility.HtmlEncode(title)}}</title>
        <style>
        body { font-family: "Segoe UI", system-ui, sans-serif; max-width: 46rem; margin: 2rem auto; padding: 0 1rem; line-height: 1.55; color: #1f2328; }
        h1, h2 { border-bottom: 1px solid #d0d7de; padding-bottom: .3em; }
        code, pre { font-family: "Cascadia Mono", Consolas, monospace; background: #f3f4f6; border-radius: 6px; }
        code { padding: .1em .35em; } pre { padding: .8em 1em; overflow-x: auto; } pre code { padding: 0; }
        blockquote { margin: 0; padding-left: 1em; border-left: 3px solid #f08a4b; color: #57606a; }
        table { border-collapse: collapse; } th, td { border: 1px solid #d0d7de; padding: .3em .7em; } th { background: #f6f8fa; }
        a { color: #c2410c; }
        </style>
        </head>
        <body>
        {{BodyOf(markdown)}}
        </body>
        </html>
        """;

    /// <summary>CSS de impressão: Segoe UI 11 pt, tabelas com borda, código em fundo cinza, sem cortar tabela/código entre páginas.</summary>
    public const string PrintCss = """
        html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        body { font-family: "Segoe UI", system-ui, sans-serif; font-size: 11pt; line-height: 1.45; color: #1a1a1a; margin: 0; }
        h1 { font-size: 20pt; margin: 0 0 10pt; padding-bottom: 4pt; border-bottom: 1px solid #bbb; }
        h2 { font-size: 15pt; margin: 16pt 0 6pt; padding-bottom: 2pt; border-bottom: 1px solid #ddd; }
        h3 { font-size: 12.5pt; margin: 14pt 0 4pt; }
        h4, h5, h6 { font-size: 11pt; margin: 12pt 0 4pt; }
        h1, h2, h3, h4, h5, h6 { break-after: avoid; page-break-after: avoid; }
        p, ul, ol, blockquote { margin: 0 0 8pt; }
        li { margin: 2pt 0; }
        ul.contains-task-list { list-style: none; padding-left: 1.2em; }
        a { color: #1a5fb4; text-decoration: none; }
        code, pre { font-family: "Cascadia Mono", Consolas, "Courier New", monospace; font-size: 9.5pt; background: #f2f2f2; }
        code { padding: 0 3pt; border-radius: 3px; }
        pre { padding: 6pt 8pt; border: 1px solid #ddd; border-radius: 4px; white-space: pre-wrap; overflow-wrap: anywhere; }
        pre code { padding: 0; background: none; }
        pre, table, blockquote, img, tr { break-inside: avoid; page-break-inside: avoid; }
        table { border-collapse: collapse; margin: 0 0 10pt; }
        th, td { border: 1px solid #999; padding: 3pt 7pt; vertical-align: top; }
        th { background: #ececec; font-weight: 600; }
        blockquote { padding-left: 9pt; border-left: 3px solid #f08a4b; color: #555; }
        img { max-width: 100%; }
        hr { border: none; border-top: 1px solid #ccc; margin: 12pt 0; }
        """;

    /// <summary>Página que vira PDF: CSS de impressão e base nos arquivos da pasta do Markdown.</summary>
    public static string ToPrintHtml(string markdown, string title) =>
        $"""
        <!DOCTYPE html>
        <html lang="pt-BR">
        <head>
        <meta charset="utf-8">
        <base href="{BaseHref}">
        <title>{WebUtility.HtmlEncode(title)}</title>
        <style>
        {PrintCss}
        </style>
        </head>
        <body>
        {BodyOf(markdown)}
        </body>
        </html>
        """;

    /// <summary>Aviso do item quando o documento cita imagens, estilos ou scripts da internet, que ficam de fora do PDF.</summary>
    public const string RemoteNote = "O documento cita imagens ou estilos da internet, que ficaram de fora: o Multility não acessa a rede.";

    /// <summary>O HTML carrega algo de fora (links comuns, que só abrem ao clicar, não contam)?</summary>
    public static bool HasRemoteContent(string html) => RemoteContent().IsMatch(html);

    [GeneratedRegex("""
        <(?:(?:img|script|iframe|source|video|audio|embed|object|image|input)\b|link\b(?=[^>]*\bstylesheet\b))
        [^>]*?\s(?:src|href|xlink:href|data|poster|srcset)\s*=\s*["']?\s*(?:https?:)?//
        | @import\s+(?:url\()?\s*["']?\s*(?:https?:)?//
        | \burl\(\s*["']?\s*(?:https?:)?//
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex RemoteContent();

    [GeneratedRegex(@"<base[\s>]", RegexOptions.IgnoreCase)]
    private static partial Regex BaseTag();

    [GeneratedRegex(@"<head(\s[^>]*)?>", RegexOptions.IgnoreCase)]
    private static partial Regex HeadTag();

    [GeneratedRegex(@"<html(\s[^>]*)?>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlTag();

    /// <summary>
    /// HTML do usuário para virar PDF: acrescenta <c>&lt;base href&gt;</c> apontando para a pasta do arquivo
    /// (se ele já não tiver um), logo depois de &lt;head&gt; (ou de &lt;html&gt;, ou no começo).
    /// </summary>
    public static string WithBase(string html)
    {
        if (BaseTag().IsMatch(html)) return html;
        var tag = $"<base href=\"{BaseHref}\">";
        var head = HeadTag().Match(html);
        if (head.Success) return html.Insert(head.Index + head.Length, tag);
        var root = HtmlTag().Match(html);
        if (root.Success) return html.Insert(root.Index + root.Length, "<head>" + tag + "</head>");
        return tag + html;
    }
}
