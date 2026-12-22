using System.Text;
using Multility.Core;
using Multility.Core.Conversion;

namespace Multility.Core.Tests;

/// <summary>
/// Conversor: Markdown/HTML → PDF e Markdown → HTML. O PDF de verdade sai do WebView2 (só no Windows, validado no CI);
/// aqui o motor é falso e o que se testa é o HTML entregue a ele, a base dos links e o tratamento dos arquivos.
/// Todos os testes que mexem em <see cref="AutoConvert.HtmlToPdf"/> (estático) ficam nesta classe, que roda em sequência.
/// </summary>
[Collection(nameof(MarkupConversionTests))]
public sealed class MarkupConversionTests : IDisposable
{
    private const string Sample = """
        # Relatório de alta

        Paciente com **pneumonia** à direita, evolução favorável.

        - Amoxicilina
        - Retorno em 7 dias

        | Exame | Resultado |
        |-------|-----------|
        | PCR   | 12 mg/L   |

        ```
        dose = peso * 50
        ```

        ![raio-x](imagens/rx.png)
        """;

    private readonly string _dir = Directory.CreateTempSubdirectory("mlt-markup-").FullName;
    private readonly IHtmlToPdf? _previous = AutoConvert.HtmlToPdf;

    public void Dispose()
    {
        AutoConvert.HtmlToPdf = _previous;
        Directory.Delete(_dir, recursive: true);
    }

    private sealed class FakePdf : IHtmlToPdf
    {
        public string? UnavailableReason { get; init; }
        public Exception? Fail { get; init; }
        public string? Html { get; private set; }
        public string? BaseDir { get; private set; }
        public string? Output { get; private set; }

        public Task ConvertAsync(string html, string baseDir, string outputPdf, CancellationToken ct)
        {
            Html = html;
            BaseDir = baseDir;
            Output = outputPdf;
            ct.ThrowIfCancellationRequested();
            File.WriteAllText(outputPdf, "%PDF-1.7 falso");
            if (Fail is not null) throw Fail;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void Print_html_has_clean_css_base_and_the_converted_markdown()
    {
        var html = MarkupHtml.ToPrintHtml(Sample, "Alta <João>");
        Assert.Contains("<base href=\"https://multility-base.example/\">", html);
        Assert.Contains("<meta charset=\"utf-8\">", html);
        Assert.Contains("<title>Alta &lt;Jo&#227;o&gt;</title>", html); // WebUtility.HtmlEncode usa entidade para acentos
        Assert.Contains("font-family: \"Segoe UI\"", html);
        Assert.Contains("font-size: 11pt", html);
        Assert.Contains("th, td { border: 1px solid", html);
        Assert.Contains("pre, table, blockquote, img, tr { break-inside: avoid", html);
        Assert.Contains("<h1>Relatório de alta</h1>", html);
        Assert.Contains("<strong>pneumonia</strong> à direita", html);
        Assert.Contains("<li>Amoxicilina</li>", html);
        Assert.Contains("<td>PCR</td>", html);
        Assert.Contains("<pre><code>dose = peso * 50", html);
        Assert.Contains("<img src=\"imagens/rx.png\" alt=\"raio-x\"", html); // relativa: resolvida pela <base>
    }

    [Theory]
    [InlineData("<html><head><title>x</title></head><body>oi</body></html>",
                "<html><head><base href=\"https://multility-base.example/\"><title>x</title></head><body>oi</body></html>")]
    [InlineData("<HTML lang=\"pt\"><HEAD class=\"a\"></HEAD></HTML>",
                "<HTML lang=\"pt\"><HEAD class=\"a\"><base href=\"https://multility-base.example/\"></HEAD></HTML>")]
    [InlineData("<html><body>sem head</body></html>",
                "<html><head><base href=\"https://multility-base.example/\"></head><body>sem head</body></html>")]
    [InlineData("<p>fragmento</p>", "<base href=\"https://multility-base.example/\"><p>fragmento</p>")]
    [InlineData("<head><base href=\"https://exemplo.com/\"></head>", "<head><base href=\"https://exemplo.com/\"></head>")]
    [InlineData("<header>cabeçalho</header>", "<base href=\"https://multility-base.example/\"><header>cabeçalho</header>")]
    public void User_html_gets_a_base_for_relative_links(string html, string expected) =>
        Assert.Equal(expected, MarkupHtml.WithBase(html));

    [Fact]
    public async Task Markdown_to_pdf_goes_through_the_engine_beside_the_original()
    {
        var engine = new FakePdf();
        AutoConvert.HtmlToPdf = engine;
        var md = Write("alta.md", Sample);

        var pdf = Assert.Single(await AutoConvert.ConvertAsync(md, TextTargets.MarkupPdf, new ConversionOptions()));
        Assert.Equal(Path.Combine(_dir, "alta.pdf"), pdf);
        Assert.StartsWith("%PDF", File.ReadAllText(pdf));
        Assert.Equal(_dir, engine.BaseDir); // a pasta do .md é a base das imagens
        Assert.Contains("<h1", engine.Html);
        Assert.Contains(MarkupHtml.PrintCss.Trim().Split('\n')[0].Trim(), engine.Html);
        Assert.NotEqual(Path.GetDirectoryName(engine.Output), _dir); // o motor grava num temporário, não ao lado
        Assert.False(File.Exists(engine.Output));

        var again = Assert.Single(await AutoConvert.ConvertAsync(md, TextTargets.MarkupPdf, new ConversionOptions()));
        Assert.Equal("alta (1).pdf", Path.GetFileName(again));
    }

    [Fact]
    public async Task Html_to_pdf_keeps_the_user_page_and_adds_the_base()
    {
        var engine = new FakePdf();
        AutoConvert.HtmlToPdf = engine;
        var html = Write("pagina.html", "<html><head><style>p{color:red}</style></head><body><p>Olá</p><img src=\"logo.png\"></body></html>");
        var pdf = Assert.Single(await AutoConvert.ConvertAsync(html, TextTargets.MarkupPdf, new ConversionOptions()));
        Assert.Equal("pagina.pdf", Path.GetFileName(pdf));
        Assert.Equal("<html><head><base href=\"https://multility-base.example/\"><style>p{color:red}</style></head><body><p>Olá</p><img src=\"logo.png\"></body></html>",
            engine.Html);
    }

    [Fact]
    public async Task Engine_failure_or_cancel_leaves_no_files()
    {
        var md = Write("nota.md", "# Oi");
        var failing = new FakePdf { Fail = new ConversionException("O WebView2 não respondeu.") };
        AutoConvert.HtmlToPdf = failing;
        var ex = await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(md, TextTargets.MarkupPdf, new ConversionOptions()));
        Assert.Equal("O WebView2 não respondeu.", ex.Message);
        Assert.Equal([md], Directory.GetFiles(_dir));
        Assert.False(File.Exists(failing.Output)); // o PDF temporário do motor também foi apagado

        AutoConvert.HtmlToPdf = new FakePdf();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            AutoConvert.ConvertAsync(md, TextTargets.MarkupPdf, new ConversionOptions(), null, cts.Token));
        Assert.Equal([md], Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task Pdf_is_unavailable_without_webview2_with_a_message()
    {
        AutoConvert.HtmlToPdf = new FakePdf { UnavailableReason = "falta o WebView2 Runtime da Microsoft." };
        var md = Write("nota.md", "# Oi");

        var groups = AutoConvert.GroupsFor(SourceKind.Markup);
        Assert.Equal("Indisponível: falta o WebView2 Runtime da Microsoft.", groups[0].Hint);
        // Sem PDF, o padrão para Markdown passa a ser HTML (HTML puro continua sugerindo PDF, que avisa).
        Assert.Equal("markup-html", AutoConvert.DefaultFor(SourceKind.Markup, [md]).Id);
        Assert.Equal("markup-pdf", AutoConvert.DefaultFor(SourceKind.Markup, ["a.html"]).Id);

        var ex = await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(md, TextTargets.MarkupPdf, new ConversionOptions()));
        Assert.Contains("WebView2", ex.Message);
        Assert.Equal([md], Directory.GetFiles(_dir));

        AutoConvert.HtmlToPdf = null; // sem motor registrado (ex.: testes, outro sistema)
        Assert.StartsWith("Indisponível", AutoConvert.GroupsFor(SourceKind.Markup)[0].Hint);

        AutoConvert.HtmlToPdf = new FakePdf();
        Assert.Equal("A4, pronto para imprimir", AutoConvert.GroupsFor(SourceKind.Markup)[0].Hint);
        Assert.Equal("markup-pdf", AutoConvert.DefaultFor(SourceKind.Markup, [md]).Id);
    }

    [Fact]
    public async Task Markdown_to_html_writes_a_page_and_html_to_html_does_nothing()
    {
        var md = Write("nota.md", "# Título\n\nTexto com **acento**: ação.");
        var page = Assert.Single(await AutoConvert.ConvertAsync(md, TextTargets.MarkupHtml, new ConversionOptions()));
        Assert.Equal("nota.html", Path.GetFileName(page));
        var html = File.ReadAllText(page);
        Assert.Contains("<title>nota</title>", html);
        Assert.Contains("<strong>acento</strong>: ação.", html);
        Assert.DoesNotContain("\r\r", html);
        Assert.Contains("\r\n", html);
        Assert.Contains("max-width: 46rem", html); // mesmo estilo do "Exportar HTML" do editor

        string? note = null;
        Assert.Empty(await AutoConvert.ConvertAsync(page, TextTargets.MarkupHtml, new ConversionOptions { Note = n => note = n }));
        Assert.Equal("Já é HTML; nada foi criado.", note);
    }

    [Fact]
    public async Task Ansi_markdown_is_read_with_accents()
    {
        var engine = new FakePdf();
        AutoConvert.HtmlToPdf = engine;
        var md = Path.Combine(_dir, "antigo.md");
        File.WriteAllBytes(md, CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes("# Prescrição\n\nCâmara"));
        await AutoConvert.ConvertAsync(md, TextTargets.MarkupPdf, new ConversionOptions());
        Assert.Contains("Prescrição</h1>", engine.Html);
        Assert.Contains("Câmara", engine.Html);
    }

    private string Write(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }
}
