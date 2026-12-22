using System.Security.Cryptography;
using Multility.Core.External;

namespace Multility.Core.Pdf;

/// <summary>Senha em PDF com o QPDF (AES-256). As senhas vão por arquivo temporário, não pela linha de comando.</summary>
public static class PdfSecurity
{
    public static string? LocateQpdf() =>
        ExternalTool.Locate("MULTILITY_QPDF", "qpdf", OperatingSystem.IsWindows() ? "qpdf.exe" : "qpdf");

    private static string Qpdf() => LocateQpdf()
        ?? throw new ConversionException("QPDF não encontrado. Mantenha a pasta \"qpdf\" ao lado do Multility.exe.");

    /// <summary>true se o PDF está criptografado (com ou sem senha de abertura).</summary>
    public static async Task<bool> IsEncryptedAsync(string input, CancellationToken ct = default)
    {
        var r = await ExternalTool.RunAsync(Qpdf(), ["--is-encrypted", input], ct).ConfigureAwait(false);
        return r.ExitCode == 0;
    }

    /// <summary>
    /// Protege com senha de abertura. As permissões valem para quem abre com essa senha;
    /// a senha de dono, que libera tudo, é aleatória e não é mostrada.
    /// </summary>
    public static async Task ProtectAsync(string input, string output, string password, bool allowPrint, bool allowCopy,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(password)) throw new ConversionException("Digite uma senha.");
        if (await IsEncryptedAsync(input, ct).ConfigureAwait(false))
        {
            throw new ConversionException("Este PDF já tem senha. Desbloqueie antes de proteger de novo.");
        }

        var owner = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        List<string> args =
        [
            "--encrypt",
            "--user-password=" + password,
            "--owner-password=" + owner,
            "--bits=256",
        ];
        if (!allowPrint) args.Add("--print=none");
        if (!allowCopy) args.Add("--extract=n");
        args.AddRange(["--", input, output]);
        await RunWithArgFileAsync(args, output, ct).ConfigureAwait(false);
    }

    /// <summary>Remove a senha de um PDF cuja senha você conhece.</summary>
    public static async Task UnlockAsync(string input, string output, string password, CancellationToken ct = default)
    {
        if (!await IsEncryptedAsync(input, ct).ConfigureAwait(false))
        {
            throw new ConversionException("Este PDF não tem senha.");
        }
        await RunWithArgFileAsync(["--password=" + password, "--decrypt", input, output], output, ct,
            wrongPassword: "Senha incorreta.").ConfigureAwait(false);
    }

    private static async Task RunWithArgFileAsync(IReadOnlyList<string> args, string output, CancellationToken ct,
        string? wrongPassword = null)
    {
        // "@arquivo": o QPDF lê um argumento por linha. Assim a senha não aparece na lista de processos.
        var argFile = Path.Combine(Path.GetTempPath(), "multility-" + Guid.NewGuid().ToString("N") + ".args");
        var temp = output + ".tmp";
        try
        {
            await File.WriteAllLinesAsync(argFile, args.Select(a => a == output ? temp : a), ct).ConfigureAwait(false);
            var r = await ExternalTool.RunAsync(Qpdf(), ["@" + argFile], ct).ConfigureAwait(false);
            // 0 = ok; 3 = ok com avisos (PDF levemente danificado, por exemplo).
            if (r.ExitCode is not (0 or 3) || !File.Exists(temp))
            {
                if (wrongPassword is not null && r.Error.Contains("password", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ConversionException(wrongPassword);
                }
                throw new ConversionException("QPDF falhou: " + LastLine(r.Error));
            }
            File.Move(temp, output, overwrite: false);
        }
        finally
        {
            TryDelete(argFile);
            TryDelete(temp);
        }
    }

    internal static string LastLine(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? "erro desconhecido" : lines[^1];
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
