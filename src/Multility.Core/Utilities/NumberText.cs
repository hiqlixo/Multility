using System.Globalization;
using System.Text;

namespace Multility.Core.Utilities;

/// <summary>Leitura e escrita de números no jeito brasileiro (vírgula decimal), aceitando também ponto.</summary>
public static class NumberText
{
    private static readonly CultureInfo PtBr = BuildCulture();

    /// <summary>
    /// Aceita "1,5", "1.5", "1.234,5", "1,234.5", "-3", "2e3" e espaços. Com vírgula e ponto juntos, o último é o decimal.
    /// Só pontos: vários são milhar ("1.234.567"); um só é milhar quando vem seguido de exatamente 3 dígitos depois de
    /// 1 a 3 dígitos sem zero à esquerda ("1.250" = mil duzentos e cinquenta, como o próprio conversor escreve);
    /// fora isso, é decimal ("1.5", "0.250", "3.14159").
    /// </summary>
    public static bool TryParse(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim().Replace(" ", "").Replace("\u00A0", "").Replace('−', '-');
        // "1,5 × 10^20", como o próprio Format escreve.
        var times = s.IndexOfAny(['×', 'x', 'X', '*']);
        if (times > 0 && s.IndexOf("10^", times, StringComparison.Ordinal) == times + 1)
        {
            if (!TryParse(s[..times], out var mantissa) ||
                !int.TryParse(s[(times + 4)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var exponent)) return false;
            value = mantissa * Math.Pow(10, exponent);
            return double.IsFinite(value);
        }
        var lastComma = s.LastIndexOf(',');
        var lastDot = s.LastIndexOf('.');
        if (lastComma >= 0 && lastDot >= 0)
        {
            s = lastComma > lastDot ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", "");
        }
        else if (lastComma >= 0)
        {
            if (s.IndexOf(',') != lastComma) return false;
            s = s.Replace(',', '.');
        }
        else if (lastDot >= 0 && (s.IndexOf('.') != lastDot || IsThousandsGroup(s, lastDot)))
        {
            s = s.Replace(".", "");
        }
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    /// <summary>"1.250", "-12.500", "100.000": um ponto separando milhar (não "0.250" nem "1.2500" nem "1.250e3").</summary>
    private static bool IsThousandsGroup(string s, int dot)
    {
        var intPart = s[..dot].TrimStart('-', '+');
        var frac = s[(dot + 1)..];
        return intPart.Length is >= 1 and <= 3 && intPart[0] != '0' && intPart.All(char.IsAsciiDigit)
            && frac.Length == 3 && frac.All(char.IsAsciiDigit);
    }

    /// <summary>
    /// Formato legível: até <paramref name="significant"/> algarismos significativos (a parte inteira nunca é cortada),
    /// separador de milhar e vírgula decimal. Valores muito grandes ou pequenos vão para "1,23 × 10^20".
    /// </summary>
    public static string Format(double value, int significant = 6, bool thousands = true)
    {
        if (double.IsNaN(value)) return "indefinido";
        if (double.IsInfinity(value)) return value > 0 ? "∞" : "-∞";
        if (value == 0) return "0";

        var abs = Math.Abs(value);
        if (abs >= 1e15 || abs < 1e-9) return Scientific(value, significant);

        var magnitude = (int)Math.Floor(Math.Log10(abs));
        var decimals = Math.Clamp(significant - 1 - magnitude, 0, 15);
        var rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        if (rounded == 0) return Scientific(value, significant);
        var pattern = (thousands ? "#,##0" : "0") + (decimals > 0 ? "." + new string('#', decimals) : "");
        var text = rounded.ToString(pattern, PtBr);
        return text == "-0" ? "0" : text;
    }

    private static string Scientific(double value, int significant)
    {
        var exponent = (int)Math.Floor(Math.Log10(Math.Abs(value)));
        var mantissa = value / Math.Pow(10, exponent);
        // Arredondar pode levar a 10,0: corrige o expoente.
        mantissa = Math.Round(mantissa, Math.Max(0, significant - 1), MidpointRounding.AwayFromZero);
        if (Math.Abs(mantissa) >= 10)
        {
            mantissa /= 10;
            exponent++;
        }
        var sb = new StringBuilder();
        sb.Append(mantissa.ToString("0." + new string('#', Math.Max(1, significant - 1)), PtBr));
        sb.Append(" × 10^").Append(exponent.ToString(CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    /// <summary>Inteiro com separador de milhar ("12.345").</summary>
    public static string Integer(long value) => value.ToString("#,##0", PtBr);

    private static CultureInfo BuildCulture()
    {
        // Monta à mão para não depender dos dados de cultura do sistema (ICU ausente/modo invariante).
        var c = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        c.NumberFormat.NumberDecimalSeparator = ",";
        c.NumberFormat.NumberGroupSeparator = ".";
        c.NumberFormat.NegativeSign = "-";
        return CultureInfo.ReadOnly(c);
    }
}
