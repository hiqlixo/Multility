using System.Text;
using System.Text.Json;
using Multility.Core;
using Multility.Core.Conversion;

namespace Multility.Core.Tests;

/// <summary>Conversor: texto (UTF-8 ↔ ANSI), dados (CSV ↔ JSON) — reconhecimento, formatos e conversão.</summary>
public sealed class TextConversionTests : IDisposable
{
    private static readonly Encoding Ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
    private readonly string _dir = Directory.CreateTempSubdirectory("mlt-textconv-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // ------------------------------------------------------------ reconhecimento e formatos

    [Theory]
    [InlineData("notas.txt", SourceKind.Text)]
    [InlineData("NOTAS.TXT", SourceKind.Text)]
    [InlineData("planilha.csv", SourceKind.Data)]
    [InlineData("export.tsv", SourceKind.Data)]
    [InlineData("C:\\x\\dados.JSON", SourceKind.Data)]
    [InlineData("leia-me.md", SourceKind.Markup)]
    [InlineData("nota.markdown", SourceKind.Markup)]
    [InlineData("pagina.html", SourceKind.Markup)]
    [InlineData("pagina.htm", SourceKind.Markup)]
    [InlineData("carta.rtf", SourceKind.Unsupported)]
    [InlineData("config.xml", SourceKind.Unsupported)]
    public void Detects_text_data_and_markup(string path, SourceKind expected) =>
        Assert.Equal(expected, AutoConvert.Detect(path));

    [Fact]
    public void Offers_the_formats_of_each_new_kind()
    {
        Assert.Equal(["txt-utf8", "txt-ansi"], Ids(SourceKind.Text));
        Assert.Equal(["data-json", "data-csv"], Ids(SourceKind.Data));
        Assert.Equal(["markup-pdf", "markup-html"], Ids(SourceKind.Markup));
        Assert.Equal(2, AutoConvert.GroupsFor(SourceKind.Markup).Count);
        // Não vazam para as saídas de imagem/áudio/vídeo.
        Assert.All(TextTargets.All, f => Assert.DoesNotContain(Formats.All, g => g.Id == f.Id));
        Assert.All(TextTargets.All, f => Assert.Equal(MediaKind.Unknown, f.Kind));
        Assert.False(AutoConvert.CanConvert(SourceKind.Text, TextTargets.DataJson));
        Assert.False(AutoConvert.CanConvert(SourceKind.Image, TextTargets.MarkupPdf));
    }

    [Fact]
    public void Mixed_queue_gets_one_block_per_new_kind()
    {
        var summary = AutoConvert.Summarize(["a.png", "b.txt", "c.csv", "d.json", "e.md", "f.html", "g.rtf", "h.pdf"]);
        Assert.Equal(
            [(SourceKind.Image, 1), (SourceKind.Pdf, 1), (SourceKind.Markup, 2), (SourceKind.Data, 2), (SourceKind.Text, 1)],
            summary.ToArray());
        Assert.Equal("Texto · 1 arquivo", AutoConvert.Title(SourceKind.Text, 1));
        Assert.Equal("Textos · 2 arquivos", AutoConvert.Title(SourceKind.Text, 2));
        Assert.Equal("CSV/JSON · 2 arquivos", AutoConvert.Title(SourceKind.Data, 2));
        Assert.Equal("Markdown/HTML · 1 arquivo", AutoConvert.Title(SourceKind.Markup, 1));
    }

    [Fact]
    public void Parses_diagnostic_choices_for_the_new_kinds()
    {
        var choices = AutoConvert.ParseChoices("data:data-json, markdown:markup-pdf, texto:txt-ansi, dados:png");
        Assert.Equal("data-json", choices[SourceKind.Data].Id);
        Assert.Equal("markup-pdf", choices[SourceKind.Markup].Id);
        Assert.Equal("txt-ansi", choices[SourceKind.Text].Id);
        Assert.Equal(3, choices.Count);
        Assert.Equal([SourceKind.Data], AutoConvert.ParseChoices("data-csv").Keys);
    }

    [Theory]
    [InlineData(new[] { "a.csv" }, "data-json")]
    [InlineData(new[] { "a.tsv", "b.json" }, "data-json")]
    [InlineData(new[] { "a.json", "b.JSON" }, "data-csv")]
    public void Default_for_data(string[] inputs, string expected) =>
        Assert.Equal(expected, AutoConvert.DefaultFor(SourceKind.Data, inputs).Id);

    [Fact]
    public void Default_for_text_follows_the_current_encoding()
    {
        var ansi = Write("velho.txt", Ansi.GetBytes("Prescrição: dipirona"));
        var utf8 = Write("novo.txt", Encoding.UTF8.GetBytes("Prescrição: dipirona"));
        var ascii = Write("simples.txt", Encoding.ASCII.GetBytes("dipirona"));
        Assert.Equal("txt-utf8", AutoConvert.DefaultFor(SourceKind.Text, [ansi]).Id);
        Assert.Equal("txt-utf8", AutoConvert.DefaultFor(SourceKind.Text, [ansi, utf8]).Id);
        Assert.Equal("txt-ansi", AutoConvert.DefaultFor(SourceKind.Text, [utf8]).Id); // já é UTF-8: o útil é o outro
        Assert.Equal("txt-utf8", AutoConvert.DefaultFor(SourceKind.Text, [ascii]).Id);
        Assert.Equal("txt-utf8", AutoConvert.DefaultFor(SourceKind.Text, [Path.Combine(_dir, "sumiu.txt")]).Id);
        Assert.Equal("txt-ansi", AutoConvert.DefaultFor(SourceKind.Text, [ansi], "txt-ansi").Id); // escolha lembrada vale
    }

    // ------------------------------------------------------------ CSV

    [Theory]
    [InlineData("nome;valor\nAna;1,5\nBia;2,75\n", ';')]
    [InlineData("name,price\nA,1.5\nB,2\n", ',')]
    [InlineData("a\tb\tc\n1\t2\t3\n", '\t')]
    [InlineData("nome;obs\nAna;\"tosse, febre\"\nBia;\"dor; cansaço\"\n", ';')]
    [InlineData("a;b,c\n1;2,3\n", ';')] // empate: ";" (Excel em português)
    [InlineData("so uma coluna\nvalor\n", ';')]
    public void Detects_the_separator(string csv, char expected) =>
        Assert.Equal(expected, DataConverter.DetectSeparator(csv));

    [Fact]
    public void Parses_quotes_doubled_quotes_line_breaks_bom_and_blank_lines()
    {
        var csv = "\uFEFFnome;obs;dose\r\n\"Silva; João\";\"disse \"\"ok\"\"\";\"1ª linha\r\n2ª linha\"\r\n\r\nMaria;12\" polegadas;\r\n";
        var rows = DataConverter.Parse(csv, ';');
        Assert.Equal(3, rows.Count);
        Assert.Equal(["nome", "obs", "dose"], rows[0]);
        Assert.Equal(["Silva; João", "disse \"ok\"", "1ª linha\n2ª linha"], rows[1]);
        Assert.Equal(["Maria", "12\" polegadas", ""], rows[2]);
    }

    [Fact]
    public void Unclosed_quote_is_a_clear_error_with_the_line()
    {
        var ex = Assert.Throws<ConversionException>(() => DataConverter.CsvToJson("a;b\n1;2\n3;\"sem fim\n4;5\n"));
        Assert.Contains("linha 3", ex.Message);
        Assert.Contains("aspas", ex.Message);
    }

    [Fact]
    public void Csv_to_json_keeps_header_order_accents_and_text_values()
    {
        var json = DataConverter.CsvToJson("Nome;CPF;Peso;;Nome\nJoão;01234567890;72,5;x;dup\nAna\n");
        Assert.Contains("\"João\"", json); // acentos legíveis, sem \u00e3
        using var doc = JsonDocument.Parse(json);
        var rows = doc.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal(["Nome", "CPF", "Peso", "coluna 4", "Nome_2"], rows[0].EnumerateObject().Select(p => p.Name));
        Assert.Equal("01234567890", rows[0].GetProperty("CPF").GetString()); // zero à esquerda preservado: tudo é texto
        Assert.Equal("72,5", rows[0].GetProperty("Peso").GetString());
        Assert.Equal(JsonValueKind.String, rows[0].GetProperty("Peso").ValueKind);
        Assert.Equal("", rows[1].GetProperty("CPF").GetString()); // linha curta: campos vazios
        Assert.Contains("\r\n  {", json); // indentado, fim de linha do Windows
    }

    [Fact]
    public void Extra_fields_beyond_the_header_get_generic_names_only_when_filled()
    {
        using var doc = JsonDocument.Parse(DataConverter.CsvToJson("a;b\n1;2;3\n4;5\n"));
        var rows = doc.RootElement.EnumerateArray().ToList();
        Assert.Equal("3", rows[0].GetProperty("coluna 3").GetString());
        Assert.False(rows[1].TryGetProperty("coluna 3", out _));
    }

    [Fact]
    public void Header_only_csv_becomes_an_empty_list_and_empty_file_is_an_error()
    {
        Assert.Equal("[]", DataConverter.CsvToJson("a;b\n").Trim());
        Assert.Throws<ConversionException>(() => DataConverter.CsvToJson("\r\n\r\n"));
    }

    [Fact]
    public async Task Converts_an_ansi_excel_csv_to_json_beside_the_original()
    {
        // O Excel em português grava "CSV (separado por vírgulas)" com ";" e em Windows-1252.
        var csv = Write("pacientes.csv", Ansi.GetBytes("Nome;Diagnóstico\r\nJoão;Pneumonia à direita\r\n"));
        var outputs = await AutoConvert.ConvertAsync(csv, TextTargets.DataJson, new ConversionOptions());
        var json = Assert.Single(outputs);
        Assert.Equal(Path.Combine(_dir, "pacientes.json"), json);
        var bytes = File.ReadAllBytes(json);
        Assert.NotEqual(0xEF, bytes[0]); // JSON sem BOM
        using var doc = JsonDocument.Parse(bytes);
        Assert.Equal("Pneumonia à direita", doc.RootElement[0].GetProperty("Diagnóstico").GetString());

        // De novo: não sobrescreve.
        var again = await AutoConvert.ConvertAsync(csv, TextTargets.DataJson, new ConversionOptions());
        Assert.Equal("pacientes (1).json", Path.GetFileName(Assert.Single(again)));
        Assert.DoesNotContain(Directory.GetFiles(_dir), f => f.EndsWith(".tmp", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Tsv_is_always_tab_separated()
    {
        var tsv = Write("export.tsv", Encoding.UTF8.GetBytes("a;x\tb\n1;y\t2\n"));
        var json = Assert.Single(await AutoConvert.ConvertAsync(tsv, TextTargets.DataJson, new ConversionOptions()));
        Assert.Equal("export.json", Path.GetFileName(json));
        using var doc = JsonDocument.Parse(File.ReadAllBytes(json));
        Assert.Equal("1;y", doc.RootElement[0].GetProperty("a;x").GetString());
    }

    [Fact]
    public async Task Comma_csv_becomes_excel_csv_with_semicolon_and_bom()
    {
        var csv = Write("us.csv", Encoding.UTF8.GetBytes("name,notes\nAna,\"a; b\"\nJoão,\"linha1\nlinha2\"\n"));
        var output = Assert.Single(await AutoConvert.ConvertAsync(csv, TextTargets.DataCsv, new ConversionOptions()));
        Assert.Equal("us_excel.csv", Path.GetFileName(output));
        var bytes = File.ReadAllBytes(output);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("name;notes\r\nAna;\"a; b\"\r\nJoão;\"linha1\nlinha2\"\r\n", Encoding.UTF8.GetString(bytes[3..]));

        // O resultado já está no formato do Excel: converter de novo não cria nada e avisa.
        string? note = null;
        var none = await AutoConvert.ConvertAsync(output, TextTargets.DataCsv, new ConversionOptions { Note = n => note = n });
        Assert.Empty(none);
        Assert.Contains("nada foi criado", note);
    }

    // ------------------------------------------------------------ JSON

    [Fact]
    public void Invalid_json_reports_line_and_column()
    {
        var ex = Assert.Throws<ConversionException>(() => DataConverter.JsonToCsv("[\n  {\"a\": 1},\n  {\"b\": }\n]"));
        Assert.Equal("JSON inválido na linha 3, coluna 9.", ex.Message);

        // A coluna conta caracteres, não bytes ("ã" ocupa 2 bytes em UTF-8).
        var accents = Assert.Throws<ConversionException>(() => DataConverter.FormatJson("{\"nome\": \"João\", x}"));
        Assert.Equal("JSON inválido na linha 1, coluna 18.", accents.Message);
    }

    [Fact]
    public void Json_to_csv_flattens_objects_and_keeps_lists_as_json_text()
    {
        const string json = """
            [
              {"nome": "João", "idade": 71, "peso": 72.5, "ativo": true, "endereco": {"cidade": "Belo Horizonte", "uf": "MG"},
               "alergias": ["dipirona", "látex"], "obs": "tosse; febre", "nulo": null, "cns": 123456789012345678},
              {"nome": "Ana \"Bia\"", "extra": "só aqui", "texto": "linha 1\nlinha 2"}
            ]
            """;
        var (csv, note) = DataConverter.JsonToCsv(json);
        Assert.Null(note);
        var lines = csv.Split("\r\n");
        Assert.Equal("nome;idade;peso;ativo;endereco.cidade;endereco.uf;alergias;obs;nulo;cns;extra;texto", lines[0]);
        Assert.Equal("João;71;72,5;true;Belo Horizonte;MG;\"[\"\"dipirona\"\",\"\"látex\"\"]\";\"tosse; febre\";;123456789012345678;;", lines[1]);
        Assert.StartsWith("\"Ana \"\"Bia\"\"\";;;;;;;;;;só aqui;\"linha 1\nlinha 2\"", lines[2]);
    }

    [Fact]
    public void Json_object_with_a_list_uses_the_list_and_says_so()
    {
        var (csv, note) = DataConverter.JsonToCsv("""{"total": 2, "pacientes": [{"nome": "A"}, {"nome": "B"}]}""");
        Assert.Equal("nome\r\nA\r\nB\r\n", csv);
        Assert.Contains("pacientes", note);

        // Objeto sem lista: uma linha só.
        Assert.Equal("a;b.c\r\n1;x\r\n", DataConverter.JsonToCsv("""{"a": 1, "b": {"c": "x"}}""").Csv);
        // Lista de valores simples e de listas.
        Assert.Equal("valor\r\n1\r\nx\r\n", DataConverter.JsonToCsv("""[1, "x"]""").Csv);
        Assert.Equal("coluna 1;coluna 2\r\n1;2\r\n", DataConverter.JsonToCsv("[[1, 2]]").Csv);
        Assert.Throws<ConversionException>(() => DataConverter.JsonToCsv("42"));
        Assert.Throws<ConversionException>(() => DataConverter.JsonToCsv("[]"));
    }

    [Theory]
    [InlineData("1.5", "1,5")]
    [InlineData("-0.25", "-0,25")]
    [InlineData("10", "10")]
    [InlineData("12345678901234567890", "12345678901234567890")] // inteiro grande: sem perder dígitos
    [InlineData("1e3", "1000")]
    [InlineData("1.50", "1,50")]
    public void Json_numbers_use_the_brazilian_decimal_comma(string raw, string expected) =>
        Assert.Equal(expected, DataConverter.Number(raw));

    [Fact]
    public async Task Formats_json_and_converts_json_to_excel_csv()
    {
        var input = Write("dados.json", Encoding.UTF8.GetBytes("\uFEFF[{\"nome\":\"José\",\"doses\":[1,2],\"z\":1,\"a\":2},]"));
        var pretty = Assert.Single(await AutoConvert.ConvertAsync(input, TextTargets.DataJson, new ConversionOptions()));
        Assert.Equal("dados_formatado.json", Path.GetFileName(pretty));
        var text = File.ReadAllText(pretty);
        Assert.Equal("[\r\n  {\r\n    \"nome\": \"José\",\r\n    \"doses\": [\r\n      1,\r\n      2\r\n    ],\r\n    \"z\": 1,\r\n    \"a\": 2\r\n  }\r\n]\r\n", text);

        // Já formatado: nada é criado.
        string? note = null;
        Assert.Empty(await AutoConvert.ConvertAsync(pretty, TextTargets.DataJson, new ConversionOptions { Note = n => note = n }));
        Assert.Contains("formatado", note);

        var csv = Assert.Single(await AutoConvert.ConvertAsync(input, TextTargets.DataCsv, new ConversionOptions()));
        Assert.Equal("dados.csv", Path.GetFileName(csv));
        Assert.Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("nome;doses;z;a\r\nJosé;[1,2];1;2\r\n")], File.ReadAllBytes(csv));
    }

    [Fact]
    public async Task Invalid_json_file_fails_without_leaving_files()
    {
        var input = Write("quebrado.json", Encoding.UTF8.GetBytes("{\"a\": [1, 2}"));
        var ex = await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(input, TextTargets.DataCsv, new ConversionOptions()));
        Assert.StartsWith("JSON inválido na linha 1", ex.Message);
        Assert.Equal([input], Directory.GetFiles(_dir));
    }

    // ------------------------------------------------------------ codificação

    [Fact]
    public async Task Utf8_to_ansi_and_back_keeps_accents()
    {
        const string text = "Prescrição: café, maçã, “aspas” – € 10\nÚltima linha";
        var input = Write("receita.txt", Encoding.UTF8.GetBytes(text));

        string? note = null;
        var ansi = Assert.Single(await AutoConvert.ConvertAsync(input, TextTargets.TextAnsi, new ConversionOptions { Note = n => note = n }));
        Assert.Null(note);
        Assert.Equal("receita_ansi.txt", Path.GetFileName(ansi));
        var bytes = File.ReadAllBytes(ansi);
        Assert.Contains((byte)0xE7, bytes); // ç
        Assert.Contains((byte)0x80, bytes); // €
        Assert.Contains((byte)0x96, bytes); // –
        Assert.Equal(text.Replace("\n", "\r\n"), Ansi.GetString(bytes));

        var back = Assert.Single(await AutoConvert.ConvertAsync(ansi, TextTargets.TextUtf8, new ConversionOptions()));
        Assert.Equal("receita_ansi_utf8.txt", Path.GetFileName(back));
        var utf8 = File.ReadAllBytes(back);
        Assert.Equal([0xEF, 0xBB, 0xBF], utf8[..3]);
        Assert.Equal(text.Replace("\n", "\r\n"), Encoding.UTF8.GetString(utf8[3..]));
    }

    [Fact]
    public async Task Characters_missing_in_1252_become_question_marks_and_are_counted()
    {
        var input = Write("sinais.txt", Encoding.UTF8.GetBytes("PA ≥ 140 😀 ā ok"));
        string? note = null;
        var output = Assert.Single(await AutoConvert.ConvertAsync(input, TextTargets.TextAnsi, new ConversionOptions { Note = n => note = n }));
        Assert.Equal("PA ? 140 ? ? ok", Ansi.GetString(File.ReadAllBytes(output))); // sem "best fit" (ā não vira a)
        Assert.Equal("3 caracteres não existem no Windows-1252 e viraram \"?\".", note);

        var (_, one) = TextEncodingConverter.ToAnsi("α");
        Assert.Equal(1, one);
        Assert.StartsWith("1 caractere", TextEncodingConverter.ReplacedNote(1));
    }

    [Fact]
    public async Task Same_encoding_creates_nothing_but_adding_bom_or_crlf_does()
    {
        var ready = Write("pronto.txt", [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("ação\r\nfim")]);
        string? note = null;
        Assert.Empty(await AutoConvert.ConvertAsync(ready, TextTargets.TextUtf8, new ConversionOptions { Note = n => note = n }));
        Assert.Contains("Já está em UTF-8", note);

        var noBom = Write("sembom.txt", Encoding.UTF8.GetBytes("ação\nfim"));
        var output = Assert.Single(await AutoConvert.ConvertAsync(noBom, TextTargets.TextUtf8, new ConversionOptions()));
        Assert.Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("ação\r\nfim")], File.ReadAllBytes(output));

        var ansi = Write("velho.txt", Ansi.GetBytes("ação\r\nfim"));
        Assert.Empty(await AutoConvert.ConvertAsync(ansi, TextTargets.TextAnsi, new ConversionOptions()));
    }

    [Fact]
    public void Reports_the_detected_encoding()
    {
        Assert.Equal(Text.TextEncodingKind.Windows1252, Text.TextFiles.ReadDetected(Write("a.txt", Ansi.GetBytes("ç"))).Encoding);
        Assert.Equal(Text.TextEncodingKind.Utf8, Text.TextFiles.ReadDetected(Write("b.txt", Encoding.UTF8.GetBytes("ç"))).Encoding);
        Assert.Equal(Text.TextEncodingKind.Utf8Bom, Text.TextFiles.ReadDetected(Write("c.txt", [0xEF, 0xBB, 0xBF, 0x41])).Encoding);
        Assert.Equal(Text.TextEncodingKind.Ascii, Text.TextFiles.ReadDetected(Write("d.txt", "abc"u8.ToArray())).Encoding);
        Assert.Equal("ç", Text.TextFiles.ReadDetected(Path.Combine(_dir, "a.txt")).Text);

        // Sniff lê só o começo: um "ç" cortado ao meio no limite não vira ANSI.
        var big = Write("grande.txt", Encoding.UTF8.GetBytes(new string('a', 9) + "ç" + new string('b', 100)));
        Assert.Equal(Text.TextEncodingKind.Ascii, Text.TextFiles.Sniff(big, maxBytes: 10));
        Assert.Equal(Text.TextEncodingKind.Utf8, Text.TextFiles.Sniff(big, maxBytes: 11));
        Assert.Equal(Text.TextEncodingKind.Windows1252, Text.TextFiles.Sniff(Path.Combine(_dir, "a.txt")));
        Assert.Null(Text.TextFiles.Sniff(Path.Combine(_dir, "nao-existe.txt")));
    }

    [Fact]
    public async Task Output_folder_is_respected()
    {
        var input = Write("n.txt", Ansi.GetBytes("é"));
        var outDir = Path.Combine(_dir, "saida");
        var output = Assert.Single(await AutoConvert.ConvertAsync(input, TextTargets.TextUtf8, new ConversionOptions { OutputDirectory = outDir }));
        Assert.Equal(Path.Combine(outDir, "n_utf8.txt"), output);
    }

    private static List<string> Ids(SourceKind kind) => AutoConvert.TargetsFor(kind).Select(f => f.Id).ToList();

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
