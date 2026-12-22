using System;
using System.IO;
using System.Text;

namespace Multility.Core.Text;

/// <summary>Codificação em que um arquivo de texto foi encontrado.</summary>
public enum TextEncodingKind
{
    /// <summary>Só caracteres ASCII: é ao mesmo tempo UTF-8 e Windows-1252.</summary>
    Ascii,
    Utf8,
    Utf8Bom,
    Utf16,
    Windows1252,
}

/// <summary>
/// Lê e grava texto simples. Arquivos antigos do Windows (ANSI) são lidos como Windows-1252 quando não são UTF-8 válido
/// (é o Latin-1 com aspas curvas, travessão, reticências e € nos códigos 0x80–0x9F).
/// </summary>
public static class TextFiles
{
    public const long MaxBytes = 20 * 1024 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Read(string path) => ReadDetected(path).Text;

    /// <summary>Lê o texto e diz em que codificação ele estava (usado pelo Conversor para UTF-8 ↔ ANSI).</summary>
    public static (string Text, TextEncodingKind Encoding) ReadDetected(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > MaxBytes) throw new ConversionException("Arquivo grande demais para abrir como texto (limite de 20 MB).");
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 2 && (bytes[0], bytes[1]) is (0xFF, 0xFE) or (0xFE, 0xFF))
            return (new StreamReader(new MemoryStream(bytes), detectEncodingFromByteOrderMarks: true).ReadToEnd(), TextEncodingKind.Utf16);
        var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        if (Array.IndexOf(bytes, (byte)0, offset, Math.Min(bytes.Length - offset, 8000)) >= 0)
            throw new ConversionException("Este arquivo não parece ser texto.");
        try
        {
            var text = StrictUtf8.GetString(bytes, offset, bytes.Length - offset);
            var kind = offset == 3 ? TextEncodingKind.Utf8Bom
                : Array.TrueForAll(bytes, b => b < 0x80) ? TextEncodingKind.Ascii
                : TextEncodingKind.Utf8;
            return (text, kind);
        }
        catch (DecoderFallbackException) { return (Windows1252.GetString(bytes), TextEncodingKind.Windows1252); }
    }

    /// <summary>
    /// Codificação provável a partir do começo do arquivo (sem ler tudo): para escolher o formato inicial no Conversor.
    /// Uma sequência UTF-8 cortada no fim do trecho lido não conta como erro.
    /// </summary>
    public static TextEncodingKind? Sniff(string path, int maxBytes = 64 * 1024)
    {
        byte[] head;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            head = new byte[(int)Math.Min(stream.Length, maxBytes)];
            stream.ReadExactly(head);
            if (stream.Length > head.Length && head.Length > 0)
            {
                // Recua até o início do último caractere, que pode ter ficado pela metade.
                var cut = head.Length;
                for (var i = head.Length - 1; i >= Math.Max(0, head.Length - 4); i--)
                {
                    if ((head[i] & 0xC0) == 0x80) continue; // byte de continuação: o início está antes
                    var length = head[i] switch { < 0x80 => 1, >= 0xF0 => 4, >= 0xE0 => 3, >= 0xC0 => 2, _ => 1 };
                    if (i + length > head.Length) cut = i;
                    break;
                }
                head = head[..cut];
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        if (head.Length >= 2 && (head[0], head[1]) is (0xFF, 0xFE) or (0xFE, 0xFF)) return TextEncodingKind.Utf16;
        if (head.Length >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF) return TextEncodingKind.Utf8Bom;
        if (Array.TrueForAll(head, b => b < 0x80)) return TextEncodingKind.Ascii;
        try
        {
            StrictUtf8.GetCharCount(head);
            return TextEncodingKind.Utf8;
        }
        catch (DecoderFallbackException)
        {
            return TextEncodingKind.Windows1252;
        }
    }

    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1;

    /// <summary>UTF-8 sem BOM e fim de linha do Windows.</summary>
    public static void Write(string path, string text)
    {
        var temp = path + ".tmp";
        try
        {
            File.WriteAllText(temp, TextOps.ToWindows(TextOps.Normalize(text)), new UTF8Encoding(false));
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }
}
