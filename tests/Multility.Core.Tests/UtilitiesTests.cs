using System;
using System.IO;
using System.Linq;
using System.Text;
using ImageMagick;
using Multility.Core.Utilities;
using Xunit;

namespace Multility.Core.Tests;

public class UnitConverterTests
{
    [Theory]
    [InlineData("1,5", 1.5)]
    [InlineData("1.5", 1.5)]
    [InlineData("1.234,5", 1234.5)]
    [InlineData("1,234.5", 1234.5)]
    [InlineData("1.234.567", 1234567)]
    [InlineData(" -3 ", -3)]
    [InlineData("2e3", 2000)]
    [InlineData("1,5 × 10^20", 1.5e20)]
    [InlineData("2 × 10^-3", 0.002)]
    [InlineData("1.250", 1250)]
    [InlineData("-12.500", -12500)]
    [InlineData("0.250", 0.25)]
    [InlineData("1.2500", 1.25)]
    [InlineData("3.14159", 3.14159)]
    [InlineData("1.250e3", 1250)]
    public void Parse_AcceptsCommaAndDot(string text, double expected)
    {
        Assert.True(NumberText.TryParse(text, out var v));
        Assert.Equal(expected, v, 9);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1,2,3")]
    public void Parse_RejectsGarbage(string text) => Assert.False(NumberText.TryParse(text, out _));

    [Theory]
    [InlineData(0.30000000000000004, "0,3")]
    [InlineData(1234567.891, "1.234.568")]
    [InlineData(2.54, "2,54")]
    [InlineData(0.000123456789, "0,000123457")]
    [InlineData(-40, "-40")]
    [InlineData(1e20, "1 × 10^20")]
    [InlineData(1.5e-12, "1,5 × 10^-12")]
    public void Format_IsReadable(double value, string expected) => Assert.Equal(expected, NumberText.Format(value));

    [Theory]
    [InlineData(1000)]
    [InlineData(15998.7)]
    [InlineData(1250)]
    [InlineData(-40)]
    [InlineData(0.000123457)]
    [InlineData(1.5e20)]
    public void Format_ThenParse_RoundTrips(double value)
    {
        // Clicar numa linha do conversor reaproveita o texto mostrado: "1.000" não pode virar 1.
        Assert.True(NumberText.TryParse(NumberText.Format(value), out var back));
        Assert.Equal(value, back, 6);
    }

    [Fact]
    public void Length_InchesAndMiles()
    {
        Assert.Equal(2.54, UnitConverter.Convert("length", 1, "in", "cm"), 12);
        Assert.Equal(1.609344, UnitConverter.Convert("length", 1, "mi", "km"), 12);
    }

    [Fact]
    public void Temperature_UsesOffsets()
    {
        Assert.Equal(212, UnitConverter.Convert("temperature", 100, "c", "f"), 9);
        Assert.Equal(-40, UnitConverter.Convert("temperature", -40, "f", "c"), 9);
        Assert.Equal(273.15, UnitConverter.Convert("temperature", 0, "c", "k"), 9);
        Assert.Equal(37, UnitConverter.Convert("temperature", 98.6, "f", "c"), 9);
        var all = UnitConverter.ConvertAll(UnitConverter.Category("temperature"), 32, UnitConverter.Category("temperature").Unit("f"));
        Assert.Equal("0", all.Single(r => r.Unit.Id == "c").Text);
    }

    [Fact]
    public void Temperature_BelowAbsoluteZero_IsAnError()
    {
        var t = UnitConverter.Category("temperature");
        Assert.Throws<ConversionException>(() => UnitConverter.ConvertAll(t, -300, t.Unit("c")));
        Assert.Throws<ConversionException>(() => UnitConverter.ConvertAll(t, -1, t.Unit("k")));
        Assert.Equal("0", UnitConverter.ConvertAll(t, -273.15, t.Unit("c")).Single(r => r.Unit.Id == "k").Text);
    }

    [Fact]
    public void Data_DistinguishesBase1000And1024()
    {
        Assert.Equal(1000, UnitConverter.Convert("data", 1, "mb", "kb"), 9);
        Assert.Equal(1024, UnitConverter.Convert("data", 1, "mib", "kib"), 9);
        Assert.Equal(8, UnitConverter.Convert("data", 1, "b", "bit"), 9);
        var all = UnitConverter.ConvertAll(UnitConverter.Category("data"), 1, UnitConverter.Category("data").Unit("gb"));
        Assert.Equal("0,931323", all.Single(r => r.Unit.Id == "gib").Text);
    }

    [Fact]
    public void Pressure_MedicalUnits()
    {
        Assert.Equal(760, UnitConverter.Convert("pressure", 1, "atm", "mmhg"), 3);
        Assert.Equal(1.35951, UnitConverter.Convert("pressure", 1, "mmhg", "cmh2o"), 4);
        Assert.Equal(101.325, UnitConverter.Convert("pressure", 1, "atm", "kpa"), 9);
        Assert.Equal(14.6959, UnitConverter.Convert("pressure", 1, "atm", "psi"), 3);
    }

    [Fact]
    public void Energy_CaloriesAndKwh()
    {
        Assert.Equal(4.184, UnitConverter.Convert("energy", 1, "kcal", "kj"), 9);
        Assert.Equal(3600, UnitConverter.Convert("energy", 1, "kwh", "kj"), 9);
        Assert.Equal(1000, UnitConverter.Convert("energy", 1, "kcal", "cal"), 9);
    }

    [Fact]
    public void EveryCategory_RoundTrips()
    {
        foreach (var c in UnitConverter.Categories)
        {
            Assert.Contains(c.Units, u => u.Id == c.DefaultUnitId);
            Assert.Equal(c.Units.Count, c.Units.Select(u => u.Id).Distinct().Count());
            foreach (var u in c.Units)
            {
                var back = UnitConverter.Convert(UnitConverter.Convert(12.5, u, c.Units[0]), c.Units[0], u);
                Assert.Equal(12.5, back, 9);
            }
        }
    }
}

public class DateCalcTests
{
    [Theory]
    [InlineData(2024, 3, 31)]
    [InlineData(2025, 4, 20)]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    [InlineData(2000, 4, 23)]
    [InlineData(2019, 4, 21)]
    public void Easter_MatchesKnownDates(int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), DateCalc.Easter(year));

    [Fact]
    public void Holidays_2026()
    {
        var h = DateCalc.Holidays(2026);
        Assert.Contains(h, x => x.Date == new DateOnly(2026, 4, 3) && x.Name == "Sexta-feira Santa" && !x.IsOptional);
        Assert.Contains(h, x => x.Date == new DateOnly(2026, 2, 16) && x.IsOptional);
        Assert.Contains(h, x => x.Date == new DateOnly(2026, 2, 17) && x.IsOptional);
        Assert.Contains(h, x => x.Date == new DateOnly(2026, 6, 4) && x.Name == "Corpus Christi" && x.IsOptional);
        Assert.Contains(h, x => x.Date == new DateOnly(2026, 11, 20) && !x.IsOptional);
        Assert.Equal(10, h.Count(x => !x.IsOptional));
    }

    [Fact]
    public void ConscienciaNegra_OnlyFrom2024()
    {
        Assert.DoesNotContain(DateCalc.Holidays(2023), x => x.Date.Month == 11 && x.Date.Day == 20);
        Assert.Contains(DateCalc.Holidays(2024), x => x.Date.Month == 11 && x.Date.Day == 20);
    }

    [Fact]
    public void Difference_YearsMonthsDays()
    {
        var d = DateCalc.Difference(new DateOnly(1990, 5, 15), new DateOnly(2026, 12, 22));
        Assert.Equal((36, 7, 7), (d.Years, d.Months, d.Days));
        Assert.Equal("36 anos, 7 meses e 7 dias", DateCalc.Describe(d));

        var endOfMonth = DateCalc.Difference(new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28));
        Assert.Equal((0, 0, 28), (endOfMonth.Years, endOfMonth.Months, endOfMonth.Days));

        var oneMonth = DateCalc.Difference(new DateOnly(2026, 1, 15), new DateOnly(2026, 2, 15));
        Assert.Equal("1 mês", DateCalc.Describe(oneMonth));

        var negative = DateCalc.Difference(new DateOnly(2026, 2, 15), new DateOnly(2026, 1, 15));
        Assert.True(negative.IsNegative);
        Assert.Equal(31, negative.TotalDays);
    }

    [Fact]
    public void Difference_ShortMonthsAndLeapDay_CompleteOnTheFirst()
    {
        // 31/01 → fevereiro: o mês se completa em 01/03, sem pular de "28 dias" para "1 mês e 1 dia".
        Assert.Equal("28 dias", DateCalc.Describe(DateCalc.Difference(new(2026, 1, 31), new(2026, 2, 28))));
        Assert.Equal("1 mês", DateCalc.Describe(DateCalc.Difference(new(2026, 1, 31), new(2026, 3, 1))));
        Assert.Equal("1 mês e 29 dias", DateCalc.Describe(DateCalc.Difference(new(2026, 1, 31), new(2026, 3, 30))));
        Assert.Equal("2 meses", DateCalc.Describe(DateCalc.Difference(new(2026, 1, 31), new(2026, 3, 31))));

        // Nascido em 29/02/2024: em 28/02/2025 ainda não fez 1 ano; faz em 01/03/2025; em 2028 (bissexto), em 29/02.
        var leap = new DateOnly(2024, 2, 29);
        Assert.Equal("11 meses e 30 dias", DateCalc.Describe(DateCalc.Difference(leap, new(2025, 2, 28))));
        Assert.Equal("1 ano", DateCalc.Describe(DateCalc.Difference(leap, new(2025, 3, 1))));
        Assert.Equal("4 anos", DateCalc.Describe(DateCalc.Difference(leap, new(2028, 2, 29))));
        Assert.False(DateCalc.IsBirthday(leap, new(2025, 2, 28)));
        Assert.True(DateCalc.IsBirthday(leap, new(2025, 3, 1)));
        Assert.Equal((new DateOnly(2025, 3, 1), 1), DateCalc.NextBirthday(leap, new(2025, 2, 28)));
        Assert.Equal((new DateOnly(2028, 2, 29), 4), DateCalc.NextBirthday(leap, new(2027, 3, 1)));
        Assert.Equal((new DateOnly(2027, 5, 15), 37), DateCalc.NextBirthday(new(1990, 5, 15), new(2026, 12, 22)));
        Assert.Equal((new DateOnly(2027, 5, 15), 37), DateCalc.NextBirthday(new(1990, 5, 15), new(2026, 5, 15)));
    }

    [Fact]
    public void Weekday_WithArticle()
    {
        Assert.Equal("numa terça-feira", DateCalc.OnWeekday(new(1990, 5, 15)));
        Assert.Equal("num sábado", DateCalc.OnWeekday(new(2026, 12, 26)));
    }

    [Fact]
    public void BusinessDays_LongSpanIsFast()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = DateCalc.BusinessDaysBetween(new(1900, 1, 1), new(2100, 12, 31));
        Assert.True(r.BusinessDays > 50_000);
        Assert.True(sw.ElapsedMilliseconds < 2000, $"{sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void BabyAge_InWeeks()
    {
        var d = DateCalc.Difference(new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 22));
        Assert.Equal(82, d.TotalDays);
        Assert.Equal("11 semanas e 5 dias", DateCalc.DescribeWeeks(d.TotalDays));
        Assert.Equal("2 meses e 21 dias", DateCalc.Describe(d));
    }

    [Fact]
    public void BusinessDays_ExcludeWeekendsAndHolidays()
    {
        // Dezembro de 2026: 23 dias de semana, menos o Natal (sexta, 25).
        var r = DateCalc.BusinessDaysBetween(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        Assert.Equal(22, r.BusinessDays);
        Assert.Equal(31, r.TotalDays);
        Assert.Equal(8, r.WeekendDays);
        Assert.Single(r.Holidays);

        // Fevereiro de 2026: 20 dias de semana; Carnaval (16 e 17) só conta se marcado como útil.
        Assert.Equal(18, DateCalc.BusinessDaysBetween(new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)).BusinessDays);
        Assert.Equal(20, DateCalc.BusinessDaysBetween(new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), optionalAreBusinessDays: true).BusinessDays);
    }

    [Fact]
    public void AddBusinessDays_SkipsHolidays()
    {
        // Quinta, 24/12/2026 + 1 dia útil: pula Natal (sex) e fim de semana → segunda, 28.
        Assert.Equal(new DateOnly(2026, 12, 28), DateCalc.AddBusinessDays(new DateOnly(2026, 12, 24), 1));
        Assert.Equal(new DateOnly(2026, 12, 24), DateCalc.AddBusinessDays(new DateOnly(2026, 12, 28), -1));
        Assert.Equal(new DateOnly(2027, 2, 28), DateCalc.Add(new DateOnly(2026, 11, 30), 3, DateUnit.Months));
    }

    [Fact]
    public void LongDate_InPortuguese()
    {
        Assert.Equal("sexta-feira, 25 de dezembro de 2026", DateCalc.LongDate(new DateOnly(2026, 12, 25)));
        Assert.Equal("terça-feira, 1 de março de 2016", DateCalc.LongDate(new DateOnly(2016, 3, 1)));
    }

    [Theory]
    [InlineData("25/12/2026", 2026, 12, 25)]
    [InlineData("5/1/2026", 2026, 1, 5)]
    [InlineData("25-12-2026", 2026, 12, 25)]
    [InlineData("25122026", 2026, 12, 25)]
    [InlineData("25/12/26", 2026, 12, 25)]
    [InlineData("15/05/90", 1990, 5, 15)]
    [InlineData("29/02/2024", 2024, 2, 29)]
    public void Parse_Dates(string text, int y, int m, int d)
    {
        Assert.True(DateCalc.TryParse(text, new DateOnly(2026, 12, 22), out var date));
        Assert.Equal(new DateOnly(y, m, d), date);
    }

    [Theory]
    [InlineData("29/02/2026")]
    [InlineData("32/01/2026")]
    [InlineData("12/2026")]
    [InlineData("ontem")]
    public void Parse_RejectsInvalid(string text) => Assert.False(DateCalc.TryParse(text, out _));
}

public class ExpressionEvaluatorTests
{
    private static double Eval(string s, AngleUnit a = AngleUnit.Degrees, double? ans = null) => ExpressionEvaluator.Evaluate(s, a, ans);

    [Theory]
    [InlineData("1 + 2 * 3", 7)]
    [InlineData("(1 + 2) * 3", 9)]
    [InlineData("10 - 4 - 3", 3)]
    [InlineData("100 / 10 / 5", 2)]
    [InlineData("2 ^ 3 ^ 2", 512)]
    [InlineData("-2 ^ 2", -4)]
    [InlineData("(-2) ^ 2", 4)]
    [InlineData("2 ^ -1", 0.5)]
    [InlineData("--3", 3)]
    [InlineData("-(2 + 3) * 2", -10)]
    [InlineData("3 × 4 ÷ 2", 6)]
    [InlineData("2x3", 6)]
    [InlineData("1,5 + 1.5", 3)]
    [InlineData("5!", 120)]
    [InlineData("3! ^ 2", 36)]
    [InlineData("0!", 1)]
    [InlineData("2π", 2 * Math.PI)]
    [InlineData("2(3 + 4)", 14)]
    [InlineData("(1 + 1)(2 + 2)", 8)]
    [InlineData("√16 + √(9)", 7)]
    [InlineData("3²", 9)]
    [InlineData("e", Math.E)]
    [InlineData("1,5e3", 1500)]
    [InlineData("1.250,75 + 0,25", 1251)]
    [InlineData("1,250.5", 1250.5)]
    [InlineData("1.234.567 / 1000", 1234.567)]
    public void Precedence_AndSyntax(string expression, double expected) => Assert.Equal(expected, Eval(expression), 10);

    [Theory]
    [InlineData("50%", 0.5)]
    [InlineData("200 + 10%", 220)]
    [InlineData("200 - 25%", 150)]
    [InlineData("200 × 10%", 20)]
    [InlineData("10% × 200", 20)]
    public void Percent(string expression, double expected) => Assert.Equal(expected, Eval(expression), 10);

    [Theory]
    [InlineData("sin(30)", 0.5)]
    [InlineData("cos(60)", 0.5)]
    [InlineData("cos(90)", 0)]
    [InlineData("sin(180)", 0)]
    [InlineData("tan(45)", 1)]
    [InlineData("sen 30", 0.5)]
    [InlineData("sin30", 0.5)]
    [InlineData("asin(1)", 90)]
    public void Trig_InDegrees(string expression, double expected) => Assert.Equal(expected, Eval(expression), 10);

    [Fact]
    public void Trig_InRadians()
    {
        Assert.Equal(1, Eval("sin(pi/2)", AngleUnit.Radians), 12);
        Assert.Equal(-1, Eval("cos(π)", AngleUnit.Radians), 12);
    }

    [Theory]
    [InlineData("log(1000)", 3)]
    [InlineData("log(8; 2)", 3)]
    [InlineData("ln(e^2)", 2)]
    [InlineData("sqrt(2) * sqrt(2)", 2)]
    [InlineData("raiz(27; 3)", 3)]
    [InlineData("raiz(-8; 3)", -2)]
    [InlineData("abs(-4,5)", 4.5)]
    [InlineData("round(2,567; 2)", 2.57)]
    [InlineData("round(2.5)", 3)]
    [InlineData("round(2.567, 1)", 2.6)]
    [InlineData("mod(17; 5)", 2)]
    [InlineData("fat(4)", 24)]
    public void Functions(string expression, double expected) => Assert.Equal(expected, Eval(expression), 10);

    [Fact]
    public void Ans_UsesPreviousResult() => Assert.Equal(15, Eval("ans + 5", ans: 10));

    [Theory]
    [InlineData("2 +", "Expressão incompleta.", true)]
    [InlineData("(2 + 3", "Parêntese aberto sem fechar.", true)]
    [InlineData("sqrt(", "Expressão incompleta.", true)]
    [InlineData("", "Digite uma expressão.", true)]
    [InlineData("2 + 3)", "Parêntese fechado sem ter sido aberto.", false)]
    [InlineData("1 / 0", "Divisão por zero.", false)]
    [InlineData("1 / (2 - 2)", "Divisão por zero.", false)]
    [InlineData("sqrt(-1)", "Raiz quadrada de número negativo.", false)]
    [InlineData("log(0)", "Logaritmo só de número positivo.", false)]
    [InlineData("2 3", "Faltou um operador antes de “3”.", false)]
    [InlineData("1,2,3", "Número inválido perto de “1,2,3”.", false)]
    [InlineData("1.250,7,5", "Número inválido perto de “1.250,7,5”.", false)]
    [InlineData("2 # 3", "Caractere inválido: “#”.", false)]
    [InlineData("foo(2)", "Função ou nome desconhecido: “foo”.", false)]
    [InlineData("2.5!", "Fatorial só de inteiros não negativos.", false)]
    [InlineData("tan(90)", "Tangente indefinida (90° + k·180°).", false)]
    [InlineData("ans", "Ainda não há resultado anterior (ans).", false)]
    [InlineData("()", "Parênteses vazios.", false)]
    [InlineData("10^400", "Resultado grande demais.", false)]
    public void Errors_InPortuguese(string expression, string message, bool incomplete)
    {
        var ex = Assert.Throws<ExpressionException>(() => Eval(expression));
        Assert.Equal(message, ex.Message);
        Assert.Equal(incomplete, ex.IsIncomplete);
    }

    [Theory]
    [InlineData(0.1 + 0.2, "0,3")]
    [InlineData(1234567.5, "1234567,5")]
    [InlineData(1.0 / 3, "0,333333333333")]
    [InlineData(2e20, "2 × 10^20")]
    public void Format_IsReparseable(double value, string expected)
    {
        var text = ExpressionEvaluator.Format(value);
        Assert.Equal(expected, text);
        Assert.Equal(value, Eval(text), 10);
    }
}

public class QrCodeTests
{
    private static string Temp(string name) => Path.Combine(Path.GetTempPath(), "multility-qr-" + Guid.NewGuid().ToString("N") + name);

    [Fact]
    public void Wifi_EscapesSpecialCharacters()
    {
        Assert.Equal("WIFI:T:WPA;S:Casa\\;2;P:a\\:b\\,c\\\\d\\\";H:true;;",
            QrPayload.Wifi("Casa;2", "a:b,c\\d\"", WifiSecurity.Wpa, hidden: true));
        Assert.Equal("WIFI:T:nopass;S:Visitantes;;", QrPayload.Wifi("Visitantes", "ignorada", WifiSecurity.None, hidden: false));
        var parsed = QrPayload.ParseWifi("WIFI:T:WPA;S:Casa\\;2;P:a\\:b\\,c\\\\d\\\";H:true;;");
        Assert.NotNull(parsed);
        Assert.Equal("Casa;2", parsed.Value.Ssid);
        Assert.Equal("a:b,c\\d\"", parsed.Value.Password);
        Assert.True(parsed.Value.Hidden);
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("curta")]
    public void Wifi_WpaPasswordTooShort_IsExplained(string password)
    {
        var ex = Assert.Throws<ConversionException>(() => QrPayload.Wifi("Casa", password, WifiSecurity.Wpa, hidden: false));
        Assert.Contains("8 a 63", ex.Message);
    }

    [Fact]
    public void Wifi_AccentsQuotesAndRoundTrip()
    {
        var payload = QrPayload.Wifi("Consultório \"Dr. José\"", "çã;é,\\:ok", WifiSecurity.Wpa, hidden: false);
        var png = QrCodec.Png(payload, QrErrorLevel.M, 6);
        var path = Temp(".png");
        try
        {
            File.WriteAllBytes(path, png);
            var read = QrCodec.DecodeFile(path);
            Assert.Equal(payload, read);
            var parsed = QrPayload.ParseWifi(read!)!.Value;
            Assert.Equal("Consultório \"Dr. José\"", parsed.Ssid);
            Assert.Equal("çã;é,\\:ok", parsed.Password);
        }
        finally { File.Delete(path); }

        Assert.Equal("Casa", QrPayload.ParseWifi("WIFI:S:\"Casa\";T:WPA;P:\"12345678\";;")!.Value.Ssid);
    }

    [Fact]
    public void Decode_SmallCodeInLargeScreenshot()
    {
        // Print de tela 4K com um QR de 2 px por módulo no canto: reduzir a imagem inteira antes de ler perdia o código.
        var png = QrCodec.Png("https://exemplo.com.br/agenda", QrErrorLevel.M, 2);
        using var qr = new MagickImage(png);
        using var canvas = new MagickImage(new MagickColor("#20222B"), 3840, 2160);
        canvas.Composite(qr, 3400, 1700, CompositeOperator.Over);
        var path = Temp(".png");
        try
        {
            canvas.Write(path, MagickFormat.Png);
            Assert.Equal("https://exemplo.com.br/agenda", QrCodec.DecodeFile(path));
            using var img = new MagickImage(path);
            var bgra = img.GetPixelsUnsafe().ToByteArray(PixelMapping.BGRA)!;
            Assert.Equal("https://exemplo.com.br/agenda", QrCodec.DecodePixels(bgra, (int)img.Width, (int)img.Height, QrPixelFormat.Bgra32));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Payloads_EmailPhoneWhatsApp()
    {
        Assert.Equal("mailto:a@b.com?subject=Ol%C3%A1%20mundo", QrPayload.Email("a@b.com", "Olá mundo", null));
        Assert.Equal("tel:+5511912345678", QrPayload.Phone("(11) 91234-5678"));
        Assert.Equal("tel:+351912345678", QrPayload.Phone("+351 912 345 678"));
        Assert.Equal("https://wa.me/5511912345678", QrPayload.WhatsApp("11 91234-5678", null));
        Assert.Equal("https://wa.me/5511912345678?text=Oi%2C%20tudo%20bem%3F", QrPayload.WhatsApp("+55 11 91234-5678", "Oi, tudo bem?"));
        Assert.Throws<ConversionException>(() => QrPayload.WhatsApp("1234", null));
    }

    [Theory]
    [InlineData("https://github.com/hiqlixo/Multility", QrErrorLevel.M)]
    [InlineData("Olá, ação e coração — ✓", QrErrorLevel.H)]
    [InlineData("WIFI:T:WPA;S:Casa;P:senha123;;", QrErrorLevel.L)]
    public void Png_RoundTrips(string payload, QrErrorLevel level)
    {
        var png = QrCodec.Png(payload, level, 8);
        Assert.Equal(0x89, png[0]);
        var path = Temp(".png");
        try
        {
            File.WriteAllBytes(path, png);
            Assert.Equal(payload, QrCodec.DecodeFile(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Svg_RendersAndReadsBack()
    {
        const string payload = "https://wa.me/5511912345678";
        var svg = QrCodec.Svg(payload, QrErrorLevel.Q, 10);
        Assert.StartsWith("<svg", svg.TrimStart());
        var path = Temp(".svg");
        try
        {
            File.WriteAllText(path, svg, new UTF8Encoding(false));
            Assert.Equal(payload, QrCodec.DecodeFile(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Decode_PhotoLikeImage()
    {
        // QR pequeno, girado, com fundo transparente e dentro de uma imagem maior.
        var png = QrCodec.Png("teste 123", QrErrorLevel.M, 4);
        using var qr = new MagickImage(png);
        qr.Rotate(90);
        using var canvas = new MagickImage(MagickColors.Transparent, 800, 600);
        canvas.Composite(qr, 300, 200, CompositeOperator.Over);
        var path = Temp(".png");
        try
        {
            canvas.Write(path, MagickFormat.Png);
            Assert.Equal("teste 123", QrCodec.DecodeFile(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Decode_NoQr_ReturnsNull()
    {
        using var blank = new MagickImage(MagickColors.White, 200, 200);
        var path = Temp(".png");
        try
        {
            blank.Write(path, MagickFormat.Png);
            Assert.Null(QrCodec.DecodeFile(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Size_TargetsRequestedPixels()
    {
        var ppm = QrCodec.PixelsPerModule("https://exemplo.com.br", QrErrorLevel.M, 512);
        var side = QrCodec.ModuleCount("https://exemplo.com.br", QrErrorLevel.M) * ppm;
        Assert.InRange(side, 400, 620);
        Assert.Throws<ConversionException>(() => QrCodec.Png(new string('a', 5000), QrErrorLevel.H, 2));
    }

    [Fact]
    public void Describe_RecognizesTypes()
    {
        Assert.Equal("Link", QrPayload.Describe("https://exemplo.com"));
        Assert.StartsWith("Rede Wi-Fi “Casa”", QrPayload.Describe("WIFI:T:WPA;S:Casa;P:x;;"));
        Assert.Equal("Texto", QrPayload.Describe("olá"));
    }
}
