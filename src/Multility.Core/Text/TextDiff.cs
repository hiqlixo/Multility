using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Multility.Core.Text;

public enum DiffKind { Equal, Removed, Added }

public sealed record DiffPiece(DiffKind Kind, string Text);

/// <summary>Uma linha do resultado, com os trechos que mudaram dentro dela.</summary>
public sealed record DiffLine(DiffKind Kind, int? OldNumber, int? NewNumber, IReadOnlyList<DiffPiece> Pieces)
{
    public string Text => string.Concat(Pieces.Select(p => p.Text));
}

public sealed record DiffResult(IReadOnlyList<DiffLine> Lines, int Added, int Removed)
{
    public bool Identical => Added == 0 && Removed == 0;
}

/// <summary>Diferença por linhas (LCS); linhas trocadas uma a uma ganham o detalhe por palavra.</summary>
public static class TextDiff
{
    private static readonly Regex Tokens = new(@"\s+|[\p{L}\p{N}_]+|[^\s\p{L}\p{N}_]", RegexOptions.Compiled);

    public static DiffResult Compare(string? oldText, string? newText, bool ignoreCase = false, bool ignoreWhitespace = false)
    {
        // A quebra de linha final não conta como uma linha vazia a mais.
        var a = TrimFinalNewline(TextOps.Normalize(oldText)).Split('\n');
        var b = TrimFinalNewline(TextOps.Normalize(newText)).Split('\n');
        string Key(string s)
        {
            if (ignoreWhitespace) s = Regex.Replace(s.Trim(), @"\s+", " ");
            return ignoreCase ? s.ToLowerInvariant() : s;
        }

        var ops = Lcs(a.Select(Key).ToArray(), b.Select(Key).ToArray());
        var lines = new List<DiffLine>();
        int added = 0, removed = 0, ia = 0, ib = 0;
        var pendingRemoved = new List<int>();
        var pendingAdded = new List<int>();

        void Flush()
        {
            // Pares removida/adicionada viram uma troca com detalhe por palavra.
            var pairs = Math.Min(pendingRemoved.Count, pendingAdded.Count);
            for (var k = 0; k < pendingRemoved.Count; k++)
            {
                var i = pendingRemoved[k];
                var pieces = k < pairs ? WordDiff(a[i], b[pendingAdded[k]], DiffKind.Removed) : [new DiffPiece(DiffKind.Removed, a[i])];
                lines.Add(new DiffLine(DiffKind.Removed, i + 1, null, pieces));
            }
            for (var k = 0; k < pendingAdded.Count; k++)
            {
                var j = pendingAdded[k];
                var pieces = k < pairs ? WordDiff(a[pendingRemoved[k]], b[j], DiffKind.Added) : [new DiffPiece(DiffKind.Added, b[j])];
                lines.Add(new DiffLine(DiffKind.Added, null, j + 1, pieces));
            }
            pendingRemoved.Clear();
            pendingAdded.Clear();
        }

        foreach (var op in ops)
        {
            switch (op)
            {
                case DiffKind.Equal:
                    Flush();
                    lines.Add(new DiffLine(DiffKind.Equal, ia + 1, ib + 1, [new DiffPiece(DiffKind.Equal, b[ib])]));
                    ia++; ib++;
                    break;
                case DiffKind.Removed:
                    pendingRemoved.Add(ia++); removed++;
                    break;
                default:
                    pendingAdded.Add(ib++); added++;
                    break;
            }
        }
        Flush();
        return new DiffResult(lines, added, removed);
    }

    private static string TrimFinalNewline(string s) => s.EndsWith('\n') ? s[..^1] : s;

    /// <summary>Trechos de uma linha: os iguais e os do lado pedido (removidos na antiga, adicionados na nova).</summary>
    private static IReadOnlyList<DiffPiece> WordDiff(string oldLine, string newLine, DiffKind side)
    {
        var a = Tokens.Matches(oldLine).Select(m => m.Value).ToArray();
        var b = Tokens.Matches(newLine).Select(m => m.Value).ToArray();
        var ops = Lcs(a, b);
        var pieces = new List<DiffPiece>();
        int ia = 0, ib = 0;
        foreach (var op in ops)
        {
            if (op == DiffKind.Equal) { Add(DiffKind.Equal, (side == DiffKind.Removed ? a[ia] : b[ib])); ia++; ib++; }
            else if (op == DiffKind.Removed) { if (side == DiffKind.Removed) Add(DiffKind.Removed, a[ia]); ia++; }
            else { if (side == DiffKind.Added) Add(DiffKind.Added, b[ib]); ib++; }
        }
        return pieces;

        void Add(DiffKind kind, string text)
        {
            if (pieces.Count > 0 && pieces[^1].Kind == kind) pieces[^1] = pieces[^1] with { Text = pieces[^1].Text + text };
            else pieces.Add(new DiffPiece(kind, text));
        }
    }

    /// <summary>Sequência de operações (igual, remover, adicionar) que leva de a para b.</summary>
    private static List<DiffKind> Lcs(string[] a, string[] b)
    {
        // Corta início e fim iguais para reduzir a tabela.
        int start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start]) start++;
        int endA = a.Length, endB = b.Length;
        while (endA > start && endB > start && a[endA - 1] == b[endB - 1]) { endA--; endB--; }

        int n = endA - start, m = endB - start;
        var ops = new List<DiffKind>(a.Length + b.Length);
        ops.AddRange(Enumerable.Repeat(DiffKind.Equal, start));
        if ((long)n * m > 25_000_000)
        {
            // Textos enormes e muito diferentes: sem LCS, mostra tudo como trocado.
            ops.AddRange(Enumerable.Repeat(DiffKind.Removed, n));
            ops.AddRange(Enumerable.Repeat(DiffKind.Added, m));
        }
        else
        {
            var dp = new int[n + 1, m + 1];
            for (var i = n - 1; i >= 0; i--)
                for (var j = m - 1; j >= 0; j--)
                    dp[i, j] = a[start + i] == b[start + j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            int x = 0, y = 0;
            while (x < n && y < m)
            {
                if (a[start + x] == b[start + y]) { ops.Add(DiffKind.Equal); x++; y++; }
                else if (dp[x + 1, y] >= dp[x, y + 1]) { ops.Add(DiffKind.Removed); x++; }
                else { ops.Add(DiffKind.Added); y++; }
            }
            while (x++ < n) ops.Add(DiffKind.Removed);
            while (y++ < m) ops.Add(DiffKind.Added);
        }
        ops.AddRange(Enumerable.Repeat(DiffKind.Equal, a.Length - endA));
        return ops;
    }
}
