using System.Globalization;

namespace Multility.Core.Utilities;

/// <summary>Feriado ou ponto facultativo nacional.</summary>
public sealed record Holiday(DateOnly Date, string Name, bool IsOptional);

/// <summary>Diferença em anos, meses e dias (sempre não negativa; <see cref="IsNegative"/> diz se o fim é antes do início).</summary>
public sealed record DateSpan(int Years, int Months, int Days, int TotalDays, bool IsNegative)
{
    public int TotalMonths => Years * 12 + Months;
    public int Weeks => TotalDays / 7;
    public int WeekRemainderDays => TotalDays % 7;
}

public sealed record BusinessDaysResult(int BusinessDays, int TotalDays, int WeekendDays, IReadOnlyList<Holiday> Holidays);

public enum DateUnit { Days, BusinessDays, Weeks, Months, Years }

/// <summary>Cálculos de datas com o calendário brasileiro (feriados nacionais, dias úteis, nomes em português).</summary>
public static class DateCalc
{
    private static readonly string[] WeekdayNames =
        ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"];

    private static readonly string[] MonthNames =
        ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    /// <summary>Domingo de Páscoa (algoritmo de Meeus/Jones/Butcher, calendário gregoriano).</summary>
    public static DateOnly Easter(int year)
    {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var month = (h + l - 7 * m + 114) / 31;
        var day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, IReadOnlyList<Holiday>> HolidayCache = new();

    /// <summary>Feriados nacionais e pontos facultativos (Carnaval e Corpus Christi) do ano, em ordem.</summary>
    public static IReadOnlyList<Holiday> Holidays(int year) => HolidayCache.GetOrAdd(year, BuildHolidays);

    private static IReadOnlyList<Holiday> BuildHolidays(int year)
    {
        var easter = Easter(year);
        var list = new List<Holiday>
        {
            new(new DateOnly(year, 1, 1), "Confraternização Universal", false),
            new(easter.AddDays(-48), "Carnaval (segunda-feira)", true),
            new(easter.AddDays(-47), "Carnaval (terça-feira)", true),
            new(easter.AddDays(-2), "Sexta-feira Santa", false),
            new(new DateOnly(year, 4, 21), "Tiradentes", false),
            new(new DateOnly(year, 5, 1), "Dia do Trabalho", false),
            new(easter.AddDays(60), "Corpus Christi", true),
            new(new DateOnly(year, 9, 7), "Independência do Brasil", false),
            new(new DateOnly(year, 10, 12), "Nossa Senhora Aparecida", false),
            new(new DateOnly(year, 11, 2), "Finados", false),
            new(new DateOnly(year, 11, 15), "Proclamação da República", false),
            new(new DateOnly(year, 12, 25), "Natal", false),
        };
        // Lei 14.759/2023: feriado nacional a partir de 2024.
        if (year >= 2024) list.Add(new(new DateOnly(year, 11, 20), "Dia Nacional de Zumbi e da Consciência Negra", false));
        list.Sort((x, y) => x.Date.CompareTo(y.Date));
        return list.AsReadOnly();
    }

    /// <summary>Feriado (ou ponto facultativo) na data, se houver.</summary>
    public static Holiday? HolidayOn(DateOnly date) => Holidays(date.Year).FirstOrDefault(h => h.Date == date);

    /// <param name="optionalAreBusinessDays">true = Carnaval e Corpus Christi contam como dias úteis.</param>
    public static bool IsBusinessDay(DateOnly date, bool optionalAreBusinessDays = false)
    {
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return false;
        var h = HolidayOn(date);
        return h is null || (h.IsOptional && optionalAreBusinessDays);
    }

    /// <summary>Dias úteis de <paramref name="start"/> a <paramref name="end"/>, contando as duas pontas (como DIATRABALHOTOTAL do Excel).</summary>
    public static BusinessDaysResult BusinessDaysBetween(DateOnly start, DateOnly end, bool optionalAreBusinessDays = false)
    {
        if (end < start) (start, end) = (end, start);
        var total = end.DayNumber - start.DayNumber + 1;
        int business = 0, weekend = 0;
        var holidays = new List<Holiday>();
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                weekend++;
                continue;
            }
            var h = HolidayOn(d);
            if (h is not null && !(h.IsOptional && optionalAreBusinessDays))
            {
                holidays.Add(h);
                continue;
            }
            business++;
        }
        return new BusinessDaysResult(business, total, weekend, holidays);
    }

    /// <summary>Anda <paramref name="count"/> dias úteis a partir da data (a data inicial não conta; negativo volta).</summary>
    public static DateOnly AddBusinessDays(DateOnly date, int count, bool optionalAreBusinessDays = false)
    {
        var step = count >= 0 ? 1 : -1;
        var remaining = Math.Abs(count);
        var d = date;
        while (remaining > 0)
        {
            d = d.AddDays(step);
            if (IsBusinessDay(d, optionalAreBusinessDays)) remaining--;
        }
        return d;
    }

    public static DateOnly Add(DateOnly date, int amount, DateUnit unit, bool optionalAreBusinessDays = false)
    {
        try
        {
            return unit switch
            {
                DateUnit.Days => date.AddDays(amount),
                DateUnit.BusinessDays => AddBusinessDays(date, amount, optionalAreBusinessDays),
                DateUnit.Weeks => date.AddDays(amount * 7),
                DateUnit.Months => date.AddMonths(amount),
                DateUnit.Years => date.AddYears(amount),
                _ => throw new ArgumentOutOfRangeException(nameof(unit)),
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ConversionException("A data resultante fica fora do calendário (antes do ano 1 ou depois de 9999).");
        }
    }

    /// <summary>
    /// Anos, meses e dias entre as datas. Meses são de calendário: de 15/01 a 15/02 é 1 mês. Quando o mês de destino não tem o
    /// dia de início (31/01 → fevereiro; nascido em 29/02 → ano comum), o mês/ano se completa no dia seguinte, 1º do mês
    /// (Lei 810/1949, art. 3º): de 31/01 a 28/02 são 28 dias e de 31/01 a 01/03 é 1 mês; quem nasceu em 29/02/2024
    /// faz 1 ano em 01/03/2025.
    /// </summary>
    public static DateSpan Difference(DateOnly start, DateOnly end)
    {
        var negative = end < start;
        if (negative) (start, end) = (end, start);

        var months = (end.Year - start.Year) * 12 + end.Month - start.Month;
        while (months > 0 && AddMonthsCompleted(start, months) > end) months--;
        var days = end.DayNumber - AddMonthsCompleted(start, months).DayNumber;
        return new DateSpan(months / 12, months % 12, days, end.DayNumber - start.DayNumber, negative);
    }

    /// <summary>Data em que se completam <paramref name="months"/> meses desde <paramref name="start"/> (ver <see cref="Difference"/>).</summary>
    public static DateOnly AddMonthsCompleted(DateOnly start, int months)
    {
        var d = start.AddMonths(months);
        return d.Day < start.Day ? d.AddDays(1) : d;
    }

    /// <summary>Próximo aniversário depois de <paramref name="at"/> (29/02 em ano comum cai em 01/03) e a idade que fará.</summary>
    public static (DateOnly Date, int Age) NextBirthday(DateOnly birth, DateOnly at)
    {
        var age = Difference(birth, at).Years;
        var next = AddMonthsCompleted(birth, (age + 1) * 12);
        return (next, age + 1);
    }

    /// <summary>true se <paramref name="at"/> é o dia em que se completa mais um ano de vida.</summary>
    public static bool IsBirthday(DateOnly birth, DateOnly at)
    {
        var span = Difference(birth, at);
        return span.TotalDays > 0 && span.Months == 0 && span.Days == 0;
    }

    /// <summary>"3 anos, 2 meses e 5 dias" (omite partes zeradas; "0 dias" quando tudo é zero).</summary>
    public static string Describe(DateSpan span)
    {
        var parts = new List<string>();
        if (span.Years > 0) parts.Add(Plural(span.Years, "ano", "anos"));
        if (span.Months > 0) parts.Add(Plural(span.Months, "mês", "meses"));
        if (span.Days > 0 || parts.Count == 0) parts.Add(Plural(span.Days, "dia", "dias"));
        return JoinPt(parts);
    }

    /// <summary>"12 semanas e 3 dias".</summary>
    public static string DescribeWeeks(int totalDays)
    {
        var weeks = totalDays / 7;
        var days = totalDays % 7;
        if (weeks == 0) return Plural(days, "dia", "dias");
        return days == 0 ? Plural(weeks, "semana", "semanas") : $"{Plural(weeks, "semana", "semanas")} e {Plural(days, "dia", "dias")}";
    }

    public static string Plural(long n, string one, string many) => $"{NumberText.Integer(n)} {(Math.Abs(n) == 1 ? one : many)}";

    private static string JoinPt(List<string> parts) => parts.Count switch
    {
        1 => parts[0],
        _ => string.Join(", ", parts.Take(parts.Count - 1)) + " e " + parts[^1],
    };

    /// <summary>"sexta-feira, 25 de dezembro de 2026".</summary>
    public static string LongDate(DateOnly date) =>
        $"{WeekdayNames[(int)date.DayOfWeek]}, {date.Day} de {MonthNames[date.Month - 1]} de {date.Year}";

    public static string WeekdayName(DateOnly date) => WeekdayNames[(int)date.DayOfWeek];

    /// <summary>"numa terça-feira", "num sábado".</summary>
    public static string OnWeekday(DateOnly date) =>
        (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "num " : "numa ") + WeekdayName(date);

    /// <summary>"25/12/2026".</summary>
    public static string ShortDate(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// Lê "25/12/2026", "25-12-2026", "25.12.2026", "25122026" ou com ano de 2 dígitos ("25/12/26" → 2026; acima do ano
    /// atual + 10, século passado).
    /// </summary>
    public static bool TryParse(string? text, out DateOnly date) => TryParse(text, DateOnly.FromDateTime(DateTime.Today), out date);

    public static bool TryParse(string? text, DateOnly today, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim();
        string[] parts;
        if (s.All(char.IsDigit))
        {
            if (s.Length == 8) parts = [s[..2], s[2..4], s[4..]];
            else if (s.Length == 6) parts = [s[..2], s[2..4], s[4..]];
            else return false;
        }
        else
        {
            parts = s.Split(['/', '-', '.', ' '], StringSplitOptions.RemoveEmptyEntries);
        }
        if (parts.Length != 3 || parts.Any(p => !p.All(char.IsDigit) || p.Length == 0)) return false;
        if (parts[0].Length > 2 || parts[1].Length > 2 || parts[2].Length is not (2 or 4)) return false;

        var day = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var month = int.Parse(parts[1], CultureInfo.InvariantCulture);
        var year = int.Parse(parts[2], CultureInfo.InvariantCulture);
        if (parts[2].Length == 2)
        {
            var century = today.Year / 100 * 100;
            year += century;
            if (year > today.Year + 10) year -= 100;
        }
        if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return false;
        date = new DateOnly(year, month, day);
        return true;
    }
}
