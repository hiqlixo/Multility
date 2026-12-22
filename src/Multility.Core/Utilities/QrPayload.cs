using System.Text;

namespace Multility.Core.Utilities;

public enum WifiSecurity { Wpa, Wep, None }

/// <summary>Conteúdo do QR Code para cada tipo (o formato que câmeras de celular reconhecem).</summary>
public static class QrPayload
{
    /// <summary>Rede Wi-Fi: <c>WIFI:T:WPA;S:rede;P:senha;H:true;;</c> com <c>\ ; , : "</c> escapados.</summary>
    public static string Wifi(string ssid, string? password, WifiSecurity security, bool hidden)
    {
        if (string.IsNullOrEmpty(ssid)) throw new ConversionException("Informe o nome da rede (SSID).");
        var sb = new StringBuilder("WIFI:");
        sb.Append("T:").Append(security switch { WifiSecurity.Wpa => "WPA", WifiSecurity.Wep => "WEP", _ => "nopass" }).Append(';');
        sb.Append("S:").Append(EscapeWifi(ssid)).Append(';');
        if (security != WifiSecurity.None)
        {
            if (string.IsNullOrEmpty(password)) throw new ConversionException("Informe a senha da rede ou escolha \"Sem senha\".");
            // WPA aceita de 8 a 63 caracteres (ou a chave de 64 dígitos hexadecimais): fora disso o celular não conecta.
            if (security == WifiSecurity.Wpa && password.Length is < 8 or > 64
                || security == WifiSecurity.Wpa && password.Length == 64 && !password.All(Uri.IsHexDigit))
                throw new ConversionException($"Senha WPA tem de 8 a 63 caracteres (esta tem {password.Length}).");
            sb.Append("P:").Append(EscapeWifi(password)).Append(';');
        }
        if (hidden) sb.Append("H:true;");
        sb.Append(';');
        return sb.ToString();
    }

    public static string EscapeWifi(string value)
    {
        var sb = new StringBuilder(value.Length + 4);
        foreach (var c in value)
        {
            if (c is '\\' or ';' or ',' or ':' or '"') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary><c>mailto:</c> com assunto e mensagem opcionais.</summary>
    public static string Email(string to, string? subject, string? body)
    {
        to = to.Trim();
        if (to.Length == 0) throw new ConversionException("Informe o endereço de e-mail.");
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(subject)) query.Add("subject=" + Uri.EscapeDataString(subject.Trim()));
        if (!string.IsNullOrWhiteSpace(body)) query.Add("body=" + Uri.EscapeDataString(body));
        return "mailto:" + to + (query.Count > 0 ? "?" + string.Join("&", query) : "");
    }

    /// <summary><c>tel:+5511…</c>. Número brasileiro com DDD (10 ou 11 dígitos) ganha o +55.</summary>
    public static string Phone(string number)
    {
        var plus = number.TrimStart().StartsWith('+');
        var digits = Digits(number);
        if (digits.Length == 0) throw new ConversionException("Informe o número de telefone.");
        if (plus) return "tel:+" + digits;
        digits = digits.TrimStart('0');
        return "tel:" + (digits.Length is 10 or 11 ? "+55" + digits : digits);
    }

    /// <summary><c>https://wa.me/5511…?text=…</c>. Sem código do país, assume Brasil (55).</summary>
    public static string WhatsApp(string number, string? message)
    {
        var plus = number.TrimStart().StartsWith('+');
        var digits = Digits(number);
        if (!plus) digits = digits.TrimStart('0');
        if (digits.Length == 0) throw new ConversionException("Informe o número do WhatsApp com DDD.");
        if (!plus && digits.Length is 10 or 11) digits = "55" + digits;
        if (digits.Length < 10) throw new ConversionException("Número curto demais: use DDD + número, ex.: 11 91234-5678.");
        var url = "https://wa.me/" + digits;
        return string.IsNullOrWhiteSpace(message) ? url : url + "?text=" + Uri.EscapeDataString(message);
    }

    private static string Digits(string s) => new(s.Where(char.IsAsciiDigit).ToArray());

    /// <summary>Lê um conteúdo de Wi-Fi (o inverso de <see cref="Wifi"/>); null se não for Wi-Fi.</summary>
    public static (string Ssid, string? Password, string Security, bool Hidden)? ParseWifi(string text)
    {
        if (!text.StartsWith("WIFI:", StringComparison.OrdinalIgnoreCase)) return null;
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var sb = new StringBuilder();
        string? key = null;
        for (var i = 5; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\\' && i + 1 < text.Length)
            {
                sb.Append(text[++i]);
            }
            else if (c == ':' && key is null)
            {
                key = sb.ToString();
                sb.Clear();
            }
            else if (c == ';')
            {
                if (key is not null) fields[key] = sb.ToString();
                key = null;
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }
        if (!fields.TryGetValue("S", out var ssid)) return null;
        fields.TryGetValue("P", out var password);
        // Alguns geradores põem aspas em volta ("S:\"Casa\";").
        static string? Unquote(string? v) => v is { Length: >= 2 } && v[0] == '"' && v[^1] == '"' ? v[1..^1] : v;
        ssid = Unquote(ssid)!;
        password = Unquote(password);
        fields.TryGetValue("T", out var type);
        fields.TryGetValue("H", out var hidden);
        var security = type?.ToUpperInvariant() switch
        {
            "WPA" or "WPA2" or "WPA3" or "SAE" => "WPA/WPA2",
            "WEP" => "WEP",
            _ => "sem senha",
        };
        return (ssid, string.IsNullOrEmpty(password) ? null : password, security, string.Equals(hidden, "true", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>O que o conteúdo lido é, em português (para o leitor).</summary>
    public static string Describe(string text)
    {
        if (ParseWifi(text) is { } w)
            return $"Rede Wi-Fi “{w.Ssid}” · {w.Security}" + (w.Password is null ? "" : $" · senha: {w.Password}") + (w.Hidden ? " · oculta" : "");
        if (text.StartsWith("https://wa.me/", StringComparison.OrdinalIgnoreCase)) return "Conversa no WhatsApp";
        if (text.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return "E-mail";
        if (text.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)) return "Telefone";
        if (IsLink(text)) return "Link";
        if (text.StartsWith("BEGIN:VCARD", StringComparison.OrdinalIgnoreCase)) return "Cartão de contato (vCard)";
        if (text.StartsWith("000201", StringComparison.Ordinal)) return "Pix copia e cola";
        return "Texto";
    }

    public static bool IsLink(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
