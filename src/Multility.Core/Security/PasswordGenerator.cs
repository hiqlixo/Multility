using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Multility.Core.Security;

public sealed record PasswordOptions
{
    public int Length { get; init; } = 20;
    public bool Upper { get; init; } = true;
    public bool Lower { get; init; } = true;
    public bool Digits { get; init; } = true;
    public bool Symbols { get; init; } = true;
    /// <summary>Sem caracteres que se confundem (I l 1 O 0 o).</summary>
    public bool AvoidAmbiguous { get; init; } = true;
}

public sealed record PassphraseOptions
{
    public int Words { get; init; } = 6;
    public string Separator { get; init; } = "-";
    public bool Capitalize { get; init; } = true;
    public bool AddNumber { get; init; } = true;
}

/// <summary>Senhas e frases-senha com o gerador criptográfico do sistema.</summary>
public static class PasswordGenerator
{
    private const string UpperSet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string LowerSet = "abcdefghijklmnopqrstuvwxyz";
    private const string DigitSet = "0123456789";
    private const string SymbolSet = "!@#$%&*?-_=+.:;";
    private const string Ambiguous = "Il1O0o";

    private static readonly Lazy<string[]> WordList = new(LoadWords);

    public static IReadOnlyList<string> Words => WordList.Value;

    public static string Password(PasswordOptions o)
    {
        var sets = new List<string>();
        if (o.Upper) sets.Add(UpperSet);
        if (o.Lower) sets.Add(LowerSet);
        if (o.Digits) sets.Add(DigitSet);
        if (o.Symbols) sets.Add(SymbolSet);
        if (sets.Count == 0) sets.Add(LowerSet);
        if (o.AvoidAmbiguous) sets = sets.Select(s => new string(s.Where(c => !Ambiguous.Contains(c)).ToArray())).ToList();

        var length = Math.Clamp(o.Length, Math.Max(4, sets.Count), 128);
        var all = string.Concat(sets);
        var chars = new char[length];
        // Garante pelo menos um caractere de cada grupo escolhido, depois embaralha.
        for (var i = 0; i < sets.Count; i++) chars[i] = Pick(sets[i]);
        for (var i = sets.Count; i < length; i++) chars[i] = Pick(all);
        Shuffle(chars);
        return new string(chars);
    }

    public static string Passphrase(PassphraseOptions o)
    {
        var count = Math.Clamp(o.Words, 3, 12);
        var words = Enumerable.Range(0, count).Select(_ => WordList.Value[RandomNumberGenerator.GetInt32(WordList.Value.Length)]).ToList();
        if (o.Capitalize) words = words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]).ToList();
        if (o.AddNumber)
        {
            var i = RandomNumberGenerator.GetInt32(count);
            words[i] += RandomNumberGenerator.GetInt32(10, 100).ToString();
        }
        return string.Join(o.Separator, words);
    }

    /// <summary>Bits de entropia de uma senha gerada com essas opções (não da senha digitada).</summary>
    public static double Entropy(PasswordOptions o)
    {
        var pool = (o.Upper ? 26 : 0) + (o.Lower ? 26 : 0) + (o.Digits ? 10 : 0) + (o.Symbols ? SymbolSet.Length : 0);
        if (pool == 0) pool = 26;
        if (o.AvoidAmbiguous) pool -= (o.Upper ? 2 : 0) + (o.Lower ? 2 : 0) + (o.Digits ? 2 : 0);
        return Math.Clamp(o.Length, 4, 128) * Math.Log2(pool);
    }

    public static double Entropy(PassphraseOptions o)
    {
        var count = Math.Clamp(o.Words, 3, 12);
        var bits = count * Math.Log2(WordList.Value.Length);
        if (o.AddNumber) bits += Math.Log2(90) + Math.Log2(count);
        return bits;
    }

    /// <summary>Classificação pela entropia: fraca &lt; 50, razoável &lt; 70, forte &lt; 100, muito forte.</summary>
    public static string Strength(double bits) => bits switch
    {
        < 50 => "Fraca",
        < 70 => "Razoável",
        < 100 => "Forte",
        _ => "Muito forte",
    };

    /// <summary>Tempo estimado para adivinhar, a 10 bilhões de tentativas por segundo (ataque offline forte).</summary>
    public static string CrackTime(double bits)
    {
        var seconds = Math.Pow(2, bits - 1) / 1e10;
        if (seconds < 1) return "instantâneo";
        if (seconds < 3600) return $"{Math.Ceiling(seconds / 60):0} min";
        if (seconds < 86400 * 2) return $"{Math.Ceiling(seconds / 3600):0} horas";
        var years = seconds / (365.25 * 86400);
        if (years < 2) return $"{Math.Ceiling(seconds / 86400):0} dias";
        if (years < 1000) return $"{years:0} anos";
        if (years < 1e6) return $"{years / 1000:0} mil anos";
        if (years < 1e9) return $"{years / 1e6:0} milhões de anos";
        return "bilhões de anos ou mais";
    }

    private static char Pick(string set) => set[RandomNumberGenerator.GetInt32(set.Length)];

    private static void Shuffle(char[] a)
    {
        for (var i = a.Length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (a[i], a[j]) = (a[j], a[i]);
        }
    }

    private static string[] LoadWords()
    {
        using var stream = typeof(PasswordGenerator).Assembly.GetManifestResourceStream("Multility.Core.Security.palavras.txt")
            ?? throw new InvalidOperationException("Lista de palavras não encontrada.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToArray();
    }
}
