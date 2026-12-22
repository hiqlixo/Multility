using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Multility.Core.Text;

/// <summary>Contagens de um texto: palavras, caracteres, linhas, parágrafos, frases e tempos estimados.</summary>
public sealed record TextStats(
    int Words,
    int Characters,
    int CharactersNoSpaces,
    int Lines,
    int Paragraphs,
    int Sentences,
    TimeSpan ReadingTime,
    TimeSpan SpeakingTime)
{
    /// <summary>Leitura silenciosa em português: ~200 palavras/min. Fala: ~130 palavras/min.</summary>
    public const int ReadingWpm = 200;
    public const int SpeakingWpm = 130;

    private static readonly Regex WordRx = new(@"[\p{L}\p{N}]+(?:[-'’.,][\p{L}\p{N}]+)*", RegexOptions.Compiled);
    private static readonly Regex SentenceRx = new(@"[^.!?…]*[\p{L}\p{N}][^.!?…]*(?:[.!?…]+|$)", RegexOptions.Compiled);
    private static readonly Regex ParagraphRx = new(@"\n\s*\n", RegexOptions.Compiled);

    public static TextStats Of(string? text)
    {
        text = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
        var words = WordRx.Matches(text).Count;
        // Caracteres como o usuário vê (emoji e acentos combinados contam 1).
        var chars = new StringInfo(text.Replace("\n", "")).LengthInTextElements;
        var noSpaces = new StringInfo(string.Concat(text.Where(c => !char.IsWhiteSpace(c)))).LengthInTextElements;
        var trimmed = text.Trim();
        var lines = trimmed.Length == 0 ? 0 : trimmed.Split('\n').Length;
        var paragraphs = trimmed.Length == 0 ? 0 : ParagraphRx.Split(trimmed).Count(p => p.Trim().Length > 0);
        var sentences = SentenceRx.Matches(trimmed).Count(m => m.Value.Trim().Length > 0);
        return new TextStats(words, chars, noSpaces, lines, paragraphs, sentences,
            TimeSpan.FromMinutes(words / (double)ReadingWpm), TimeSpan.FromMinutes(words / (double)SpeakingWpm));
    }

    public static string FormatDuration(TimeSpan t)
    {
        if (t.TotalSeconds < 1) return "0 s";
        if (t.TotalMinutes < 1) return $"{Math.Ceiling(t.TotalSeconds):0} s";
        var min = (int)Math.Round(t.TotalMinutes);
        return min < 60 ? $"{min} min" : $"{min / 60} h {min % 60:00} min";
    }
}
