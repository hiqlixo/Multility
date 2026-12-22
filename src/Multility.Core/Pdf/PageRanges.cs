using System.Globalization;
using System.Text.RegularExpressions;

namespace Multility.Core.Pdf;

/// <summary>Intervalo de páginas, numeradas a partir de 1, com início e fim inclusivos.</summary>
public readonly record struct PageRange(int From, int To)
{
    public int Count => To - From + 1;

    public IEnumerable<int> Pages => Enumerable.Range(From, Count);

    public override string ToString() => From == To ? From.ToString(CultureInfo.InvariantCulture) : $"{From}-{To}";
}

public static class PageRanges
{
    /// <summary>
    /// Lê intervalos no formato usado no Brasil e no Acrobat: "1-3, 5; 8-" (8 até a última) ou "-2" (1 a 2).
    /// Aceita vírgula, ponto e vírgula, espaço ou "e" como separador, "a"/"até" no lugar do hífen ("2 a 4") e espaços
    /// em volta do hífen ("1 - 3").
    /// </summary>
    /// <exception cref="ConversionException">Texto inválido ou página fora do documento.</exception>
    public static IReadOnlyList<PageRange> Parse(string? text, int pageCount)
    {
        if (pageCount < 1) throw new ConversionException("O PDF não tem páginas.");
        var cleaned = (text ?? "").Trim().ToLowerInvariant().Replace('–', '-').Replace('—', '-');
        cleaned = Regex.Replace(cleaned, @"\s+(a|até|ate)\s+", "-");
        cleaned = Regex.Replace(cleaned, @"\s+e\s+", ",");
        // "1 - 3" é um intervalo, não "1", "todas" e "3".
        cleaned = Regex.Replace(cleaned, @"\s*-\s*", "-");
        var parts = cleaned.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) throw new ConversionException("Informe as páginas, por exemplo: 1-3, 5.");

        var result = new List<PageRange>();
        foreach (var part in parts)
        {
            var dash = part.IndexOf('-');
            int from, to;
            if (dash < 0)
            {
                from = to = Number(part, pageCount);
            }
            else
            {
                var left = part[..dash];
                var right = part[(dash + 1)..];
                from = left.Length == 0 ? 1 : Number(left, pageCount);
                to = right.Length == 0 ? pageCount : Number(right, pageCount);
            }

            if (from > to) throw new ConversionException($"Intervalo invertido: {part}. Use {to}-{from}.");
            result.Add(new PageRange(from, to));
        }
        return result;
    }

    /// <summary>Páginas únicas cobertas pelos intervalos, em ordem crescente.</summary>
    public static SortedSet<int> Flatten(IEnumerable<PageRange> ranges) => new(ranges.SelectMany(r => r.Pages));

    /// <summary>Divide o documento em blocos de <paramref name="size"/> páginas.</summary>
    public static IReadOnlyList<PageRange> Chunks(int pageCount, int size)
    {
        if (size < 1) throw new ConversionException("O número de páginas por arquivo deve ser pelo menos 1.");
        var list = new List<PageRange>();
        for (var start = 1; start <= pageCount; start += size)
        {
            list.Add(new PageRange(start, Math.Min(pageCount, start + size - 1)));
        }
        return list;
    }

    private static int Number(string text, int pageCount)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            throw new ConversionException($"\"{text}\" não é um número de página.");
        }
        if (n < 1 || n > pageCount)
        {
            throw new ConversionException(pageCount == 1
                ? $"Página {n} não existe: o PDF tem 1 página."
                : $"Página {n} não existe: o PDF tem {pageCount} páginas.");
        }
        return n;
    }
}
