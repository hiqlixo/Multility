using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Multility.Core.Text;

namespace Multility.Core.Conversion;

/// <summary>
/// CSV/TSV ↔ JSON e JSON formatado, só com System.Text.Json.
/// <list type="bullet">
/// <item>CSV → JSON: lista de objetos com o cabeçalho como chaves, na ordem das colunas. Separador detectado (";", "," ou tab;
/// .tsv é sempre tab). Aspas, aspas dobradas, quebras de linha dentro de aspas e BOM respeitados. <b>Todo valor fica como
/// texto</b>: no Brasil "1.234" e "1,5" são ambíguos e CPF, CEP, telefone e prontuário perdem zeros à esquerda se virarem
/// número; quem lê o JSON decide o tipo de cada coluna.</item>
/// <item>JSON → CSV: lista de objetos (ou um objeto com uma lista dentro, ou um objeto só). Objetos aninhados viram colunas
/// "a.b"; listas dentro de um item viram JSON em texto na célula. Números com casas decimais saem com vírgula ("1,5"),
/// como o Excel em português espera; null vira célula vazia. Sai com ";" e UTF-8 com BOM, fim de linha CRLF.</item>
/// </list>
/// </summary>
public static class DataConverter
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly UTF8Encoding Utf8Bom = new(encoderShouldEmitUTF8Identifier: true);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonWriterOptions Pretty = new()
    {
        Indented = true,
        IndentSize = 2,
        NewLine = "\r\n",
        // Acentos ficam legíveis ("João", não "Jo\u00e3o"); o JSON é gravado em arquivo, não embutido em HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonWriterOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly JsonDocumentOptions Lenient = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public static async Task<TextConversionResult> ConvertAsync(string input, OutputFormat format, ConversionOptions options,
        IProgress<double>? progress, CancellationToken ct)
    {
        progress?.Report(0.05);
        var isJson = TextTargets.IsJson(input);
        var text = TextFiles.Read(input);
        ct.ThrowIfCancellationRequested();

        string? note = null;
        byte[] bytes;
        string suffix;
        if (format.Id == TextTargets.DataJson.Id)
        {
            bytes = await Task.Run(() => Utf8NoBom.GetBytes(isJson ? FormatJson(text) : CsvToJson(text, SeparatorFor(input), ct)), ct)
                .ConfigureAwait(false);
            suffix = isJson ? "_formatado" : "";
            if (isJson && TextOutput.SameAsInput(input, bytes)) return TextConversionResult.Nothing("Já está formatado; nada foi criado.");
        }
        else if (format.Id == TextTargets.DataCsv.Id)
        {
            string csv;
            if (isJson)
            {
                (csv, note) = await Task.Run(() => JsonToCsv(text, ct), ct).ConfigureAwait(false);
            }
            else
            {
                csv = await Task.Run(() => CsvToExcel(text, SeparatorFor(input), ct), ct).ConfigureAwait(false);
            }
            bytes = Utf8Bom.GetPreamble().Concat(Utf8Bom.GetBytes(csv)).ToArray();
            suffix = Path.GetExtension(input).Equals(".csv", StringComparison.OrdinalIgnoreCase) ? "_excel" : "";
            if (!isJson && TextOutput.SameAsInput(input, bytes))
                return TextConversionResult.Nothing("Já está no formato do Excel (; e UTF-8); nada foi criado.");
        }
        else
        {
            throw new ConversionException($"{format.Label} não se aplica a arquivos de dados.");
        }

        progress?.Report(0.8);
        var output = TextOutput.Reserve(input, suffix, format.Extension, options.OutputDirectory);
        await TextOutput.WriteAsync(output, bytes, ct).ConfigureAwait(false);
        progress?.Report(1);
        return new TextConversionResult([output], note);
    }

    private static char? SeparatorFor(string path) =>
        Path.GetExtension(path).Equals(".tsv", StringComparison.OrdinalIgnoreCase) ? '\t' : null;

    // ---------------------------------------------------------------- CSV

    private static readonly char[] Candidates = [';', '\t', ','];

    /// <summary>
    /// Separador provável: o que dá mais de uma coluna no cabeçalho e o mesmo número de colunas nas primeiras linhas.
    /// Empate: ";" (Excel em português), depois tab, depois ",". Sem nenhum, ";" (uma coluna só).
    /// </summary>
    public static char DetectSeparator(string text)
    {
        var best = ';';
        var bestScore = (Consistency: -1.0, Columns: 0);
        foreach (var sep in Candidates)
        {
            var rows = Parse(text, sep, maxRows: 20, CancellationToken.None, throwOnOpenQuote: false);
            if (rows.Count == 0 || rows[0].Count < 2) continue;
            var columns = rows[0].Count;
            var consistency = rows.Count(r => r.Count == columns) / (double)rows.Count;
            if (consistency > bestScore.Consistency || (consistency == bestScore.Consistency && columns > bestScore.Columns))
            {
                best = sep;
                bestScore = (consistency, columns);
            }
        }
        return best;
    }

    /// <summary>
    /// Lê CSV (RFC 4180, tolerante): campos entre aspas podem ter separador, quebra de linha e aspas dobradas ("").
    /// Linhas vazias são ignoradas; quebras de linha dentro de aspas viram "\n".
    /// </summary>
    public static List<List<string>> Parse(string text, char separator, int maxRows = int.MaxValue, CancellationToken ct = default,
        bool throwOnOpenQuote = true)
    {
        text = text.TrimStart('\uFEFF');
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var quoted = false;
        var line = 1;
        var quoteLine = 0;

        void EndField()
        {
            row.Add(field.ToString());
            field.Clear();
            quoted = false;
        }

        void EndRow()
        {
            // Linha em branco (um campo vazio, sem aspas): não é registro.
            if (!(row.Count == 1 && row[0].Length == 0)) rows.Add(row);
            row = [];
        }

        for (var i = 0; i < text.Length && rows.Count < maxRows; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else if (c == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                    field.Append('\n');
                    line++;
                }
                else
                {
                    if (c == '\n') line++;
                    field.Append(c);
                }
                continue;
            }

            if (c == '"' && field.Length == 0 && !quoted)
            {
                inQuotes = quoted = true;
                quoteLine = line;
            }
            else if (c == separator)
            {
                EndField();
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                EndField();
                EndRow();
                line++;
                if ((rows.Count & 1023) == 0) ct.ThrowIfCancellationRequested();
            }
            else
            {
                // Aspas no meio de um campo sem aspas ("12" polegadas) ou texto depois de fechar as aspas: fica como está.
                field.Append(c);
            }
        }

        if (rows.Count >= maxRows) return rows;
        if (inQuotes && throwOnOpenQuote)
        {
            throw new ConversionException($"CSV inválido: aspas abertas na linha {quoteLine} e nunca fechadas.");
        }
        if (field.Length > 0 || row.Count > 0 || quoted)
        {
            EndField();
            EndRow();
        }
        return rows;
    }

    /// <summary>Nomes das colunas: vazios viram "coluna N"; repetidos ganham "_2", "_3"...</summary>
    internal static List<string> ColumnNames(IReadOnlyList<string> header, int count)
    {
        var names = new List<string>(count);
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            var name = i < header.Count ? header[i].Trim() : "";
            if (name.Length == 0) name = $"coluna {i + 1}";
            var unique = name;
            for (var n = 2; !used.Add(unique); n++) unique = $"{name}_{n}";
            names.Add(unique);
        }
        return names;
    }

    public static string CsvToJson(string text, char? separator = null, CancellationToken ct = default)
    {
        var sep = separator ?? DetectSeparator(text);
        var rows = Parse(text, sep, ct: ct);
        if (rows.Count == 0) throw new ConversionException("O arquivo está vazio.");

        var width = rows.Max(r => r.Count);
        var names = ColumnNames(rows[0], width);
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, Pretty))
        {
            w.WriteStartArray();
            for (var r = 1; r < rows.Count; r++)
            {
                if ((r & 1023) == 0) ct.ThrowIfCancellationRequested();
                var row = rows[r];
                w.WriteStartObject();
                // Colunas além do cabeçalho só entram se tiverem algo (evita "coluna 5": "" em todas as linhas).
                for (var c = 0; c < width; c++)
                {
                    var value = c < row.Count ? row[c] : "";
                    if (c >= rows[0].Count && value.Length == 0) continue;
                    w.WriteString(names[c], value);
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        return Encoding.UTF8.GetString(stream.ToArray()) + "\r\n";
    }

    /// <summary>Regrava um CSV/TSV com ";" e CRLF (o chamador grava em UTF-8 com BOM).</summary>
    public static string CsvToExcel(string text, char? separator = null, CancellationToken ct = default)
    {
        var sep = separator ?? DetectSeparator(text);
        var rows = Parse(text, sep, ct: ct);
        if (rows.Count == 0) throw new ConversionException("O arquivo está vazio.");
        return WriteCsv(rows);
    }

    /// <summary>CSV com ";" e CRLF; campos com ";", aspas ou quebra de linha vão entre aspas.</summary>
    public static string WriteCsv(IEnumerable<IReadOnlyList<string>> rows, char separator = ';')
    {
        var sb = new StringBuilder();
        foreach (var row in rows)
        {
            for (var i = 0; i < row.Count; i++)
            {
                if (i > 0) sb.Append(separator);
                var value = row[i];
                if (value.IndexOfAny([separator, '"', '\n', '\r']) >= 0)
                {
                    sb.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
                }
                else
                {
                    sb.Append(value);
                }
            }
            sb.Append("\r\n");
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------- JSON

    /// <summary>Analisa o JSON; erro de sintaxe vira mensagem com linha e coluna (contadas a partir de 1, em caracteres).</summary>
    public static JsonDocument ParseJson(string json)
    {
        json = json.TrimStart('\uFEFF');
        try
        {
            return JsonDocument.Parse(json, Lenient);
        }
        catch (JsonException ex)
        {
            if (ex.LineNumber is not { } line) throw new ConversionException("JSON inválido.", ex);
            var column = CharColumn(json, (int)line, ex.BytePositionInLine ?? 0);
            throw new ConversionException($"JSON inválido na linha {line + 1}, coluna {column + 1}.", ex);
        }
    }

    /// <summary>O System.Text.Json informa a posição em bytes UTF-8; para o usuário, a coluna é em caracteres.</summary>
    private static long CharColumn(string json, int zeroBasedLine, long bytePosition)
    {
        var lines = json.Split('\n');
        if (zeroBasedLine >= lines.Length) return bytePosition;
        var bytes = Encoding.UTF8.GetBytes(lines[zeroBasedLine]);
        var take = (int)Math.Min(bytePosition, bytes.Length);
        return Encoding.UTF8.GetCharCount(bytes, 0, take);
    }

    /// <summary>JSON indentado (2 espaços), na ordem original, com acentos legíveis.</summary>
    public static string FormatJson(string json)
    {
        using var doc = ParseJson(json);
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, Pretty)) doc.RootElement.WriteTo(w);
        return Encoding.UTF8.GetString(stream.ToArray()) + "\r\n";
    }

    /// <summary>JSON → CSV com ";". Devolve também um aviso (ex.: qual lista do objeto foi usada).</summary>
    public static (string Csv, string? Note) JsonToCsv(string json, CancellationToken ct = default)
    {
        using var doc = ParseJson(json);
        var root = doc.RootElement;
        string? note = null;
        IEnumerable<JsonElement> items;
        switch (root.ValueKind)
        {
            case JsonValueKind.Array:
                items = root.EnumerateArray();
                break;
            case JsonValueKind.Object:
                var lists = root.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Array).ToList();
                // Prefere a lista de objetos ({"pacientes": [{...}, {...}]}); senão, a primeira lista; sem lista, uma linha só.
                var chosen = lists.FirstOrDefault(p => p.Value.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Object));
                if (chosen.Value.ValueKind != JsonValueKind.Array && lists.Count > 0) chosen = lists[0];
                if (chosen.Value.ValueKind == JsonValueKind.Array)
                {
                    items = chosen.Value.EnumerateArray();
                    if (root.EnumerateObject().Count() > 1) note = $"Usada a lista \"{chosen.Name}\" do JSON.";
                }
                else
                {
                    items = [root];
                }
                break;
            default:
                throw new ConversionException("Para virar planilha, o JSON precisa ser uma lista de objetos (ou um objeto com uma lista).");
        }

        var columns = new List<string>();
        var known = new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = new List<Dictionary<string, string>>();
        foreach (var item in items)
        {
            if ((rows.Count & 1023) == 0) ct.ThrowIfCancellationRequested();
            var cells = new Dictionary<string, string>(StringComparer.Ordinal);
            switch (item.ValueKind)
            {
                case JsonValueKind.Object:
                    Flatten(item, "", cells);
                    break;
                case JsonValueKind.Array:
                    var i = 0;
                    foreach (var value in item.EnumerateArray()) cells[$"coluna {++i}"] = Cell(value);
                    break;
                default:
                    cells["valor"] = Cell(item);
                    break;
            }
            foreach (var key in cells.Keys)
            {
                if (known.TryAdd(key, columns.Count)) columns.Add(key);
            }
            rows.Add(cells);
        }
        if (columns.Count == 0) throw new ConversionException("O JSON não tem nenhum dado para a planilha.");

        var table = new List<IReadOnlyList<string>>(rows.Count + 1) { columns };
        table.AddRange(rows.Select(r => columns.Select(c => r.GetValueOrDefault(c, "")).ToList()));
        return (WriteCsv(table), note);
    }

    private static void Flatten(JsonElement obj, string prefix, Dictionary<string, string> cells)
    {
        foreach (var p in obj.EnumerateObject())
        {
            var key = prefix + p.Name;
            if (p.Value.ValueKind == JsonValueKind.Object && p.Value.EnumerateObject().Any()) Flatten(p.Value, key + ".", cells);
            else cells[key] = Cell(p.Value);
        }
    }

    private static string Cell(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Number => Number(value.GetRawText()),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        _ => CompactJson(value), // lista (ou objeto vazio) dentro do item: JSON em texto na célula
    };

    /// <summary>Inteiros como vieram (sem perder dígitos); com casas decimais, vírgula decimal para o Excel em português.</summary>
    internal static string Number(string raw)
    {
        if (raw.IndexOfAny(['.', 'e', 'E']) < 0) return raw;
        return decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
            ? d.ToString(PtBr)
            : raw;
    }

    private static string CompactJson(JsonElement value)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, Compact)) value.WriteTo(w);
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
