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
    /// <summary>Números depois de "prontuário", "registro", "matrícula", "carteirinha", "atendimento".</summary>
    public bool Records { get; init; } = true;
    /// <summary>Termos extras, um por linha ou separados por vírgula (ex.: nome do hospital, prontuário).</summary>
    public string ExtraTerms { get; init; } = "";
    /// <summary>true: [NOME], [CPF]…; false: ████.</summary>
    public bool UseLabels { get; init; } = true;
}

public sealed record AnonymizeResult(string Text, IReadOnlyDictionary<string, int> Counts)
{
    public int Total => Counts.Values.Sum();

    // Nome de cada etiqueta no resumo, no singular e no plural.
    private static readonly Dictionary<string, (string One, string Many)> Names = new()
    {
        ["NOME"] = ("nome", "nomes"), ["CPF"] = ("CPF", "CPFs"), ["CNPJ"] = ("CNPJ", "CNPJs"),
        ["CNS"] = ("cartão SUS", "cartões SUS"), ["RG"] = ("RG", "RGs"), ["TELEFONE"] = ("telefone", "telefones"),
        ["E-MAIL"] = ("e-mail", "e-mails"), ["CEP"] = ("CEP", "CEPs"), ["DATA"] = ("data", "datas"),
        ["REGISTRO"] = ("nº de prontuário/registro", "nºs de prontuário/registro"), ["OCULTO"] = ("termo seu", "termos seus"),
    };

    /// <summary>"9 itens ocultos: 3 nomes, 1 CPF, 1 cartão SUS…" (ou o aviso de que nada foi encontrado).</summary>
    public string Summary()
    {
        if (Total == 0) return "Nenhum dado pessoal encontrado. Revise mesmo assim.";
        var parts = Counts.Where(c => c.Value > 0).OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal)
            .Select(c => Names.TryGetValue(c.Key, out var n) ? $"{c.Value} {(c.Value == 1 ? n.One : n.Many)}" : $"{c.Value} {c.Key.ToLowerInvariant()}");
        return $"{Total} {(Total == 1 ? "item oculto" : "itens ocultos")}: {string.Join(", ", parts)}. Revise antes de compartilhar.";
    }
}

/// <summary>
/// Oculta dados pessoais em texto (LGPD): CPF, CNPJ, CNS, RG, prontuário, telefone, e-mail, CEP, datas e nomes próprios.
/// Nomes são uma heurística (duas ou mais palavras com inicial maiúscula; em textos todo em MAIÚSCULAS, a partir de um
/// prenome conhecido); sempre revise o resultado.
/// </summary>
public static class Anonymizer
{
    private const RegexOptions Rx = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    // Rótulo "nº", "n.", "no" opcional e dois-pontos/hífen depois do nome do documento.
    private const string Label = @"\s*(?:n[º°o.]\s*)?[:\-]?\s*";

    private static readonly Regex Email = new(@"\b[\w.+-]+@[\w-]+(?:\.[\w-]+)+\b", Rx);
    private static readonly Regex CpfFormatted = new(@"(?<!\d)\d{3}\.\d{3}\.\d{3}-\d{2}(?!\d)", Rx);
    // Sem formatação ou com separadores incompletos ("52998224725", "529982247-25", "529 982 247 25"): só com dígito verificador válido.
    private static readonly Regex CpfLoose = new(@"(?<![\d.,/-])\d{3}[. ]?\d{3}[. ]?\d{3}[ .-]?\d{2}(?!\d|[.,/-]\d)", Rx);
    // Depois do rótulo "CPF", oculta mesmo com dígito verificador errado (erro de digitação ainda identifica).
    private static readonly Regex CpfLabeled = new(@"(?i)(\bCPF\b" + Label + @")(\d{3}[. ]?\d{3}[. ]?\d{3}[ .-]?\d{2})(?!\d)", Rx);
    private static readonly Regex CnpjFormatted = new(@"(?<!\d)\d{2}\.\d{3}\.\d{3}/\d{4}-\d{2}(?!\d)", Rx);
    private static readonly Regex Digits14 = new(@"(?<![\d.,/-])\d{14}(?![\d.,/-])", Rx);
    private static readonly Regex Cns15 = new(@"(?<!\d)[1-9]\d{2}[ .]?\d{4}[ .]?\d{4}[ .]?\d{4}(?!\d)", Rx);
    private static readonly Regex CnsLabeled = new(
        @"(?i)(\b(?:CNS|cart[ãa]o\s+(?:do\s+)?SUS|cart[ãa]o\s+nacional\s+de\s+sa[úu]de)\b" + Label + @")(\d{3}[ .]?\d{4}[ .]?\d{4}[ .]?\d{4})(?!\d)", Rx);
    private static readonly Regex RgLabeled = new(
        @"(?i)\b((?:RG|R\.G\.|identidade)" + Label + @")((?-i:[A-Z]{2})[- ]?[\dXx][\dXx.\-/ ]{3,14}[\dXx]|[\dXx][\dXx.\-/ ]{4,14}[\dXx])", Rx);
    private static readonly Regex RecordLabeled = new(
        @"(?i)(\b(?:prontu[áa]rio|pront\.|registro|matr[íi]cula|carteirinha|carteira\s+do\s+(?:conv[êe]nio|plano)|atendimento)" + Label + @")(\d[\d.\-/ ]{2,24}\d)(?!\d)", Rx);
    private static readonly Regex Phone = new(
        @"(?<![\d/])(?:\+?55[\s.-]?)?(?:\(?0?[1-9]\d\)?[\s.-]?)?(?:9[\s.]?\d{4}|[2-5]\d{3})[\s.-]?\d{4}(?![\d/])", Rx);
    private static readonly Regex Cep = new(@"(?<![\d.])\d{5}-\d{3}(?!\d)|(?i)(?<=\bCEP[:\s]*)\d{2}\.?\d{3}-?\d{3}", Rx);
    private static readonly Regex Date = new(
        @"(?<!\d)(?:0?[1-9]|[12]\d|3[01])[/.-](?:0?[1-9]|1[0-2])[/.-](?:\d{4}|\d{2})(?!\d)" +
        @"|(?<!\d)(?:1[89]|20)\d{2}-(?:0[1-9]|1[0-2])-(?:0[1-9]|[12]\d|3[01])(?!\d)" +
        @"|(?i)\b\d{1,2}\s+de\s+(?:janeiro|fevereiro|março|marco|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro)\s+de\s+\d{4}\b", Rx);
    // Valor depois de "Paciente:", "Mãe:"… até vírgula, ponto final, dois-pontos ou fim da linha ("Dr." no começo é permitido).
    private static readonly Regex LabeledName = new(
        @"(?im)(?<=\b(?:nome(?:\s+social)?|paciente|pacient|mãe|mae|pai|genitora|genitor|cônjuge|conjuge|esposa|esposo|responsável|responsavel|" +
        @"acompanhante|médico|medico|médica|medica|dr\.?|dra\.?)\s*(?:completo)?\s*:\s*)(?:(?:dra?|sra?)\.\s*)?[^\s.,;:()][^\n,;:().]{2,79}", Rx);
    private static readonly HashSet<string> NotDeclared = new(StringComparer.OrdinalIgnoreCase)
    {
        "não declarado", "nao declarado", "não declarada", "nao declarada", "desconhecido", "desconhecida", "ignorado", "ignorada",
        "não informado", "nao informado", "não informada", "nao informada", "falecido", "falecida", "não consta", "nao consta",
    };

    // Palavra com inicial maiúscula (inclui acentos) e partículas que ligam nomes. Só espaços na mesma linha.
    private static readonly Regex NameRun = new(
        @"\b\p{Lu}[\p{Ll}’']+(?:[ \t]+(?:(?:da|de|do|das|dos|e|d['’])[ \t]+)?\p{Lu}[\p{Ll}’']+)+\b", Rx);
    // Sequência em MAIÚSCULAS (prontuários de sistemas antigos): só conta se tiver um prenome conhecido.
    private static readonly Regex UpperRun = new(
        @"(?<![\p{L}\[])\p{Lu}{2,}(?:[ \t]+(?:(?:DA|DE|DO|DAS|DOS|E|D['’])[ \t]+)?\p{Lu}{2,})*(?![\p{L}\]])", Rx);
    private static readonly Regex Word = new(@"\S+", Rx);

    private static readonly HashSet<string> Particles = new(StringComparer.OrdinalIgnoreCase) { "da", "de", "do", "das", "dos", "e", "d'", "d’" };

    // Palavras comuns com maiúscula no início de frase, em títulos ou em prontuários em maiúsculas, que não são nomes de pessoas.
    private static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "A", "O", "As", "Os", "Ao", "Aos", "Em", "No", "Na", "Nos", "Nas", "De", "Do", "Da", "Um", "Uma", "Para", "Por", "Com", "Sem",
        "Se", "Que", "Mas", "Nega", "Refere", "Relata", "Apresenta", "Paciente", "Pac", "Senhor", "Senhora", "Sr", "Sra", "Dr", "Dra",
        "Doutor", "Doutora", "Hospital", "Clínica", "Clinica", "Unidade", "Exame", "Exames", "Conduta", "Plano", "Hipótese",
        "Hipotese", "Diagnóstico", "Diagnostico", "Evolução", "Evolucao", "Segue", "Mantém", "Mantem", "Manter", "Iniciar",
        "Suspender", "Solicitar", "Retorno", "Alta", "Encaminho", "Encaminhado", "Encaminhada", "Atenciosamente", "Obrigado", "Obrigada",
        "Bom", "Boa", "Prezado", "Prezada", "Olá", "Ola", "Oi", "Hoje", "Ontem", "Amanhã", "Amanha", "Segunda", "Terça", "Terca",
        "Quarta", "Quinta", "Sexta", "Sábado", "Sabado", "Domingo", "Janeiro", "Fevereiro", "Março", "Marco", "Abril", "Maio",
        "Junho", "Julho", "Agosto", "Setembro", "Outubro", "Novembro", "Dezembro", "Brasil", "Sus", "Ubs", "Upa",
        // Comuns em evoluções em maiúsculas, logo depois do nome.
        "Há", "Ha", "Anos", "Ano", "Meses", "Idade", "Sexo", "Feminino", "Masculino", "Internado", "Internada", "Admitido", "Admitida",
        "Deu", "Entrada", "Evolui", "Evoluindo", "Estável", "Estavel", "Queixa", "Procura", "Vem", "Chega", "Comparece", "Retorna",
        "Acompanhado", "Acompanhada", "Acompanhante", "Leito", "Enfermaria", "Quarto", "Setor", "Médico", "Medico", "Médica", "Medica", "Enfermeira",
        "Enfermeiro", "Residente", "Nome", "Mãe", "Mae", "Pai", "Filho", "Filha", "Esposo", "Esposa", "Responsável", "Responsavel",
        // Lugares e instituições ("Hospital São Paulo", "Santa Casa").
        "São", "Sao", "Santa", "Santo", "Rua", "Avenida", "Av", "Praça", "Praca", "Cidade", "Estado", "Serviço", "Servico",
    };

    // Prenomes brasileiros comuns, sem acento e em maiúsculas. Ficaram de fora os que também são palavras comuns
    // (Rosa, Clara, Luz, Glória, Vitória, Graça, Aparecida, Socorro, Dores, Branca, Íris, Mel…).
    private static readonly HashSet<string> FirstNames = new(StringComparer.Ordinal)
    {
        "ADRIANA", "ADRIANO", "AFONSO", "ALAN", "ALBERTO", "ALESSANDRA", "ALEX", "ALEXANDRE", "ALICE", "ALINE", "ALVARO", "AMANDA",
        "ANA", "ANDERSON", "ANDRE", "ANDREA", "ANDREIA", "ANGELA", "ANTONIA", "ANTONIO", "ARTHUR", "ARTUR", "AUGUSTO", "AURORA",
        "BARBARA", "BEATRIZ", "BENEDITA", "BENEDITO", "BENTO", "BERNARDO", "BIANCA", "BRUNA", "BRUNO", "CAIO", "CAMILA", "CARLA",
        "CARLOS", "CARMEN", "CAROLINA", "CAROLINE", "CASSIO", "CATARINA", "CECILIA", "CELIA", "CELSO", "CESAR", "CICERO", "CINTIA",
        "CLAUDIA", "CLAUDIO", "CLEBER", "CRISTIANE", "CRISTIANO", "CRISTINA", "DANIEL", "DANIELA", "DANIELE", "DANIELLE", "DANILO",
        "DAVI", "DAVID", "DEBORA", "DENISE", "DIEGO", "DIOGO", "DOUGLAS", "EDILSON", "EDSON", "EDUARDA", "EDUARDO", "ELAINE", "ELIANA",
        "ELIANE", "ELISA", "ELISABETE", "ELIZABETE", "ELIZABETH", "EMANUEL", "EMANUELE", "EMERSON", "ENZO", "ERICA", "ERIKA", "EVA",
        "EVERTON", "FABIANA", "FABIANO", "FABIO", "FABRICIO", "FATIMA", "FELIPE", "FERNANDA", "FERNANDO", "FILIPE", "FLAVIA", "FLAVIO",
        "FRANCISCA", "FRANCISCO", "GABRIEL", "GABRIELA", "GABRIELE", "GABRIELLE", "GERALDA", "GERALDO", "GILBERTO", "GILSON", "GIOVANA",
        "GIOVANNA", "GISELE", "GUILHERME", "GUSTAVO", "HEITOR", "HELENA", "HELIO", "HENRIQUE", "HUGO", "IGOR", "ISABEL", "ISABELA",
        "ISABELLA", "ISADORA", "IVAN", "IVONE", "JAILSON", "JAQUELINE", "JEFERSON", "JEFFERSON", "JESSICA", "JOANA", "JOAO", "JOAQUIM",
        "JONAS", "JONATHAN", "JORGE", "JOSE", "JOSEFA", "JOSIANE", "JULIA", "JULIANA", "JULIANO", "JULIO", "KAIQUE", "KARINA", "KATIA",
        "LARA", "LARISSA", "LAURA", "LEANDRO", "LEONARDO", "LETICIA", "LIDIA", "LIGIA", "LILIAN", "LIVIA", "LORENA", "LORENZO",
        "LUANA", "LUCAS", "LUCIA", "LUCIANA", "LUCIANO", "LUIS", "LUISA", "LUIZ", "LUIZA", "MANOEL", "MANUEL", "MANUELA", "MARCELA",
        "MARCELO", "MARCIA", "MARCIO", "MARCO", "MARCOS", "MARCUS", "MARIA", "MARIANA", "MARILENE", "MARINA", "MARIO", "MARLENE",
        "MARTA", "MATEUS", "MATHEUS", "MAURICIO", "MAYARA", "MICHELE", "MICHELLE", "MIGUEL", "MILENA", "MIRIAM", "MONICA", "MURILO",
        "NATALIA", "NATHALIA", "NELSON", "NICOLAS", "NICOLE", "NILSON", "OLIVIA", "OSVALDO", "OTAVIO", "PABLO", "PAMELA", "PATRICIA",
        "PAULA", "PAULO", "PEDRO", "PIETRA", "PRISCILA", "PRISCILLA", "RAFAEL", "RAFAELA", "RAIMUNDA", "RAIMUNDO", "RAQUEL", "REGINA",
        "REGINALDO", "RENAN", "RENATA", "RENATO", "RICARDO", "RITA", "ROBERTA", "ROBERTO", "RODRIGO", "ROGERIO", "ROMULO", "RONALDO",
        "ROSANA", "ROSANGELA", "ROSELI", "SABRINA", "SAMUEL", "SANDRA", "SARA", "SARAH", "SEBASTIAO", "SERGIO", "SILVANA", "SILVIA",
        "SILVIO", "SIMONE", "SOFIA", "SONIA", "SOPHIA", "SUELI", "TAINA", "TAMIRES", "TATIANA", "TATIANE", "TEREZA", "TERESA",
        "THAIS", "THIAGO", "TIAGO", "VALENTINA", "VALERIA", "VANESSA", "VERA", "VERONICA", "VICENTE", "VILMA", "VINICIUS", "VITOR",
        "VIVIANE", "WAGNER", "WALTER", "WASHINGTON", "WELLINGTON", "WESLEY", "WILLIAM", "WILSON", "YASMIN", "YURI",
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

        // Rótulo mantido, valor oculto ("CPF: [CPF]"), se o valor tiver a quantidade certa de dígitos.
        string ApplyLabeled(string t, Regex rx, string label, Func<int, bool> digits) =>
            rx.Replace(t, m => digits(m.Groups[2].Value.Count(char.IsDigit))
                ? m.Groups[1].Value + Mask(label, m.Groups[2].Value)
                : m.Value);

        // Termos do usuário primeiro (podem conter números ou nomes que outras regras quebrariam).
        foreach (var term in o.ExtraTerms.Split(['\n', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                     .Where(t => t.Length >= 2).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(t => t.Length))
            text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(term)}(?!\w)", m => Mask("OCULTO", m.Value), RegexOptions.IgnoreCase);

        if (o.Emails) text = Apply(text, Email, "E-MAIL");
        if (o.Cpf) text = ApplyLabeled(text, CpfLabeled, "CPF", n => n == 11);
        if (o.Cns) text = ApplyLabeled(text, CnsLabeled, "CNS", n => n == 15);
        if (o.Cnpj)
        {
            text = Apply(text, CnpjFormatted, "CNPJ");
            text = Apply(text, Digits14, "CNPJ", m => IsCnpj(m.Value));
        }
        if (o.Cpf)
        {
            text = Apply(text, CpfFormatted, "CPF");
            text = Apply(text, CpfLoose, "CPF", m => IsCpf(m.Value));
        }
        if (o.Cns) text = Apply(text, Cns15, "CNS", m => IsCns(m.Value));
        if (o.Rg) text = RgLabeled.Replace(text, m => m.Groups[1].Value + Mask("RG", m.Groups[2].Value));
        if (o.Dates) text = Apply(text, Date, "DATA");
        if (o.Records)
            text = RecordLabeled.Replace(text, m =>
            {
                var digits = new string(m.Groups[2].Value.Where(char.IsDigit).ToArray());
                // "Atendimento 2024" é um ano, não um número de registro.
                var isYear = digits.Length == 4 && m.Groups[2].Value.Length == 4 && digits[..2] is "19" or "20";
                return digits.Length >= 4 && !isYear ? m.Groups[1].Value + Mask("REGISTRO", m.Groups[2].Value) : m.Value;
            });
        if (o.Cep) text = Apply(text, Cep, "CEP");
        if (o.Phones) text = Apply(text, Phone, "TELEFONE", m => m.Value.Count(char.IsDigit) >= 8);
        if (o.Names)
        {
            text = LabeledName.Replace(text, m =>
            {
                var value = m.Value.TrimEnd();
                if (value.StartsWith('[') || value.Length == 0 || NotDeclared.Contains(value)) return m.Value;
                return Mask("NOME", value) + m.Value[value.Length..];
            });
            text = NameRun.Replace(text, m => MaskRun(m.Value, upper: false));
            text = UpperRun.Replace(text, m => MaskRun(m.Value, upper: true));
        }

        return new AnonymizeResult(text, counts);

        // Oculta o trecho de nome dentro da sequência, preservando o que vem antes/depois ("Paciente Maria Souza" → "Paciente [NOME]").
        string MaskRun(string run, bool upper)
        {
            var words = Word.Matches(run).ToList();
            var sb = new System.Text.StringBuilder();
            var copied = 0;
            var i = 0;
            while (i < words.Count)
            {
                // Começo do nome: em maiúsculas, um prenome conhecido; no texto normal, a primeira palavra que não é comum.
                var w = words[i].Value;
                if (upper ? !IsFirstName(w) : IsNotName(w) || Particles.Contains(w)) { i++; continue; }

                // Vai até a próxima palavra comum (em maiúsculas o nome costuma vir colado ao resto da frase), no máximo 6 palavras.
                var first = i;
                var last = i;
                var nameWords = 1;
                for (var j = i + 1; j < words.Count && nameWords < 6; j++)
                {
                    var next = words[j].Value;
                    if (IsNotName(next) && !Particles.Contains(next)) break;
                    if (!Particles.Contains(next)) { last = j; nameWords++; }
                }
                if (nameWords < 2) { i++; continue; }
                var start = words[first].Index;
                var end = words[last].Index + words[last].Length;
                sb.Append(run, copied, start - copied).Append(Mask("NOME", run[start..end]));
                copied = end;
                i = last + 1;
            }
            return copied == 0 ? run : sb.Append(run, copied, run.Length - copied).ToString();
        }
    }

    private static bool IsNotName(string word) => NotNames.Contains(word.TrimEnd('.', ','));

    private static bool IsFirstName(string word) => FirstNames.Contains(RemoveAccents(word).ToUpperInvariant());

    private static string RemoveAccents(string s)
    {
        var d = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(d.Length);
        foreach (var c in d)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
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
