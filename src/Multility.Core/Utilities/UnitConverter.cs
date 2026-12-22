namespace Multility.Core.Utilities;

/// <summary>Unidade de medida. Valor na unidade-base = valor × Factor + Offset (o deslocamento só existe em temperatura).</summary>
public sealed record Unit(string Id, string Name, string Symbol, double Factor, double Offset = 0)
{
    public double ToBase(double value) => value * Factor + Offset;
    public double FromBase(double value) => (value - Offset) / Factor;
}

public sealed record UnitCategory(string Id, string Name, IReadOnlyList<Unit> Units, string DefaultUnitId, string? Note = null)
{
    public Unit Unit(string id) => Units.FirstOrDefault(u => u.Id == id)
        ?? throw new ArgumentException($"Unidade desconhecida: {id}", nameof(id));

    public Unit DefaultUnit => Unit(DefaultUnitId);
}

public sealed record UnitResult(Unit Unit, double Value, string Text);

public static class UnitConverter
{
    // Fatores exatos por definição (polegada, libra, galão, caloria termoquímica, atmosfera…).
    public static readonly IReadOnlyList<UnitCategory> Categories =
    [
        new("length", "Comprimento",
        [
            new("um", "Micrômetro", "µm", 1e-6),
            new("mm", "Milímetro", "mm", 0.001),
            new("cm", "Centímetro", "cm", 0.01),
            new("m", "Metro", "m", 1),
            new("km", "Quilômetro", "km", 1000),
            new("in", "Polegada", "pol", 0.0254),
            new("ft", "Pé", "pé", 0.3048),
            new("yd", "Jarda", "jd", 0.9144),
            new("mi", "Milha", "mi", 1609.344),
            new("nmi", "Milha náutica", "mn", 1852),
        ], "m"),
        new("mass", "Massa",
        [
            new("ug", "Micrograma", "µg", 1e-9),
            new("mg", "Miligrama", "mg", 1e-6),
            new("g", "Grama", "g", 0.001),
            new("kg", "Quilograma", "kg", 1),
            new("t", "Tonelada", "t", 1000),
            new("oz", "Onça", "oz", 0.028349523125),
            new("lb", "Libra", "lb", 0.45359237),
            new("arroba", "Arroba", "@", 15),
        ], "kg", "Arroba de 15 kg (pecuária)."),
        new("volume", "Volume",
        [
            new("ml", "Mililitro", "mL", 0.001),
            new("cc", "Centímetro cúbico", "cm³", 0.001),
            new("dl", "Decilitro", "dL", 0.1),
            new("l", "Litro", "L", 1),
            new("m3", "Metro cúbico", "m³", 1000),
            new("tsp", "Colher de chá", "c. chá", 0.005),
            new("tbsp", "Colher de sopa", "c. sopa", 0.015),
            new("cup", "Xícara", "xíc.", 0.24),
            new("floz", "Onça fluida (EUA)", "fl oz", 0.0295735295625),
            new("gal", "Galão (EUA)", "gal", 3.785411784),
        ], "l", "Colher de chá 5 mL, de sopa 15 mL e xícara 240 mL (medidas culinárias)."),
        new("area", "Área",
        [
            new("cm2", "Centímetro quadrado", "cm²", 1e-4),
            new("m2", "Metro quadrado", "m²", 1),
            new("ha", "Hectare", "ha", 10_000),
            new("km2", "Quilômetro quadrado", "km²", 1e6),
            new("alq", "Alqueire paulista", "alq", 24_200),
            new("in2", "Polegada quadrada", "pol²", 0.00064516),
            new("ft2", "Pé quadrado", "pé²", 0.09290304),
            new("acre", "Acre", "ac", 4046.8564224),
        ], "m2", "Alqueire paulista de 24.200 m² (o mineiro tem 48.400 m²)."),
        new("temperature", "Temperatura",
        [
            new("c", "Celsius", "°C", 1),
            new("f", "Fahrenheit", "°F", 5.0 / 9.0, -32 * 5.0 / 9.0),
            new("k", "Kelvin", "K", 1, -273.15),
        ], "c"),
        new("speed", "Velocidade",
        [
            new("ms", "Metro por segundo", "m/s", 1),
            new("kmh", "Quilômetro por hora", "km/h", 1 / 3.6),
            new("mph", "Milha por hora", "mph", 0.44704),
            new("kn", "Nó", "nó", 1852.0 / 3600.0),
            new("fts", "Pé por segundo", "pé/s", 0.3048),
        ], "kmh"),
        new("time", "Tempo",
        [
            new("ms", "Milissegundo", "ms", 0.001),
            new("s", "Segundo", "s", 1),
            new("min", "Minuto", "min", 60),
            new("h", "Hora", "h", 3600),
            new("d", "Dia", "d", 86_400),
            new("wk", "Semana", "sem", 604_800),
            new("mo", "Mês (médio)", "mês", 2_629_746),
            new("yr", "Ano (médio)", "ano", 31_556_952),
        ], "h", "Mês e ano médios do calendário gregoriano (30,44 e 365,2425 dias)."),
        new("data", "Dados",
        [
            new("bit", "Bit", "bit", 0.125),
            new("b", "Byte", "B", 1),
            new("kb", "Kilobyte", "KB", 1e3),
            new("mb", "Megabyte", "MB", 1e6),
            new("gb", "Gigabyte", "GB", 1e9),
            new("tb", "Terabyte", "TB", 1e12),
            new("kib", "Kibibyte", "KiB", 1024),
            new("mib", "Mebibyte", "MiB", 1024.0 * 1024),
            new("gib", "Gibibyte", "GiB", 1024.0 * 1024 * 1024),
            new("tib", "Tebibyte", "TiB", 1024.0 * 1024 * 1024 * 1024),
        ], "mb", "KB, MB e GB em base 1000 (fabricantes de disco); KiB, MiB e GiB em base 1024 (o Windows mostra assim, mas chama de KB/MB/GB)."),
        new("pressure", "Pressão",
        [
            new("pa", "Pascal", "Pa", 1),
            new("hpa", "Hectopascal", "hPa", 100),
            new("kpa", "Quilopascal", "kPa", 1000),
            new("bar", "Bar", "bar", 100_000),
            new("atm", "Atmosfera", "atm", 101_325),
            new("mmhg", "Milímetro de mercúrio", "mmHg", 133.322387415),
            new("cmh2o", "Centímetro de água", "cmH₂O", 98.0665),
            new("psi", "Libra por polegada²", "psi", 6894.757293168361),
        ], "mmhg", "1 mmHg ≈ 1,36 cmH₂O. mmHg e Torr são praticamente iguais."),
        new("energy", "Energia",
        [
            new("j", "Joule", "J", 1),
            new("kj", "Quilojoule", "kJ", 1000),
            new("cal", "Caloria", "cal", 4.184),
            new("kcal", "Quilocaloria", "kcal", 4184),
            new("wh", "Watt-hora", "Wh", 3600),
            new("kwh", "Quilowatt-hora", "kWh", 3.6e6),
            new("btu", "BTU", "BTU", 1055.05585262),
        ], "kcal", "Caloria termoquímica (4,184 J). A \"Caloria\" dos rótulos de alimentos é a kcal."),
    ];

    public static UnitCategory Category(string id) => Categories.FirstOrDefault(c => c.Id == id)
        ?? throw new ArgumentException($"Categoria desconhecida: {id}", nameof(id));

    public static double Convert(double value, Unit from, Unit to) => to.FromBase(from.ToBase(value));

    public static double Convert(string categoryId, double value, string fromId, string toId)
    {
        var c = Category(categoryId);
        return Convert(value, c.Unit(fromId), c.Unit(toId));
    }

    /// <summary>O valor em todas as unidades da categoria, já formatado.</summary>
    public static IReadOnlyList<UnitResult> ConvertAll(UnitCategory category, double value, Unit from)
    {
        var baseValue = from.ToBase(value);
        if (category.Id == "temperature" && baseValue < -273.15 - 1e-9)
            throw new ConversionException("Abaixo do zero absoluto (−273,15 °C = 0 K): essa temperatura não existe.");
        return category.Units
            .Select(u =>
            {
                var v = u.FromBase(baseValue);
                // Com deslocamento (temperatura), 32 °F em °C dá 3,5 × 10^-15 por ruído de ponto flutuante: é zero.
                if ((from.Offset != 0 || u.Offset != 0) && Math.Abs(v) < 1e-9) v = 0;
                return new UnitResult(u, v, NumberText.Format(v));
            })
            .ToList();
    }
}
