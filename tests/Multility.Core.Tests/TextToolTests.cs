using System.IO;
using System.Linq;
using Multility.Core.Text;
using Xunit;

namespace Multility.Core.Tests;

public class TextToolTests
{
    [Fact]
    public void Stats_CountsWordsSentencesParagraphs()
    {
        var s = TextStats.Of("Paciente estável, sem queixas. Segue em observação!\n\nRetorno em 7 dias.");
        Assert.Equal(11, s.Words);
        Assert.Equal(3, s.Sentences);
        Assert.Equal(2, s.Paragraphs);
        Assert.Equal(3, s.Lines);
    }

    [Fact]
    public void Stats_EmptyText()
    {
        var s = TextStats.Of("   ");
        Assert.Equal(0, s.Words);
        Assert.Equal(0, s.Paragraphs);
        Assert.Equal("0 s", TextStats.FormatDuration(s.ReadingTime));
    }

    [Fact]
    public void Clean_JoinsPdfLinesAndHyphenation()
    {
        var pasted = "O paciente  refere dor\nabdominal há três dias, com conti-\nnuação dos sintomas.\n\n\n\nConduta:\n- Dipirona";
        var r = TextOps.Clean(pasted, new CleanOptions());
        Assert.Equal("O paciente refere dor abdominal há três dias, com continuação dos sintomas.\n\nConduta:\n- Dipirona", r);
    }

    [Theory]
    [InlineData(CaseMode.Title, "JOÃO DA SILVA DOS SANTOS", "João da Silva dos Santos")]
    [InlineData(CaseMode.Upper, "ação", "AÇÃO")]
    [InlineData(CaseMode.Sentence, "PRIMEIRA FRASE. SEGUNDA!", "Primeira frase. Segunda!")]
    [InlineData(CaseMode.Title, "internado na UTI do hospital", "Internado na UTI do Hospital")]
    public void ChangeCase(CaseMode mode, string input, string expected) =>
        Assert.Equal(expected, TextOps.ChangeCase(input, mode));

    [Fact]
    public void Sort_NaturalDedupAndEmpty()
    {
        var (text, before, after) = TextOps.SortLines("item 10\nItem 2\n\nitem 2\nÁgua\nabacaxi\n", new SortOptions());
        Assert.Equal("abacaxi\nÁgua\nItem 2\nitem 10", text);
        Assert.Equal(6, before);
        Assert.Equal(4, after);
    }

    [Fact]
    public void Diff_LinesAndWords()
    {
        var r = TextDiff.Compare("linha um\nlinha dois\nlinha três", "linha um\nlinha 2\nlinha três\nquatro");
        Assert.Equal(2, r.Added);
        Assert.Equal(1, r.Removed);
        var removed = Assert.Single(r.Lines, l => l.Kind == DiffKind.Removed);
        Assert.Contains(removed.Pieces, p => p.Kind == DiffKind.Removed && p.Text == "dois");
        Assert.Contains(removed.Pieces, p => p.Kind == DiffKind.Equal && p.Text.StartsWith("linha"));
        Assert.Equal(DiffKind.Added, r.Lines[^1].Kind);
        Assert.Equal("quatro", r.Lines[^1].Text);
    }

    [Fact]
    public void Stats_CountsEmojiAndCombiningAccentsAsOne()
    {
        var s = TextStats.Of("Ac\u0327a\u0303o 👍🏽\n“ok” …");
        Assert.Equal(12, s.Characters); // "Ação" (4) + espaço + emoji (1) + “ok” (4) + espaço + …
        Assert.Equal(10, s.CharactersNoSpaces);
        Assert.Equal(8, TextStats.Of("“ação” …").Characters);
    }

    [Fact]
    public void Diff_LargeTextsWithScatteredChanges()
    {
        // 60 mil linhas com uma troca a cada 100: o LCS puro precisaria de 3,6 bilhões de células.
        var oldLines = Enumerable.Range(0, 60_000).Select(i => $"linha {i} do laudo").ToArray();
        var newLines = oldLines.Select((l, i) => i % 100 == 50 ? l + " (revisada)" : l).ToList();
        newLines.Insert(30_000, "linha nova no meio");
        var r = TextDiff.Compare(string.Join("\n", oldLines), string.Join("\n", newLines));
        Assert.Equal(600, r.Removed);
        Assert.Equal(601, r.Added);
        Assert.Equal(60_000 - 600, r.Lines.Count(l => l.Kind == DiffKind.Equal));
        var changed = r.Lines.First(l => l.Kind == DiffKind.Added);
        Assert.Contains(changed.Pieces, p => p.Kind == DiffKind.Added && p.Text.Contains("revisada"));
    }

    [Fact]
    public void Diff_RepeatedLinesStillAlign()
    {
        // Linhas repetidas (em branco, "---") não servem de âncora, mas o trecho pequeno usa LCS exato.
        var r = TextDiff.Compare("a\n---\nb\n---\nc", "a\n---\nB\n---\nc");
        Assert.Equal(1, r.Added);
        Assert.Equal(1, r.Removed);
    }

    [Fact]
    public void Diff_Identical()
    {
        Assert.True(TextDiff.Compare("a\nb", "a\r\nb").Identical);
        Assert.True(TextDiff.Compare("A  b", "a b", ignoreCase: true, ignoreWhitespace: true).Identical);
    }
}

public class TextFilesTests
{
    [Fact]
    public void Read_Utf8BomAndLatin1()
    {
        var dir = Directory.CreateTempSubdirectory("mlt-txt").FullName;
        var utf = Path.Combine(dir, "a.txt");
        File.WriteAllText(utf, "Ação ✓", new System.Text.UTF8Encoding(true));
        Assert.Equal("Ação ✓", TextFiles.Read(utf));

        var latin = Path.Combine(dir, "b.txt");
        File.WriteAllBytes(latin, System.Text.Encoding.Latin1.GetBytes("pressão arterial"));
        Assert.Equal("pressão arterial", TextFiles.Read(latin));

        // ANSI do Windows (1252): aspas curvas, travessão e reticências ficam nos códigos 0x93, 0x94, 0x96 e 0x85.
        var ansi = Path.Combine(dir, "ansi.txt");
        File.WriteAllBytes(ansi, [0x93, (byte)'n', (byte)'\xE3', (byte)'o', 0x94, (byte)' ', 0x96, (byte)' ', 0x85]);
        Assert.Equal("“não” – …", TextFiles.Read(ansi));

        var bin = Path.Combine(dir, "c.bin");
        File.WriteAllBytes(bin, [1, 0, 2, 3]);
        Assert.Throws<ConversionException>(() => TextFiles.Read(bin));

        var outPath = Path.Combine(dir, "d.txt");
        TextFiles.Write(outPath, "a\nb");
        Assert.Equal("a\r\nb", File.ReadAllText(outPath));
    }
}
