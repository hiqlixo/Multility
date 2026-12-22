using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Multility.Core.Text;

public enum CaseMode { Upper, Lower, Title, Sentence, Invert }

public enum SortOrder { None, Ascending, Descending, Reverse, Shuffle }

public sealed record CleanOptions
{
    /// <summary>Junta as linhas quebradas no meio da frase (texto copiado de PDF).</summary>
    public bool JoinBrokenLines { get; init; } = true;
    /// <summary>Desfaz a hifenização no fim da linha ("conti-\nnuação" → "continuação").</summary>
    public bool FixHyphenation { get; init; } = true;
    public bool CollapseSpaces { get; init; } = true;
    public bool TrimLines { get; init; } = true;
    /// <summary>Mantém no máximo uma linha em branco entre parágrafos.</summary>
    public bool CollapseBlankLines { get; init; } = true;
    public bool RemoveBlankLines { get; init; }
    /// <summary>Aspas e travessões tipográficos viram simples; remove caracteres invisíveis.</summary>
    public bool NormalizeQuotes { get; init; }
}

public sealed record SortOptions
{
    public SortOrder Order { get; init; } = SortOrder.Ascending;
    public bool RemoveDuplicates { get; init; } = true;
    public bool RemoveEmpty { get; init; } = true;
    public bool IgnoreCase { get; init; } = true;
    public bool Trim { get; init; } = true;
    /// <summary>"item 2" antes de "item 10".</summary>
    public bool Natural { get; init; } = true;
}

public static class TextOps
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    // Preposições, artigos e conjunções que ficam minúsculos no meio de um título/nome.
    private static readonly HashSet<string> Particles = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "à", "ao", "aos", "as", "às", "com", "da", "das", "de", "do", "dos", "e", "em", "na", "nas", "no", "nos",
        "o", "os", "ou", "para", "pela", "pelas", "pelo", "pelos", "por", "sem", "sob", "sobre", "um", "uma",
    };

    public static string Normalize(string? text) => (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>Volta para o fim de linha do Windows, para colar em outros programas.</summary>
    public static string ToWindows(string text) => text.Replace("\n", "\r\n");

    public static string Clean(string? input, CleanOptions o)
    {
        var text = Normalize(input);
        if (o.NormalizeQuotes)
        {
            text = text.Replace('“', '"').Replace('”', '"').Replace('„', '"').Replace('‘', '\'').Replace('’', '\'')
                .Replace('–', '-').Replace('—', '-').Replace("…", "...");
            text = Regex.Replace(text, "[\u200B-\u200D\uFEFF\u00AD]", "");
        }
        text = text.Replace('\t', ' ').Replace('\u00A0', ' ');
        if (o.TrimLines) text = string.Join("\n", text.Split('\n').Select(l => l.Trim()));
        if (o.FixHyphenation) text = Regex.Replace(text, @"(\p{Ll})-\n(\p{Ll})", "$1$2");
        if (o.JoinBrokenLines)
        {
            // Junta uma linha à seguinte quando ela não termina a frase e a seguinte não começa um item/título.
            text = Regex.Replace(text, @"(?<=[^\n.!?:;…""'»)\]])\n(?=[^\n\s•\-*–\d])", " ");
            text = Regex.Replace(text, @"(?<=[,;])\n(?=\p{Ll})", " ");
        }
        if (o.CollapseSpaces) text = Regex.Replace(text, @" {2,}", " ");
        if (o.RemoveBlankLines) text = Regex.Replace(text, @"\n\s*\n+", "\n");
        else if (o.CollapseBlankLines) text = Regex.Replace(text, @"\n\s*\n(\s*\n)+", "\n\n");
        return text.Trim('\n', ' ');
    }

    public static string ChangeCase(string? input, CaseMode mode)
    {
        var text = Normalize(input);
        return mode switch
        {
            CaseMode.Upper => text.ToUpper(PtBr),
            CaseMode.Lower => text.ToLower(PtBr),
            CaseMode.Title => TitleCase(text),
            CaseMode.Sentence => SentenceCase(text),
            CaseMode.Invert => new string(text.Select(c => char.IsUpper(c) ? char.ToLower(c, PtBr) : char.ToUpper(c, PtBr)).ToArray()),
            _ => text,
        };
    }

    /// <summary>"JOÃO DA SILVA" → "João da Silva". Mantém siglas curtas já em maiúsculas no meio de texto misto.</summary>
    private static string TitleCase(string text)
    {
        var allUpper = !text.Any(char.IsLower);
        var sb = new StringBuilder(text.Length);
        foreach (var line in text.Split('\n'))
        {
            if (sb.Length > 0) sb.Append('\n');
            var first = true;
            sb.Append(Regex.Replace(line, @"[\p{L}\p{N}]+(?:['’][\p{L}]+)?", m =>
            {
                var w = m.Value;
                var isFirst = first;
                first = false;
                if (!allUpper && w.Length <= 4 && w.All(c => !char.IsLetter(c) || char.IsUpper(c)) && w.Any(char.IsLetter))
                    return w; // sigla (SUS, UTI, CPF)
                var lower = w.ToLower(PtBr);
                if (!isFirst && Particles.Contains(lower)) return lower;
                return char.ToUpper(lower[0], PtBr) + lower[1..];
            }));
        }
        return sb.ToString();
    }

    private static string SentenceCase(string text)
    {
        var lower = text.ToLower(PtBr).ToCharArray();
        var start = true;
        for (var i = 0; i < lower.Length; i++)
        {
            var c = lower[i];
            if (start && char.IsLetter(c)) { lower[i] = char.ToUpper(c, PtBr); start = false; }
            else if (c is '.' or '!' or '?' or '…' or '\n') start = true;
            else if (char.IsLetterOrDigit(c)) start = false;
        }
        return new string(lower);
    }

    public static (string Text, int Before, int After) SortLines(string? input, SortOptions o, Random? random = null)
    {
        var lines = Normalize(input).Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        var before = lines.Count;
        if (o.Trim) lines = lines.Select(l => l.Trim()).ToList();
        if (o.RemoveEmpty) lines = lines.Where(l => l.Trim().Length > 0).ToList();
        if (o.RemoveDuplicates)
        {
            var seen = new HashSet<string>(o.IgnoreCase ? StringComparer.Create(PtBr, true) : StringComparer.Ordinal);
            lines = lines.Where(l => seen.Add(l)).ToList();
        }

        IComparer<string> cmp = o.Natural ? new NaturalComparer(o.IgnoreCase) : StringComparer.Create(PtBr, o.IgnoreCase);
        lines = o.Order switch
        {
            SortOrder.Ascending => lines.OrderBy(l => l, cmp).ToList(),
            SortOrder.Descending => lines.OrderByDescending(l => l, cmp).ToList(),
            SortOrder.Reverse => Enumerable.Reverse(lines).ToList(),
            SortOrder.Shuffle => lines.OrderBy(_ => (random ?? Random.Shared).Next()).ToList(),
            _ => lines,
        };
        return (string.Join("\n", lines), before, lines.Count);
    }

    /// <summary>Compara trechos de números pelo valor e o resto pela ordem do português.</summary>
    public sealed class NaturalComparer(bool ignoreCase) : IComparer<string>
    {
        private static readonly Regex Chunks = new(@"\d+|\D+", RegexOptions.Compiled);
        private readonly CompareInfo _ci = PtBr.CompareInfo;

        public int Compare(string? x, string? y)
        {
            var a = Chunks.Matches(x ?? "");
            var b = Chunks.Matches(y ?? "");
            for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
            {
                var sa = a[i].Value;
                var sb = b[i].Value;
                int r;
                if (char.IsDigit(sa[0]) && char.IsDigit(sb[0]))
                {
                    var ta = sa.TrimStart('0');
                    var tb = sb.TrimStart('0');
                    r = ta.Length != tb.Length ? ta.Length.CompareTo(tb.Length) : string.CompareOrdinal(ta, tb);
                }
                else
                {
                    r = _ci.Compare(sa, sb, ignoreCase ? CompareOptions.IgnoreCase : CompareOptions.None);
                }
                if (r != 0) return r;
            }
            return a.Count.CompareTo(b.Count);
        }
    }
}
