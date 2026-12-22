using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Multility.Core;
using Multility.Core.Utilities;

namespace Multility.App.ViewModels;

/// <summary>Campo de data dd/mm/aaaa com a data por extenso (ou o erro) logo abaixo.</summary>
public sealed class DateFieldViewModel : Observable
{
    private string _text;

    public DateFieldViewModel(string label, DateOnly? initial)
    {
        Label = label;
        _text = initial is { } d ? DateCalc.ShortDate(d) : "";
        TodayCommand = new RelayCommand(_ => Text = DateCalc.ShortDate(DateOnly.FromDateTime(DateTime.Today)));
    }

    public event Action? Changed;

    public string Label { get; }

    public string Text
    {
        get => _text;
        set
        {
            if (!Set(ref _text, value ?? "")) return;
            Raise(nameof(Date));
            Raise(nameof(Display));
            Raise(nameof(HasError));
            Changed?.Invoke();
        }
    }

    public DateOnly? Date => DateCalc.TryParse(Text, out var d) ? d : null;

    public bool IsEmpty => string.IsNullOrWhiteSpace(Text);

    /// <summary>"sexta-feira, 25 de dezembro de 2026" ou a mensagem de erro.</summary>
    public string Display => Date is { } d ? DateCalc.LongDate(d) + HolidaySuffix(d)
        : IsEmpty ? "dd/mm/aaaa" : "Data inválida: use dd/mm/aaaa.";

    public bool HasError => !IsEmpty && Date is null;

    public RelayCommand TodayCommand { get; }

    private static string HolidaySuffix(DateOnly d) =>
        DateCalc.HolidayOn(d) is { } h ? $" · {h.Name}{(h.IsOptional ? " (ponto facultativo)" : "")}" : "";
}

/// <summary>Linha de detalhe do resultado.</summary>
public sealed record DetailRow(string Label, string Value);

/// <summary>Datas e idade: diferença, idade, somar/subtrair e dias úteis com feriados nacionais.</summary>
public sealed class DateCalcViewModel : Observable, IDiagnosticInput
{
    public const int DiffMode = 0, AgeMode = 1, AddMode = 2, BusinessMode = 3;

    private Choice<int> _mode;
    private Choice<bool> _operation;
    private Choice<DateUnit> _unit;
    private string _amount = "30";
    private bool _optionalAreBusinessDays;
    private string _headline = "";
    private string _subline = "";
    private bool _hasResult;
    private bool _headlineIsError;

    public DateCalcViewModel()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var christmas = new DateOnly(today.Year, 12, 25);
        if (christmas < today) christmas = christmas.AddYears(1);

        DiffStart = new DateFieldViewModel("Data inicial", today);
        DiffEnd = new DateFieldViewModel("Data final", christmas);
        Birth = new DateFieldViewModel("Data de nascimento", null);
        AgeAt = new DateFieldViewModel("Idade em", today);
        AddBase = new DateFieldViewModel("Data", today);
        BizStart = new DateFieldViewModel("De", today);
        BizEnd = new DateFieldViewModel("Até", today.AddMonths(1));
        foreach (var f in new[] { DiffStart, DiffEnd, Birth, AgeAt, AddBase, BizStart, BizEnd }) f.Changed += Recalculate;

        _mode = Modes[0];
        _operation = Operations[0];
        _unit = Units[0];
        Recalculate();
    }

    public IReadOnlyList<Choice<int>> Modes { get; } =
        [new("Diferença", DiffMode), new("Idade", AgeMode), new("Somar/subtrair", AddMode), new("Dias úteis", BusinessMode)];
    public IReadOnlyList<Choice<bool>> Operations { get; } = [new("Somar", true), new("Subtrair", false)];
    public IReadOnlyList<Choice<DateUnit>> Units { get; } =
    [
        new("Dias", DateUnit.Days), new("Dias úteis", DateUnit.BusinessDays), new("Semanas", DateUnit.Weeks),
        new("Meses", DateUnit.Months), new("Anos", DateUnit.Years),
    ];

    public DateFieldViewModel DiffStart { get; }
    public DateFieldViewModel DiffEnd { get; }
    public DateFieldViewModel Birth { get; }
    public DateFieldViewModel AgeAt { get; }
    public DateFieldViewModel AddBase { get; }
    public DateFieldViewModel BizStart { get; }
    public DateFieldViewModel BizEnd { get; }

    public Choice<int> Mode
    {
        get => _mode;
        set
        {
            if (value is null || !Set(ref _mode, value)) return;
            Raise(nameof(IsDiff));
            Raise(nameof(IsAge));
            Raise(nameof(IsAdd));
            Raise(nameof(IsBusiness));
            Raise(nameof(ShowOptionalToggle));
            Recalculate();
        }
    }

    public bool IsDiff => Mode.Value == DiffMode;
    public bool IsAge => Mode.Value == AgeMode;
    public bool IsAdd => Mode.Value == AddMode;
    public bool IsBusiness => Mode.Value == BusinessMode;

    public Choice<bool> Operation { get => _operation; set { if (value is not null && Set(ref _operation, value)) Recalculate(); } }

    public Choice<DateUnit> Unit
    {
        get => _unit;
        set
        {
            if (value is null || !Set(ref _unit, value)) return;
            Raise(nameof(ShowOptionalToggle));
            Recalculate();
        }
    }

    public string Amount { get => _amount; set { if (Set(ref _amount, value ?? "")) Recalculate(); } }

    /// <summary>Carnaval e Corpus Christi (pontos facultativos) contam como dias úteis. Desmarcado: não úteis.</summary>
    public bool OptionalAreBusinessDays { get => _optionalAreBusinessDays; set { if (Set(ref _optionalAreBusinessDays, value)) Recalculate(); } }

    public bool ShowOptionalToggle => IsBusiness || (IsAdd && Unit.Value == DateUnit.BusinessDays);

    public string Headline { get => _headline; private set => Set(ref _headline, value); }
    public string Subline { get => _subline; private set { if (Set(ref _subline, value)) Raise(nameof(HasSubline)); } }
    public bool HasSubline => !string.IsNullOrEmpty(Subline);
    public bool HasResult { get => _hasResult; private set => Set(ref _hasResult, value); }
    public bool HeadlineIsError { get => _headlineIsError; private set => Set(ref _headlineIsError, value); }

    public ObservableCollection<DetailRow> Details { get; } = [];
    public ObservableCollection<DetailRow> HolidayRows { get; } = [];
    public bool HasHolidays => HolidayRows.Count > 0;

    private void Recalculate()
    {
        Details.Clear();
        HolidayRows.Clear();
        Subline = "";
        HeadlineIsError = false;
        try
        {
            HasResult = Mode.Value switch
            {
                DiffMode => CalcDiff(),
                AgeMode => CalcAge(),
                AddMode => CalcAdd(),
                _ => CalcBusiness(),
            };
        }
        catch (Exception ex) when (ex is ConversionException or ArgumentOutOfRangeException)
        {
            Headline = ex is ConversionException ? ex.Message : "A conta passa do ano 9999, fora do calendário.";
            HeadlineIsError = true;
            HasResult = true;
        }
        Raise(nameof(HasHolidays));
    }

    private bool CalcDiff()
    {
        if (DiffStart.Date is not { } start || DiffEnd.Date is not { } end) return false;
        var span = DateCalc.Difference(start, end);
        Headline = span.TotalDays == 0 ? "Mesma data" : DateCalc.Describe(span);
        if (span.IsNegative) Subline = "A data final é anterior à inicial.";
        Details.Add(new("Total em dias", DateCalc.Plural(span.TotalDays, "dia", "dias")));
        Details.Add(new("Em semanas", DateCalc.DescribeWeeks(span.TotalDays)));
        if (span.TotalMonths > 0) Details.Add(new("Em meses", MonthsAndDays(span)));
        var biz = DateCalc.BusinessDaysBetween(start, end);
        Details.Add(new("Dias úteis (contando as duas datas)", NumberText.Integer(biz.BusinessDays)));
        return true;
    }

    private bool CalcAge()
    {
        if (Birth.Date is not { } birth || AgeAt.Date is not { } at) return false;
        if (birth > at) throw new ConversionException("A data de nascimento é depois da data de referência.");
        var span = DateCalc.Difference(birth, at);
        Headline = span.TotalDays == 0 ? "Nasceu hoje" : DateCalc.Describe(span);
        if (span.Years < 2 && span.TotalDays > 0) Subline = DateCalc.DescribeWeeks(span.TotalDays) + " de vida";
        Details.Add(new("Em meses", MonthsAndDays(span)));
        Details.Add(new("Em semanas", DateCalc.DescribeWeeks(span.TotalDays)));
        Details.Add(new("Em dias", DateCalc.Plural(span.TotalDays, "dia", "dias")));
        Details.Add(new("Nasceu", DateCalc.OnWeekday(birth)));

        // 29/02 em ano comum: o ano se completa em 01/03 (mesma regra da idade acima).
        var (next, nextAge) = DateCalc.NextBirthday(birth, at);
        var until = next.DayNumber - at.DayNumber;
        Details.Add(new("Próximo aniversário", DateCalc.IsBirthday(birth, at)
            ? $"hoje! {DateCalc.Plural(span.Years, "ano", "anos")} · o próximo é em {DateCalc.ShortDate(next)}"
            : $"{DateCalc.LongDate(next)} (em {DateCalc.Plural(until, "dia", "dias")}, {DateCalc.Plural(nextAge, "ano", "anos")})"));
        return true;
    }

    private bool CalcAdd()
    {
        if (AddBase.Date is not { } date) return false;
        if (!int.TryParse(Amount.Trim(), out var amount) || Math.Abs(amount) > 100_000)
        {
            Headline = "Digite um número inteiro de " + Unit.Label.ToLowerInvariant() + ".";
            HeadlineIsError = true;
            return true;
        }
        if (!Operation.Value) amount = -amount;
        var result = DateCalc.Add(date, amount, Unit.Value, OptionalAreBusinessDays);
        Headline = DateCalc.LongDate(result);
        Subline = DateCalc.ShortDate(result) + (DateCalc.HolidayOn(result) is { } h ? $" · {h.Name}" : "");
        var days = result.DayNumber - date.DayNumber;
        Details.Add(new("Dias corridos", (days > 0 ? "+" : "") + DateCalc.Plural(days, "dia", "dias")));
        if (Unit.Value != DateUnit.BusinessDays)
        {
            if (!DateCalc.IsBusinessDay(result, OptionalAreBusinessDays))
            {
                var nextBiz = DateCalc.AddBusinessDays(result, 1, OptionalAreBusinessDays);
                Details.Add(new("Não é dia útil; o próximo é", DateCalc.LongDate(nextBiz)));
            }
        }
        if (Unit.Value == DateUnit.Months && result.Day != date.Day)
            Details.Add(new("Observação", "O mês de destino é mais curto: ficou no último dia dele."));
        return true;
    }

    private bool CalcBusiness()
    {
        if (BizStart.Date is not { } start || BizEnd.Date is not { } end) return false;
        var r = DateCalc.BusinessDaysBetween(start, end, OptionalAreBusinessDays);
        Headline = DateCalc.Plural(r.BusinessDays, "dia útil", "dias úteis");
        if (end < start) Subline = "As datas estavam invertidas; contei da menor para a maior.";
        Details.Add(new("Dias no período (contando as duas datas)", NumberText.Integer(r.TotalDays)));
        Details.Add(new("Sábados e domingos", NumberText.Integer(r.WeekendDays)));
        Details.Add(new("Feriados em dia de semana", NumberText.Integer(r.Holidays.Count)));
        foreach (var h in r.Holidays)
        {
            var weekday = DateCalc.WeekdayName(h.Date).Split('-')[0];
            HolidayRows.Add(new($"{DateCalc.ShortDate(h.Date)} · {weekday}", h.Name + (h.IsOptional ? " (ponto facultativo)" : "")));
        }
        return true;
    }

    private static string MonthsAndDays(DateSpan span) =>
        span.Days == 0
            ? DateCalc.Plural(span.TotalMonths, "mês", "meses")
            : $"{DateCalc.Plural(span.TotalMonths, "mês", "meses")} e {DateCalc.Plural(span.Days, "dia", "dias")}";

    public void ApplyDiagnostic(string? text, string? mode, bool run)
    {
        var index = mode?.ToLowerInvariant() switch
        {
            "idade" => AgeMode,
            "somar" => AddMode,
            "uteis" or "úteis" => BusinessMode,
            _ => DiffMode,
        };
        Mode = Modes[index];
        if (text is null) return;
        var target = index switch { AgeMode => Birth, AddMode => AddBase, BusinessMode => BizStart, _ => DiffStart };
        target.Text = text;
    }
}
