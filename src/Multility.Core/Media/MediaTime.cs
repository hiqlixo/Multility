using System.Globalization;

namespace Multility.Core.Media;

/// <summary>Leitura e escrita de tempos no formato que as pessoas digitam: "83", "83,5", "1:23", "01:02:03".</summary>
public static class MediaTime
{
    /// <summary>
    /// Aceita segundos ("83", "83,5", "83.5"), minutos:segundos ("1:23", "1:23,5") e horas:minutos:segundos ("01:02:03").
    /// Texto vazio devolve true com <paramref name="value"/> nulo.
    /// </summary>
    public static bool TryParse(string? text, out TimeSpan? value)
    {
        value = null;
        var s = (text ?? "").Trim();
        if (s.Length == 0) return true;
        s = s.Replace(',', '.');

        var parts = s.Split(':');
        if (parts.Length > 3) return false;

        if (!double.TryParse(parts[^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)) return false;
        if (parts.Length > 1 && seconds >= 60) return false;

        long minutes = 0, hours = 0;
        if (parts.Length >= 2 && !long.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out minutes)) return false;
        if (parts.Length == 3)
        {
            if (!long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hours)) return false;
            if (minutes >= 60) return false;
        }

        var total = hours * 3600 + minutes * 60 + seconds;
        if (double.IsNaN(total) || total > TimeSpan.FromDays(10).TotalSeconds) return false;
        value = TimeSpan.FromMilliseconds(Math.Round(total * 1000));
        return true;
    }

    /// <summary>"0:05", "1:23", "1:02:03"; com <paramref name="fraction"/>, décimos quando houver ("1:23,5").</summary>
    public static string Format(TimeSpan t, bool fraction = false)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        var tenths = (long)Math.Round(t.TotalMilliseconds / 100.0);
        if (!fraction) tenths = (long)Math.Floor(t.TotalSeconds + 0.0005) * 10; // como os players: 1:23,9 mostra 1:23
        var totalSeconds = tenths / 10;
        var h = totalSeconds / 3600;
        var m = totalSeconds / 60 % 60;
        var sec = totalSeconds % 60;
        var text = h > 0 ? $"{h}:{m:00}:{sec:00}" : $"{m}:{sec:00}";
        if (fraction && tenths % 10 != 0) text += "," + (tenths % 10).ToString(CultureInfo.InvariantCulture);
        return text;
    }

    /// <summary>Segundos para a linha de comando do FFmpeg ("83.5").</summary>
    public static string ToArgument(TimeSpan t) =>
        Math.Max(0, t.TotalSeconds).ToString("0.###", CultureInfo.InvariantCulture);
}
