using System;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MdBlock = Markdig.Syntax.Block;
using MdInline = Markdig.Syntax.Inlines.Inline;
using WpfBlock = System.Windows.Documents.Block;
using WpfInline = System.Windows.Documents.Inline;
using WpfTable = System.Windows.Documents.Table;
using WpfList = System.Windows.Documents.List;
using MdRow = Markdig.Extensions.Tables.TableRow;
using MdCell = Markdig.Extensions.Tables.TableCell;

namespace Multility.App;

/// <summary>Converte Markdown (Markdig) em FlowDocument para a prévia, sem navegador embutido.</summary>
public static class MarkdownRenderer
{
    public static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables().UseTaskLists().UseAutoLinks().UseEmphasisExtras().Build();

    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");

    public static FlowDocument Render(string markdown, Brush text, Brush muted, Brush accent, Brush codeBack, Brush rule) =>
        Render(Markdown.Parse(markdown ?? "", Pipeline), null, text, muted, accent, codeBack, rule);

    /// <summary>Monta a prévia de um documento já analisado (a análise pode rodar fora da thread da tela).</summary>
    /// <param name="footnote">Aviso no fim da prévia (ex.: documento grande mostrado só em parte).</param>
    public static FlowDocument Render(MarkdownDocument md, string? footnote, Brush text, Brush muted, Brush accent, Brush codeBack, Brush rule)
    {
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 14,
            Foreground = text,
            PagePadding = new Thickness(20, 14, 20, 20),
            TextAlignment = TextAlignment.Left,
        };
        var ctx = new Ctx(text, muted, accent, codeBack, rule);
        foreach (var block in md) if (ctx.Block(block) is { } b) doc.Blocks.Add(b);
        if (footnote is not null)
            doc.Blocks.Add(new Paragraph(new Run(footnote)) { Foreground = muted, FontStyle = FontStyles.Italic, Margin = new Thickness(0, 16, 0, 0) });
        return doc;
    }

    private sealed class Ctx(Brush text, Brush muted, Brush accent, Brush codeBack, Brush rule)
    {
        public WpfBlock? Block(MdBlock block)
        {
            switch (block)
            {
                case HeadingBlock h:
                {
                    var p = new Paragraph
                    {
                        FontSize = h.Level switch { 1 => 26, 2 => 21, 3 => 17.5, 4 => 15.5, _ => 14 },
                        FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(0, h.Level <= 2 ? 18 : 14, 0, 6),
                    };
                    AddInlines(p.Inlines, h.Inline);
                    if (h.Level <= 2)
                    {
                        return new Section(p) { BorderBrush = rule, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 4), Margin = new Thickness(0, 0, 0, 8) };
                    }
                    return p;
                }
                case ParagraphBlock pb:
                {
                    var p = new Paragraph { Margin = new Thickness(0, 0, 0, 10), LineHeight = 21 };
                    AddInlines(p.Inlines, pb.Inline);
                    return p;
                }
                case QuoteBlock q:
                {
                    var s = new Section
                    {
                        BorderBrush = accent, BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 2, 0, 2),
                        Margin = new Thickness(0, 0, 0, 10), Foreground = muted,
                    };
                    foreach (var child in q) if (Block(child) is { } b) s.Blocks.Add(b);
                    return s;
                }
                case ListBlock l:
                {
                    var list = new WpfList
                    {
                        MarkerStyle = l.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                        Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(22, 0, 0, 0),
                    };
                    if (l.IsOrdered && int.TryParse(l.OrderedStart, out var start)) list.StartIndex = start;
                    foreach (var item in l.OfType<ListItemBlock>())
                    {
                        var li = new ListItem();
                        foreach (var child in item)
                        {
                            if (Block(child) is not { } b) continue;
                            if (b is Paragraph para) para.Margin = new Thickness(0, 0, 0, 3);
                            li.Blocks.Add(b);
                        }
                        list.ListItems.Add(li);
                    }
                    if (l.All(i => i is ListItemBlock { Count: > 0 } lib && lib[0] is ParagraphBlock { Inline.FirstChild: TaskList }))
                        list.MarkerStyle = TextMarkerStyle.None;
                    return list;
                }
                case FencedCodeBlock or CodeBlock:
                {
                    var code = (LeafBlock)block;
                    var p = new Paragraph(new Run(string.Join("\n", code.Lines.Lines.Take(code.Lines.Count).Select(l => l.ToString()))))
                    {
                        FontFamily = Mono, FontSize = 12.5, Background = codeBack, Padding = new Thickness(12, 10, 12, 10),
                        Margin = new Thickness(0, 0, 0, 10),
                    };
                    return p;
                }
                case ThematicBreakBlock:
                    return new Paragraph { BorderBrush = rule, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 8, 0, 8), FontSize = 2 };
                case Markdig.Extensions.Tables.Table t:
                    return Table(t);
                case HtmlBlock html:
                    return new Paragraph(new Run(html.Lines.ToString())) { Foreground = muted, FontFamily = Mono, FontSize = 12 };
                case ContainerBlock c:
                {
                    var s = new Section();
                    foreach (var child in c) if (Block(child) is { } b) s.Blocks.Add(b);
                    return s;
                }
                default:
                    return null;
            }
        }

        private WpfTable Table(Markdig.Extensions.Tables.Table t)
        {
            var table = new WpfTable { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 12), BorderBrush = rule, BorderThickness = new Thickness(1) };
            var columns = t.OfType<MdRow>().Select(r => r.Count).DefaultIfEmpty(0).Max();
            for (var i = 0; i < columns; i++) table.Columns.Add(new TableColumn());
            var group = new TableRowGroup();
            foreach (var row in t.OfType<MdRow>())
            {
                var tr = new System.Windows.Documents.TableRow();
                if (row.IsHeader) { tr.FontWeight = FontWeights.SemiBold; tr.Background = codeBack; }
                var index = 0;
                foreach (var cell in row.OfType<MdCell>())
                {
                    var tc = new System.Windows.Documents.TableCell
                    {
                        BorderBrush = rule, BorderThickness = new Thickness(0, 0, 1, 1), Padding = new Thickness(8, 4, 8, 4),
                    };
                    var align = index < t.ColumnDefinitions.Count ? t.ColumnDefinitions[index].Alignment : null;
                    foreach (var child in cell)
                    {
                        if (Block(child) is not { } b) continue;
                        if (b is Paragraph para)
                        {
                            para.Margin = new Thickness(0);
                            para.TextAlignment = align switch
                            {
                                TableColumnAlign.Center => TextAlignment.Center,
                                TableColumnAlign.Right => TextAlignment.Right,
                                _ => TextAlignment.Left,
                            };
                        }
                        tc.Blocks.Add(b);
                    }
                    tr.Cells.Add(tc);
                    index++;
                }
                group.Rows.Add(tr);
            }
            table.RowGroups.Add(group);
            return table;
        }

        private void AddInlines(InlineCollection target, ContainerInline? container)
        {
            if (container is null) return;
            foreach (var inline in container)
                if (Inline(inline) is { } i) target.Add(i);
        }

        private WpfInline? Inline(MdInline inline)
        {
            switch (inline)
            {
                case LiteralInline lit:
                    return new Run(lit.Content.ToString());
                case EmphasisInline em:
                {
                    var span = new Span();
                    AddInlines(span.Inlines, em);
                    if (em.DelimiterChar == '~') span.TextDecorations = TextDecorations.Strikethrough;
                    else if (em.DelimiterChar == '=') span.Background = codeBack;
                    else if (em.DelimiterCount >= 2) span.FontWeight = FontWeights.SemiBold;
                    else span.FontStyle = FontStyles.Italic;
                    return span;
                }
                case CodeInline code:
                    return new Run(code.Content) { FontFamily = Mono, FontSize = 12.5, Background = codeBack };
                case LinkInline { IsImage: true } img:
                {
                    var span = new Span { Foreground = muted };
                    span.Inlines.Add(new Run("🖼 "));
                    AddInlines(span.Inlines, img);
                    if (span.Inlines.Count == 1) span.Inlines.Add(new Run(img.Url ?? "imagem"));
                    return span;
                }
                case LinkInline link:
                {
                    var h = new Hyperlink { Foreground = accent, ToolTip = link.Url };
                    AddInlines(h.Inlines, link);
                    if (Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) && (uri.Scheme is "http" or "https" or "mailto"))
                    {
                        h.NavigateUri = uri;
                        h.RequestNavigate += (_, e) =>
                        {
                            e.Handled = true;
                            try
                            {
                                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
                            }
                            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                            {
                                // Sem navegador ou programa de e-mail associado: não derruba o app.
                            }
                        };
                    }
                    return h;
                }
                case AutolinkInline auto:
                    return new Run(auto.Url) { Foreground = accent };
                case LineBreakInline br:
                    return br.IsHard ? new LineBreak() : new Run(" ");
                case TaskList task:
                    return new Run(task.Checked ? "☑ " : "☐ ") { Foreground = task.Checked ? accent : muted };
                case HtmlInline html:
                    return new Run(html.Tag) { Foreground = muted };
                case HtmlEntityInline entity:
                    return new Run(entity.Transcoded.ToString());
                case ContainerInline c:
                {
                    var span = new Span();
                    AddInlines(span.Inlines, c);
                    return span;
                }
                default:
                    return null;
            }
        }
    }

    /// <summary>HTML completo e autônomo (para abrir no navegador ou enviar).</summary>
    public static string ToHtml(string markdown, string title) =>
        $$"""
        <!DOCTYPE html>
        <html lang="pt-BR">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{{System.Net.WebUtility.HtmlEncode(title)}}</title>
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
        {{Markdown.ToHtml(markdown ?? "", Pipeline)}}
        </body>
        </html>
        """;
}
