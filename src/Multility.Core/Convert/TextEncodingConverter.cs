using System.Text;
using Multility.Core.Text;

namespace Multility.Core.Conversion;

/// <summary>
/// Troca a codificação de arquivos .txt: "UTF-8" (com BOM, que o Bloco de Notas e o Excel reconhecem) ou
/// "ANSI (Windows-1252)", o padrão dos programas antigos do Windows em português. A leitura reaproveita
/// <see cref="TextFiles.ReadDetected"/> (UTF-8, UTF-16 com BOM ou, se não for UTF-8 válido, Windows-1252).
/// Os dois saem com fim de linha do Windows (CRLF). Se o resultado for idêntico ao original, nada é criado.
/// </summary>
public static class TextEncodingConverter
{
    private static readonly UTF8Encoding Utf8Bom = new(encoderShouldEmitUTF8Identifier: true);

    public static async Task<TextConversionResult> ConvertAsync(string input, OutputFormat format, ConversionOptions options,
        IProgress<double>? progress, CancellationToken ct)
    {
        progress?.Report(0.05);
        var (text, _) = TextFiles.ReadDetected(input);
        ct.ThrowIfCancellationRequested();

        var ansi = format.Id == TextTargets.TextAnsi.Id;
        if (!ansi && format.Id != TextTargets.TextUtf8.Id) throw new ConversionException($"{format.Label} não se aplica a textos.");
        var (bytes, replaced) = ansi ? ToAnsi(text) : (ToUtf8(text), 0);

        if (TextOutput.SameAsInput(input, bytes))
        {
            return TextConversionResult.Nothing(ansi
                ? "Já está em ANSI (Windows-1252) com fim de linha do Windows; nada foi criado."
                : "Já está em UTF-8 com BOM e fim de linha do Windows; nada foi criado.");
        }

        var output = TextOutput.Reserve(input, ansi ? "_ansi" : "_utf8", ".txt", options.OutputDirectory);
        await TextOutput.WriteAsync(output, bytes, ct).ConfigureAwait(false);
        progress?.Report(1);
        return new TextConversionResult([output], replaced == 0 ? null : ReplacedNote(replaced));
    }

    internal static string ReplacedNote(int replaced) => replaced == 1
        ? "1 caractere não existe no Windows-1252 e virou \"?\"."
        : $"{replaced:N0} caracteres não existem no Windows-1252 e viraram \"?\".";

    /// <summary>UTF-8 com BOM e CRLF.</summary>
    public static byte[] ToUtf8(string text)
    {
        var body = Utf8Bom.GetBytes(TextOps.ToWindows(TextOps.Normalize(text.TrimStart('\uFEFF'))));
        return [.. Utf8Bom.GetPreamble(), .. body];
    }

    /// <summary>Windows-1252 com CRLF; o que não existir nele (emoji, letras gregas, "≥"...) vira "?" e é contado.</summary>
    public static (byte[] Bytes, int Replaced) ToAnsi(string text)
    {
        var fallback = new CountingFallback();
        // Fallback explícito: sem ele o .NET faria "best fit" (ex.: "ā" → "a") sem avisar.
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252, fallback, DecoderFallback.ReplacementFallback)
                       ?? throw new ConversionException("A codificação Windows-1252 não está disponível.");
        var source = TextOps.ToWindows(TextOps.Normalize(text.TrimStart('\uFEFF')));
        // Uma passada só: Encoding.GetBytes(string) contaria os bytes antes (e chamaria o fallback duas vezes).
        var buffer = new byte[encoding.GetMaxByteCount(source.Length)];
        var length = encoding.GetBytes(source, 0, source.Length, buffer, 0);
        return (buffer[..length], fallback.Count);
    }

    /// <summary>Troca cada caractere sem equivalente por "?" (um par substituto, como um emoji, conta como um).</summary>
    private sealed class CountingFallback : EncoderFallback
    {
        public int Count;

        public override int MaxCharCount => 1;

        public override EncoderFallbackBuffer CreateFallbackBuffer() => new Buffer(this);

        private sealed class Buffer(CountingFallback owner) : EncoderFallbackBuffer
        {
            private bool _pending;

            public override int Remaining => _pending ? 1 : 0;

            public override bool Fallback(char charUnknown, int index) => Take();

            public override bool Fallback(char charUnknownHigh, char charUnknownLow, int index) => Take();

            private bool Take()
            {
                owner.Count++;
                _pending = true;
                return true;
            }

            public override char GetNextChar()
            {
                if (!_pending) return '\0';
                _pending = false;
                return '?';
            }

            public override bool MovePrevious()
            {
                if (_pending) return false;
                _pending = true;
                return true;
            }

            public override void Reset() => _pending = false;
        }
    }
}
