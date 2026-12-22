using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Multility.Core.Text;

public sealed record AnonymizeOptions
{
    public bool Names { get; init; } = true;
    public bool Cpf { get; init; } = true;
    public bool Cnpj { get; init; } = true;
    public bool Cns { get; init; } = true;
    public bool Rg { get; init; } = true;
    public bool Phones { get; init; } = true;
    public bool Emails { get; init; } = true;
    public bool Cep { get; init; } = true;
    public bool Dates { get; init; } = true;
    /// <summary>Termos extras, um por linha ou separados por vírgula (ex.: nome do hospital, prontuário).</summary>
    public string ExtraTerms { get; init; } = "";
    /// <summary>true: [NOME], [CPF]…; false: ████.</summary>
    public bool UseLabels { get; init; } = true;
}

public sealed record AnonymizeResult(string Text, IReadOnlyDictionary<string, int> Counts)
{
    public int Total => Counts.Values.Sum();
}

/// <summary>
/// Oculta dados pessoais em texto (LGPD): CPF, CNPJ, CNS, RG, telefone, e-mail, CEP, datas e nomes próprios.
/// Nomes são uma heurística (duas ou mais palavras com inicial maiúscula); sempre revise o resultado.
/// </summary>
public static class Anonymizer
{
    private const RegexOptions Rx = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    private static readonly Regex Email = new(@"\b[\w.+-]+@[\w-]+(?:\.[\w-]+)+\b", Rx);
    private static readonly Regex CpfFormatted = new(@"(?<!\d)\d{3}\.\d{3}\.\d{3}-\d{2}(?!\d)", Rx);
    private static readonly Regex CnpjFormatted = new(@"(?<!\d)\d{2}\.\d{3}\.\d{3}/\d{4}-\d{2}(?!\d)", Rx);
    private static readonly Regex Digits11 = new(@"(?<![\d.,/-])\d{11}(?![\d.,/-])", Rx);
    private static readonly Regex Digits14 = new(@"(?<![\d.,/-])\d{14}(?![\d.,/-])", Rx);
    private static readonly Regex Cns15 = new(@"(?<!\d)[1-9]\d{2}[ .]?\d{4}[ .]?\d{4}[ .]?\d{4}(?!\d)", Rx);
    private static readonly Regex RgLabeled = new(@"(?i)\b((?:RG|R\.G\.|identidade)\s*(?:n[ºo°.]?\s*)?[:\-]?\s*)([\dXx][\dXx.\-/ ]{4,14}[\dXx])", Rx);
    private static readonly Regex Phone = new(
        @"(?<![\d/])(?:\+?55[\s.-]?)?(?:\(?0?[1-9]\d\)?[\s.-]?)?(?:9[\s.]?\d{4}|[2-5]\d{3})[\s.-]?\d{4}(?![\d/])", Rx);
    private static readonly Regex Cep = new(@"(?<![\d.])\d{5}-\d{3}(?!\d)|(?i)(?<=\bCEP[:\s]*)\d{2}\.?\d{3}-?\d{3}", Rx);
    private static readonly Regex Date = new(
        @"(?<!\d)(?:0?[1-9]|[12]\d|3[01])[/.-](?:0?[1-9]|1[0-2])[/.-](?:\d{4}|\d{2})(?!\d)|(?i)\b\d{1,2}\s+de\s+(?:janeiro|fevereiro|março|marco|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro)\s+de\s+\d{4}\b", Rx);
    private static readonly Regex LabeledName = new(
        @"(?im)(?<=\b(?:nome|paciente|pacient|mãe|mae|pai|responsável|responsavel|acompanhante|médico|medico|dr\.?|dra\.?)\s*(?:completo)?\s*:\s*)\S[^\n,;:()]{2,79}", Rx);

    // Palavra com inicial maiúscula (inclui acentos) e partículas que ligam nomes.
    private static readonly Regex NameRun = new(
        @"\b\p{Lu}[\p{Ll}’']+(?:\s+(?:(?:da|de|do|das|dos|e|d['’])\s+)?\p{Lu}[\p{Ll}’']+)+\b", Rx);

    // Palavras comuns com maiúscula no início de frase ou em títulos, que não são nomes de pessoas.
    private static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "A", "O", "As", "Os", "Ao", "Aos", "Em", "No", "Na", "Nos", "Nas", "De", "Do", "Da", "Um", "Uma", "Para", "Por", "Com", "Sem",
        "Se", "Que", "Mas", "Nega", "Refere", "Relata", "Apresenta", "Paciente", "Pac", "Senhor", "Senhora", "Sr", "Sra", "Dr", "Dra",
        "Doutor", "Doutora", "Hospital", "Clínica", "Clinica", "Unidade", "Exame", "Exames", "Conduta", "Plano", "Hipótese",
        "Hipotese", "Diagnóstico", "Diagnostico", "Evolução", "Evolucao", "Ao", "Segue", "Mantém", "Mantem", "Manter", "Iniciar",
        "Suspender", "Solicitar", "Retorno", "Alta", "Encaminho", "Encaminhado", "Atenciosamente", "Obrigado", "Obrigada",
        "Bom", "Boa", "Prezado", "Prezada", "Olá", "Ola", "Oi", "Hoje", "Ontem", "Amanhã", "Amanha", "Segunda", "Terça", "Terca",
        "Quarta", "Quinta", "Sexta", "Sábado", "Sabado", "Domingo", "Janeiro", "Fevereiro", "Março", "Marco", "Abril", "Maio",
        "Junho", "Julho", "Agosto", "Setembro", "Outubro", "Novembro", "Dezembro", "Brasil", "Sus", "Ubs", "Upa",
    };

    public static AnonymizeResult Anonymize(string? input, AnonymizeOptions o)
    {
        var text = TextOps.Normalize(input);
        var counts = new Dictionary<string, int>();

        string Mask(string label, string original)
        {
            counts[label] = counts.GetValueOrDefault(label) + 1;
            return o.UseLabels ? $"[{label}]" : new string('█', Math.Clamp(original.Length, 3, 12));
        }

        string Apply(string t, Regex rx, string label, Func<Match, bool>? accept = null) =>
            rx.Replace(t, m => accept is null || accept(m) ? Mask(label, m.Value) : m.Value);

        // Termos do usuário primeiro (podem conter números ou nomes que outras regras quebrariam).
        foreach (var term in o.ExtraTerms.Split(['\n', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                     .Where(t => t.Length >= 2).OrderByDescending(t => t.Length))
            text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(term)}(?!\w)", m => Mask("OCULTO", m.Value), RegexOptions.IgnoreCase);

        if (o.Emails) text = Apply(text, Email, "E-MAIL");
        if (o.Cnpj)
        {
            text = Apply(text, CnpjFormatted, "CNPJ");
            text = Apply(text, Digits14, "CNPJ", m => IsCnpj(m.Value));
        }
        if (o.Cpf)
        {
            text = Apply(text, CpfFormatted, "CPF");
            text = Apply(text, Digits11, "CPF", m => IsCpf(m.Value));
        }
        if (o.Cns) text = Apply(text, Cns15, "CNS", m => IsCns(m.Value));
        if (o.Rg) text = RgLabeled.Replace(text, m => m.Groups[1].Value + Mask("RG", m.Groups[2].Value));
        if (o.Dates) text = Apply(text, Date, "DATA");
        if (o.Cep) text = Apply(text, Cep, "CEP");
        if (o.Phones) text = Apply(text, Phone, "TELEFONE", m => m.Value.Count(char.IsDigit) >= 8);
        if (o.Names)
        {
            text = LabeledName.Replace(text, m =>
            {
                var value = m.Value.TrimEnd();
                if (value.StartsWith('[') || value.Length == 0) return m.Value;
                return Mask("NOME", value) + m.Value[value.Length..];
            });
            text = NameRun.Replace(text, m =>
            {
                // Tira do começo e do fim palavras que não são nomes ("Paciente Maria Souza" → "Paciente [NOME]").
                var words = m.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
                var prefix = new List<string>();
                while (words.Count > 0 && NotNames.Contains(words[0].TrimEnd('.'))) { prefix.Add(words[0]); words.RemoveAt(0); }
                var suffix = new List<string>();
                while (words.Count > 0 && NotNames.Contains(words[^1].TrimEnd('.'))) { suffix.Insert(0, words[^1]); words.RemoveAt(words.Count - 1); }
                var capitalized = words.Count(w => char.IsUpper(w[0]));
                if (capitalized < 2) return m.Value;
                var parts = prefix.Append(Mask("NOME", string.Join(' ', words))).Concat(suffix);
                return string.Join(' ', parts);
            });
        }

        return new AnonymizeResult(text, counts);
    }

    public static bool IsCpf(string value)
    {
        var d = value.Where(char.IsDigit).Select(c => c - '0').ToArray();
        if (d.Length != 11 || d.All(x => x == d[0])) return false;
        for (var j = 9; j <= 10; j++)
        {
            var sum = 0;
            for (var i = 0; i < j; i++) sum += d[i] * (j + 1 - i);
            var r = sum * 10 % 11 % 10;
            if (r != d[j]) return false;
        }
        return true;
    }

    public static bool IsCnpj(string value)
    {
        var d = value.Where(char.IsDigit).Select(c => c - '0').ToArray();
        if (d.Length != 14 || d.All(x => x == d[0])) return false;
        int[] w1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        int[] w2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        int Check(int[] w) { var s = 0; for (var i = 0; i < w.Length; i++) s += d[i] * w[i]; var r = s % 11; return r < 2 ? 0 : 11 - r; }
        return Check(w1) == d[12] && Check(w2) == d[13];
    }

    /// <summary>Cartão Nacional de Saúde: 15 dígitos, soma ponderada (15..1) múltipla de 11.</summary>
    public static bool IsCns(string value)
    {
        var d = value.Where(char.IsDigit).Select(c => c - '0').ToArray();
        if (d.Length != 15 || d[0] is not (1 or 2 or 7 or 8 or 9)) return false;
        var sum = 0;
        for (var i = 0; i < 15; i++) sum += d[i] * (15 - i);
        return sum % 11 == 0;
    }
}
