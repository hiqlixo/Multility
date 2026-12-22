using System;
using System.IO;
using System.Text;

namespace Multility.Core.Text;

/// <summary>
/// Lê e grava texto simples. Arquivos antigos do Windows (ANSI) são lidos como Windows-1252 quando não são UTF-8 válido
/// (é o Latin-1 com aspas curvas, travessão, reticências e € nos códigos 0x80–0x9F).
/// </summary>
public static class TextFiles
{
    public const long MaxBytes = 20 * 1024 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Read(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > MaxBytes) throw new ConversionException("Arquivo grande demais para abrir como texto (limite de 20 MB).");
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 2 && (bytes[0], bytes[1]) is (0xFF, 0xFE) or (0xFE, 0xFF))
            return new StreamReader(new MemoryStream(bytes), detectEncodingFromByteOrderMarks: true).ReadToEnd();
        var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        if (Array.IndexOf(bytes, (byte)0, offset, Math.Min(bytes.Length - offset, 8000)) >= 0)
            throw new ConversionException("Este arquivo não parece ser texto.");
        try { return StrictUtf8.GetString(bytes, offset, bytes.Length - offset); }
        catch (DecoderFallbackException) { return Windows1252.GetString(bytes); }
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
