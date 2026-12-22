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

/// <summary>
/// Diferença por linhas; linhas trocadas uma a uma ganham o detalhe por palavra. Trechos pequenos usam LCS exato; textos grandes
/// são divididos pelas linhas que aparecem uma única vez nos dois lados (como o "patience diff" do git), para não travar
/// nem gastar memória com textos de vários megabytes.
/// </summary>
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

        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        int Id(string line) => ids.TryGetValue(line, out var id) ? id : ids[line] = ids.Count;
        var ops = Diff(a.Select(l => Id(Key(l))).ToArray(), b.Select(l => Id(Key(l))).ToArray());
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
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        int Id(string token) => ids.TryGetValue(token, out var id) ? id : ids[token] = ids.Count;
        var ops = Diff(a.Select(Id).ToArray(), b.Select(Id).ToArray());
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

    /// <summary>Acima disso (linhas × linhas), o trecho é dividido por âncoras em vez de ir direto para a tabela do LCS.</summary>
    internal const long MaxLcsCells = 4_000_000;

    /// <summary>Sequência de operações (igual, remover, adicionar) que leva de a para b.</summary>
    internal static List<DiffKind> Diff(int[] a, int[] b)
    {
        var ops = new List<DiffKind>(a.Length + b.Length);
        Diff(a, 0, a.Length, b, 0, b.Length, ops, 0);
        return ops;
    }

    private static void Diff(int[] a, int aLo, int aHi, int[] b, int bLo, int bHi, List<DiffKind> ops, int depth)
    {
        // Corta início e fim iguais.
        var prefix = 0;
        while (aLo + prefix < aHi && bLo + prefix < bHi && a[aLo + prefix] == b[bLo + prefix]) prefix++;
        aLo += prefix;
        bLo += prefix;
        var suffix = 0;
        while (aHi - suffix > aLo && bHi - suffix > bLo && a[aHi - suffix - 1] == b[bHi - suffix - 1]) suffix++;
        aHi -= suffix;
        bHi -= suffix;

        AddMany(ops, DiffKind.Equal, prefix);
        int n = aHi - aLo, m = bHi - bLo;
        if (n == 0 || m == 0)
        {
            AddMany(ops, DiffKind.Removed, n);
            AddMany(ops, DiffKind.Added, m);
        }
        else if ((long)n * m <= MaxLcsCells)
        {
            Lcs(a, aLo, aHi, b, bLo, bHi, ops);
        }
        else if (depth < 64 && UniqueAnchors(a, aLo, aHi, b, bLo, bHi) is { Count: > 0 } anchors)
        {
            int pa = aLo, pb = bLo;
            foreach (var (ia, ib) in anchors)
            {
                Diff(a, pa, ia, b, pb, ib, ops, depth + 1);
                ops.Add(DiffKind.Equal);
                pa = ia + 1;
                pb = ib + 1;
            }
            Diff(a, pa, aHi, b, pb, bHi, ops, depth + 1);
        }
        else
        {
            // Trecho enorme sem nenhuma linha em comum que sirva de âncora: mostra como trocado.
            AddMany(ops, DiffKind.Removed, n);
            AddMany(ops, DiffKind.Added, m);
        }
        AddMany(ops, DiffKind.Equal, suffix);
    }

    private static void AddMany(List<DiffKind> ops, DiffKind kind, int count)
    {
        for (var i = 0; i < count; i++) ops.Add(kind);
    }

    /// <summary>LCS exato por programação dinâmica (só para trechos pequenos).</summary>
    private static void Lcs(int[] a, int aLo, int aHi, int[] b, int bLo, int bHi, List<DiffKind> ops)
    {
        int n = aHi - aLo, m = bHi - bLo, w = m + 1;
        var dp = new int[(n + 1) * w];
        for (var i = n - 1; i >= 0; i--)
            for (var j = m - 1; j >= 0; j--)
                dp[i * w + j] = a[aLo + i] == b[bLo + j] ? dp[(i + 1) * w + j + 1] + 1 : Math.Max(dp[(i + 1) * w + j], dp[i * w + j + 1]);
        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (a[aLo + x] == b[bLo + y]) { ops.Add(DiffKind.Equal); x++; y++; }
            else if (dp[(x + 1) * w + y] >= dp[x * w + y + 1]) { ops.Add(DiffKind.Removed); x++; }
            else { ops.Add(DiffKind.Added); y++; }
        }
        AddMany(ops, DiffKind.Removed, n - x);
        AddMany(ops, DiffKind.Added, m - y);
    }

    /// <summary>
    /// Linhas que aparecem exatamente uma vez em cada lado, na maior sequência em que a ordem se mantém (patience diff).
    /// </summary>
    private static List<(int A, int B)> UniqueAnchors(int[] a, int aLo, int aHi, int[] b, int bLo, int bHi)
    {
        var seen = new Dictionary<int, (int CountA, int PosA, int CountB, int PosB)>();
        for (var i = aLo; i < aHi; i++)
            seen[a[i]] = seen.TryGetValue(a[i], out var e) ? e with { CountA = e.CountA + 1 } : (1, i, 0, -1);
        for (var j = bLo; j < bHi; j++)
            if (seen.TryGetValue(b[j], out var e)) seen[b[j]] = e with { CountB = e.CountB + 1, PosB = j };

        var pairs = seen.Values.Where(e => e.CountA == 1 && e.CountB == 1).Select(e => (A: e.PosA, B: e.PosB)).OrderBy(p => p.A).ToList();
        if (pairs.Count == 0) return [];

        // Maior subsequência crescente em B (paciência, O(k log k)).
        var tails = new List<int>();          // índice em pairs do fim de cada pilha
        var previous = new int[pairs.Count];
        for (var k = 0; k < pairs.Count; k++)
        {
            int lo = 0, hi = tails.Count;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (pairs[tails[mid]].B < pairs[k].B) lo = mid + 1; else hi = mid;
            }
            previous[k] = lo > 0 ? tails[lo - 1] : -1;
            if (lo == tails.Count) tails.Add(k); else tails[lo] = k;
        }
        var result = new List<(int A, int B)>(tails.Count);
        for (var k = tails[^1]; k >= 0; k = previous[k]) result.Add(pairs[k]);
        result.Reverse();
        return result;
    }
}
