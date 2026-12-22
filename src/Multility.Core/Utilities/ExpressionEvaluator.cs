using System.Globalization;
using System.Text;

namespace Multility.Core.Utilities;

public enum AngleUnit { Degrees, Radians }

/// <summary>Erro de expressão; <see cref="IsIncomplete"/> = a expressão só terminou antes da hora (o usuário ainda está digitando).</summary>
public sealed class ExpressionException(string message, bool isIncomplete = false) : Exception(message)
{
    public bool IsIncomplete { get; } = isIncomplete;
}

/// <summary>
/// Calculadora por descida recursiva. Gramática (da menor para a maior precedência):
/// <code>
/// soma      = produto (("+" | "-") produto)*         a ± b% vale a ± a·b/100
/// produto   = unário (("×" | "*" | "÷" | "/") unário | unário-implícito)*   2π, 3(4+1), 2 sqrt(9)
/// unário    = ("-" | "+") unário | potência         -2^2 = -4
/// potência  = pós-fixo ("^" unário)?                 associativa à direita: 2^3^2 = 2^9
/// pós-fixo  = primário ("!" | "%" | "²")*
/// primário  = número | constante | função "(" args ")" | "(" soma ")" | "√" pós-fixo
/// </code>
/// Vírgula ou ponto decimal; ";" separa argumentos (vírgula também, quando não está entre dígitos).
/// </summary>
public static class ExpressionEvaluator
{
    public static double Evaluate(string expression, AngleUnit angle = AngleUnit.Degrees, double? ans = null)
    {
        var tokens = Tokenize(expression);
        if (tokens.Count == 1) throw new ExpressionException("Digite uma expressão.", isIncomplete: true);
        var parser = new Parser(tokens, angle, ans);
        var result = parser.ParseAll();
        if (double.IsNaN(result)) throw new ExpressionException("Resultado indefinido.");
        if (double.IsInfinity(result)) throw new ExpressionException("Resultado grande demais.");
        return result;
    }

    public static bool TryEvaluate(string expression, AngleUnit angle, double? ans, out double value, out string? error, out bool incomplete)
    {
        try
        {
            value = Evaluate(expression, angle, ans);
            error = null;
            incomplete = false;
            return true;
        }
        catch (ExpressionException ex)
        {
            value = double.NaN;
            error = ex.Message;
            incomplete = ex.IsIncomplete;
            return false;
        }
    }

    /// <summary>Resultado para mostrar e reaproveitar: até 12 algarismos significativos, sem separador de milhar.</summary>
    public static string Format(double value) => NumberText.Format(value, 12, thousands: false);

    // ---------------- Analisador léxico ----------------

    private enum T { Number, Name, Plus, Minus, Times, Divide, Power, LParen, RParen, Separator, Bang, Percent, Squared, Root, End }

    private readonly record struct Token(T Kind, string Text, double Value, int Position);

    private static List<Token> Tokenize(string s)
    {
        var list = new List<Token>();
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }

            var startsNumber = char.IsDigit(c) || ((c == ',' || c == '.') && i + 1 < s.Length && char.IsDigit(s[i + 1]));
            if (startsNumber)
            {
                var start = i;
                var raw = new StringBuilder();
                while (i < s.Length)
                {
                    var ch = s[i];
                    if (char.IsDigit(ch) || ((ch == ',' || ch == '.') && i + 1 < s.Length && char.IsDigit(s[i + 1]))) { raw.Append(ch); i++; }
                    else break;
                }
                var sb = new StringBuilder(NormalizeNumber(raw.ToString())
                    ?? throw new ExpressionException($"Número inválido perto de “{Snippet(s, start)}”."));
                // Notação científica: 1,5e3, 2E-4 (só quando seguido de dígito; "2e" é 2 × e).
                if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
                {
                    var j = i + 1;
                    if (j < s.Length && (s[j] == '+' || s[j] == '-')) j++;
                    if (j < s.Length && char.IsDigit(s[j]))
                    {
                        sb.Append('e').Append(s, i + 1, j - i - 1);
                        i = j;
                        while (i < s.Length && char.IsDigit(s[i])) sb.Append(s[i++]);
                    }
                }
                if (!double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                    throw new ExpressionException($"Número inválido: {s[start..i]}");
                list.Add(new Token(T.Number, s[start..i], v, start));
                continue;
            }

            if (char.IsLetter(c) || c == 'π')
            {
                var start = i;
                // Só letras: "sin30" vira sin 30 e "log2" vira log 2.
                if (c == 'π') i++;
                else while (i < s.Length && char.IsLetter(s[i]) && s[i] != 'π') i++;
                var word = s[start..i];
                // "2x3" e "2 x 3": x sozinho é vezes.
                list.Add(word is "x" or "X" ? new Token(T.Times, word, 0, start) : new Token(T.Name, word, 0, start));
                continue;
            }

            var kind = c switch
            {
                '+' => T.Plus,
                '-' or '−' or '–' => T.Minus,
                '*' or '×' or '·' => T.Times,
                '/' or '÷' or ':' => T.Divide,
                '^' => T.Power,
                '(' or '[' => T.LParen,
                ')' or ']' => T.RParen,
                ';' or ',' => T.Separator,
                '!' => T.Bang,
                '%' => T.Percent,
                '²' => T.Squared,
                '√' => T.Root,
                _ => throw new ExpressionException($"Caractere inválido: “{c}”."),
            };
            list.Add(new Token(kind, c.ToString(), 0, i));
            i++;
        }
        list.Add(new Token(T.End, "", 0, s.Length));
        return list;
    }

    /// <summary>
    /// "1,5" e "1.5" são decimais; com os dois sinais ("1.250,75" colado de um extrato, "1,250.75"), o último é o decimal e o
    /// outro separa milhar; o mesmo sinal repetido em grupos de 3 ("1.234.567") é milhar. null = número malformado ("1,2,3").
    /// </summary>
    internal static string? NormalizeNumber(string raw)
    {
        var lastComma = raw.LastIndexOf(',');
        var lastDot = raw.LastIndexOf('.');
        char? decimalSep = null, groupSep = null;
        if (lastComma >= 0 && lastDot >= 0)
        {
            (decimalSep, groupSep) = lastComma > lastDot ? (',', '.') : ('.', ',');
            if (raw.IndexOf(decimalSep.Value) != raw.LastIndexOf(decimalSep.Value)) return null;
        }
        else if (lastComma >= 0 || lastDot >= 0)
        {
            var sep = lastComma >= 0 ? ',' : '.';
            if (raw.IndexOf(sep) == raw.LastIndexOf(sep)) decimalSep = sep;
            else groupSep = sep;
        }
        var intPart = decimalSep is { } d ? raw[..raw.IndexOf(d)] : raw;
        if (groupSep is { } g)
        {
            var groups = intPart.Split(g);
            if (groups[0].Length is 0 or > 3 || groups.Skip(1).Any(x => x.Length != 3)) return null;
            intPart = string.Concat(groups);
        }
        return decimalSep is { } dec ? intPart + "." + raw[(raw.IndexOf(dec) + 1)..] : intPart;
    }

    private static string Snippet(string s, int start) => s.Substring(start, Math.Min(12, s.Length - start)).Trim();

    // ---------------- Analisador sintático ----------------

    private sealed class Parser(List<Token> tokens, AngleUnit angle, double? ans)
    {
        private int _pos;

        private Token Current => tokens[_pos];

        public double ParseAll()
        {
            var v = ParseSum();
            if (Current.Kind == T.RParen) throw new ExpressionException("Parêntese fechado sem ter sido aberto.");
            if (Current.Kind == T.Separator) throw new ExpressionException("“;” só separa argumentos de funções, como round(2,5; 1).");
            if (Current.Kind != T.End) throw new ExpressionException($"Faltou um operador antes de “{Current.Text}”.");
            return v;
        }

        private Token Next() => tokens[_pos++];

        private static ExpressionException Incomplete() => new("Expressão incompleta.", isIncomplete: true);

        private double ParseSum()
        {
            var left = ParseProduct(out _);
            while (Current.Kind is T.Plus or T.Minus)
            {
                var op = Next().Kind;
                var right = ParseProduct(out var isPercent);
                // 200 + 10% = 220, como nas calculadoras de bolso.
                if (isPercent) right = left * right;
                left = op == T.Plus ? left + right : left - right;
            }
            return left;
        }

        /// <param name="isPercent">O termo é só "x%" (sem outras operações), para a regra a ± b%.</param>
        private double ParseProduct(out bool isPercent)
        {
            var left = ParseUnary(out isPercent);
            while (true)
            {
                var kind = Current.Kind;
                if (kind is T.Times or T.Divide)
                {
                    Next();
                    var right = ParseUnary(out _);
                    if (kind == T.Divide && right == 0) throw new ExpressionException("Divisão por zero.");
                    left = kind == T.Times ? left * right : left / right;
                    isPercent = false;
                }
                else if (kind is T.LParen or T.Name or T.Root || (kind == T.Number && tokens[_pos - 1].Kind is T.RParen))
                {
                    // Multiplicação implícita: 2π, 2(3+1), (1+2)(3+4), 3 sqrt(4), (2)3.
                    left *= ParseUnary(out _);
                    isPercent = false;
                }
                else return left;
            }
        }

        private double ParseUnary(out bool isPercent)
        {
            if (Current.Kind == T.Minus)
            {
                Next();
                return -ParseUnary(out isPercent);
            }
            if (Current.Kind == T.Plus)
            {
                Next();
                return ParseUnary(out isPercent);
            }
            return ParsePower(out isPercent);
        }

        private double ParsePower(out bool isPercent)
        {
            var b = ParsePostfix(out isPercent);
            if (Current.Kind != T.Power) return b;
            Next();
            var exponent = ParseUnary(out _);
            isPercent = false;
            var r = Math.Pow(b, exponent);
            if (double.IsNaN(r)) throw new ExpressionException("Potência indefinida (base negativa com expoente fracionário?).");
            return r;
        }

        private double ParsePostfix(out bool isPercent)
        {
            var v = ParsePrimary();
            isPercent = false;
            while (true)
            {
                switch (Current.Kind)
                {
                    case T.Bang:
                        Next();
                        v = Factorial(v);
                        isPercent = false;
                        break;
                    case T.Percent:
                        Next();
                        v /= 100;
                        isPercent = true;
                        break;
                    case T.Squared:
                        Next();
                        v *= v;
                        isPercent = false;
                        break;
                    default:
                        return v;
                }
            }
        }

        private double ParsePrimary()
        {
            var t = Current;
            switch (t.Kind)
            {
                case T.Number:
                    Next();
                    return t.Value;
                case T.LParen:
                {
                    Next();
                    if (Current.Kind == T.RParen) throw new ExpressionException("Parênteses vazios.");
                    var v = ParseSum();
                    if (Current.Kind == T.End) throw new ExpressionException("Parêntese aberto sem fechar.", isIncomplete: true);
                    if (Current.Kind != T.RParen)
                        throw Current.Kind == T.Separator
                            ? new ExpressionException("“;” só separa argumentos de funções, como round(2,5; 1).")
                            : new ExpressionException($"Faltou um operador antes de “{Current.Text}”.");
                    Next();
                    return v;
                }
                case T.Root:
                    Next();
                    return Sqrt(ParsePostfix(out _));
                case T.Name:
                    Next();
                    return ParseName(t);
                case T.End:
                    throw Incomplete();
                case T.RParen:
                    throw new ExpressionException(_pos > 0 && tokens[_pos - 1].Kind == T.LParen
                        ? "Parênteses vazios." : "Parêntese fechado sem ter sido aberto.");
                default:
                    throw new ExpressionException($"Esperava um número antes de “{t.Text}”.");
            }
        }

        private double ParseName(Token t)
        {
            var name = t.Text.ToLowerInvariant();
            switch (name)
            {
                case "pi" or "π": return Math.PI;
                case "e": return Math.E;
                case "ans" or "res":
                    return ans ?? throw new ExpressionException("Ainda não há resultado anterior (ans).");
            }

            if (!Functions.Contains(name))
                throw new ExpressionException($"Função ou nome desconhecido: “{t.Text}”.");

            // Função sem parênteses só com um argumento simples: sqrt 9, sin 30.
            List<double> args;
            if (Current.Kind == T.LParen)
            {
                Next();
                args = [];
                if (Current.Kind == T.RParen) throw new ExpressionException($"Faltou o argumento de {name}().");
                while (true)
                {
                    args.Add(ParseSum());
                    if (Current.Kind == T.Separator) { Next(); continue; }
                    if (Current.Kind == T.RParen) { Next(); break; }
                    if (Current.Kind == T.End) throw new ExpressionException("Parêntese aberto sem fechar.", isIncomplete: true);
                    throw new ExpressionException($"Faltou um operador antes de “{Current.Text}”.");
                }
            }
            else if (Current.Kind == T.End)
            {
                throw Incomplete();
            }
            else
            {
                args = [ParsePostfix(out _)];
            }
            return Call(name, args);
        }

        private static readonly HashSet<string> Functions =
        [
            "sqrt", "raiz", "cbrt", "sin", "sen", "cos", "tan", "tg", "asin", "arcsen", "asen", "acos", "arccos", "atan", "arctan", "arctg",
            "log", "ln", "exp", "abs", "round", "arred", "floor", "ceil", "fact", "fat", "mod",
        ];

        private double Call(string name, List<double> a)
        {
            void Arity(int min, int max)
            {
                if (a.Count < min || a.Count > max)
                    throw new ExpressionException(min == max
                        ? $"{name}() recebe {min} argumento{(min == 1 ? "" : "s")}."
                        : $"{name}() recebe de {min} a {max} argumentos (separe com “;”).");
            }

            switch (name)
            {
                case "sqrt" or "raiz":
                    Arity(1, 2);
                    if (a.Count == 2) return NthRoot(a[0], a[1]);
                    return Sqrt(a[0]);
                case "cbrt":
                    Arity(1, 1);
                    return Math.Cbrt(a[0]);
                case "sin" or "sen":
                    Arity(1, 1);
                    return Trig(Math.Sin, a[0], isTan: false, isCos: false);
                case "cos":
                    Arity(1, 1);
                    return Trig(Math.Cos, a[0], isTan: false, isCos: true);
                case "tan" or "tg":
                    Arity(1, 1);
                    return Trig(Math.Tan, a[0], isTan: true, isCos: false);
                case "asin" or "arcsen" or "asen":
                    Arity(1, 1);
                    if (a[0] is < -1 or > 1) throw new ExpressionException("O arco-seno só existe entre -1 e 1.");
                    return FromRadians(Math.Asin(a[0]));
                case "acos" or "arccos":
                    Arity(1, 1);
                    if (a[0] is < -1 or > 1) throw new ExpressionException("O arco-cosseno só existe entre -1 e 1.");
                    return FromRadians(Math.Acos(a[0]));
                case "atan" or "arctan" or "arctg":
                    Arity(1, 1);
                    return FromRadians(Math.Atan(a[0]));
                case "log":
                    Arity(1, 2);
                    if (a[0] <= 0) throw new ExpressionException("Logaritmo só de número positivo.");
                    if (a.Count == 2)
                    {
                        if (a[1] <= 0 || a[1] == 1) throw new ExpressionException("A base do logaritmo deve ser positiva e diferente de 1.");
                        return Math.Log(a[0]) / Math.Log(a[1]);
                    }
                    return Math.Log10(a[0]);
                case "ln":
                    Arity(1, 1);
                    if (a[0] <= 0) throw new ExpressionException("Logaritmo só de número positivo.");
                    return Math.Log(a[0]);
                case "exp":
                    Arity(1, 1);
                    return Math.Exp(a[0]);
                case "abs":
                    Arity(1, 1);
                    return Math.Abs(a[0]);
                case "round" or "arred":
                    Arity(1, 2);
                    var digits = a.Count == 2 ? a[1] : 0;
                    if (digits != Math.Floor(digits) || digits is < 0 or > 15)
                        throw new ExpressionException("As casas decimais de round() vão de 0 a 15.");
                    return Math.Round(a[0], (int)digits, MidpointRounding.AwayFromZero);
                case "floor":
                    Arity(1, 1);
                    return Math.Floor(a[0]);
                case "ceil":
                    Arity(1, 1);
                    return Math.Ceiling(a[0]);
                case "fact" or "fat":
                    Arity(1, 1);
                    return Factorial(a[0]);
                case "mod":
                    Arity(2, 2);
                    if (a[1] == 0) throw new ExpressionException("Divisão por zero.");
                    return a[0] - a[1] * Math.Floor(a[0] / a[1]);
                default:
                    throw new ExpressionException($"Função desconhecida: “{name}”.");
            }
        }

        private double ToRadians(double x) => angle == AngleUnit.Degrees ? x * Math.PI / 180 : x;

        private double FromRadians(double x) => angle == AngleUnit.Degrees ? x * 180 / Math.PI : x;

        private double Trig(Func<double, double> f, double x, bool isTan, bool isCos)
        {
            if (angle == AngleUnit.Degrees)
            {
                // Valores exatos nos múltiplos de 90°, sem o ruído de π em ponto flutuante.
                var q = x / 90;
                if (q == Math.Floor(q) && Math.Abs(q) < 1e15)
                {
                    var k = (int)(((long)q % 4 + 4) % 4);
                    if (isTan)
                    {
                        if (k % 2 == 1) throw new ExpressionException("Tangente indefinida (90° + k·180°).");
                        return 0;
                    }
                    return isCos ? k switch { 0 => 1, 2 => -1, _ => 0 } : k switch { 1 => 1, 3 => -1, _ => 0 };
                }
            }
            var r = f(ToRadians(x));
            return Math.Abs(r) < 1e-15 ? 0 : r;
        }

        private static double Sqrt(double x)
        {
            if (x < 0) throw new ExpressionException("Raiz quadrada de número negativo.");
            return Math.Sqrt(x);
        }

        private static double NthRoot(double x, double n)
        {
            if (n == 0) throw new ExpressionException("Raiz de índice zero.");
            if (x >= 0) return Math.Pow(x, 1 / n);
            // Raiz ímpar de negativo existe: raiz(-8; 3) = -2.
            if (n == Math.Floor(n) && Math.Abs(n % 2) == 1) return -Math.Pow(-x, 1 / n);
            throw new ExpressionException("Raiz de índice par de número negativo.");
        }

        private static double Factorial(double x)
        {
            if (x != Math.Floor(x) || x < 0) throw new ExpressionException("Fatorial só de inteiros não negativos.");
            if (x > 170) throw new ExpressionException("Fatorial grande demais (máximo 170!).");
            double r = 1;
            for (var i = 2; i <= (int)x; i++) r *= i;
            return r;
        }
    }
}
