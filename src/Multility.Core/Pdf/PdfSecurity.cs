using System.Security.Cryptography;
using Multility.Core.External;

namespace Multility.Core.Pdf;

/// <summary>Como o PDF está protegido.</summary>
public enum PdfProtection
{
    /// <summary>Sem criptografia.</summary>
    None,
    /// <summary>Abre sem senha, mas tem restrições (imprimir, copiar...) definidas por uma senha de dono.</summary>
    RestrictionsOnly,
    /// <summary>Pede senha para abrir.</summary>
    OpenPassword,
}

/// <summary>
/// Senha em PDF com o QPDF (AES-256). As senhas vão por arquivo temporário, não pela linha de comando, e o QPDF trabalha
/// numa pasta temporária com nomes só ASCII (veja <see cref="ToolWorkspace"/>).
/// </summary>
public static class PdfSecurity
{
    public const string MissingMessage = "QPDF não encontrado. Mantenha a pasta \"qpdf\" ao lado do Multility.exe.";

    public static string? LocateQpdf() =>
        ExternalTool.Locate("MULTILITY_QPDF", "qpdf", OperatingSystem.IsWindows() ? "qpdf.exe" : "qpdf");

    private static string Qpdf() => LocateQpdf() ?? throw new ConversionException(MissingMessage);

    /// <summary>true se o PDF está criptografado (com ou sem senha de abertura).</summary>
    public static async Task<bool> IsEncryptedAsync(string input, CancellationToken ct = default) =>
        await ProtectionAsync(input, ct).ConfigureAwait(false) != PdfProtection.None;

    /// <summary>Diz se o PDF pede senha para abrir, só tem restrições ou não tem proteção.</summary>
    public static async Task<PdfProtection> ProtectionAsync(string input, CancellationToken ct = default)
    {
        using var ws = ToolWorkspace.Create();
        var name = await ws.CopyInputAsync(input, ct).ConfigureAwait(false);
        return await ProtectionAsync(ws, name, Path.GetFileName(input), ct).ConfigureAwait(false);
    }

    internal static async Task<PdfProtection> ProtectionAsync(ToolWorkspace ws, string name, string displayName,
        CancellationToken ct)
    {
        // --requires-password: 0 = pede senha; 2 = sem criptografia; 3 = criptografado, mas abre sem senha.
        var r = await ExternalTool.RunAsync(Qpdf(), ["--requires-password", name], ct, ws.Options).ConfigureAwait(false);
        return r.ExitCode switch
        {
            0 => PdfProtection.OpenPassword,
            3 => PdfProtection.RestrictionsOnly,
            _ when HasFatalError(r.Error) => throw Damaged(displayName),
            _ => PdfProtection.None,
        };
    }

    /// <summary>
    /// Protege com senha de abertura. As permissões valem para quem abre com essa senha;
    /// a senha de dono, que libera tudo, é aleatória e não é mostrada.
    /// </summary>
    public static async Task ProtectAsync(string input, string output, string password, bool allowPrint, bool allowCopy,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(password)) throw new ConversionException("Digite uma senha.");
        var qpdf = Qpdf();
        using var ws = ToolWorkspace.Create();
        var name = await ws.CopyInputAsync(input, ct).ConfigureAwait(false);
        // Só restrições (sem senha de abertura) não impedem: o QPDF abre e a proteção nova substitui a antiga.
        if (await ProtectionAsync(ws, name, Path.GetFileName(input), ct).ConfigureAwait(false) == PdfProtection.OpenPassword)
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
        args.AddRange(["--", name, ToolWorkspace.OutputName]);
        await RunWithArgFileAsync(qpdf, ws, args, Path.GetFileName(input), ct).ConfigureAwait(false);
        ToolWorkspace.Deliver(ws.PathOf(ToolWorkspace.OutputName), output);
    }

    /// <summary>
    /// Remove a proteção de um PDF. Se ele pede senha para abrir, é preciso a senha certa; se só tem restrições
    /// (não imprimir, não copiar), a senha pode ficar em branco.
    /// </summary>
    public static async Task UnlockAsync(string input, string output, string password, CancellationToken ct = default)
    {
        var qpdf = Qpdf();
        using var ws = ToolWorkspace.Create();
        var name = await ws.CopyInputAsync(input, ct).ConfigureAwait(false);
        var protection = await ProtectionAsync(ws, name, Path.GetFileName(input), ct).ConfigureAwait(false);
        if (protection == PdfProtection.None) throw new ConversionException("Este PDF não tem senha.");
        if (protection == PdfProtection.OpenPassword && string.IsNullOrEmpty(password))
        {
            throw new ConversionException("Este PDF pede senha para abrir. Digite a senha.");
        }

        await RunWithArgFileAsync(qpdf, ws, ["--password=" + password, "--decrypt", name, ToolWorkspace.OutputName],
            Path.GetFileName(input), ct, wrongPassword: "Senha incorreta.").ConfigureAwait(false);
        ToolWorkspace.Deliver(ws.PathOf(ToolWorkspace.OutputName), output);
    }

    private static async Task RunWithArgFileAsync(string qpdf, ToolWorkspace ws, IReadOnlyList<string> args, string displayName,
        CancellationToken ct, string? wrongPassword = null)
    {
        // "@arquivo": o QPDF lê um argumento por linha. Assim a senha não aparece na lista de processos.
        // O arquivo fica na pasta temporária, que é apagada ao fim (inclusive se cancelar).
        const string argFile = "argumentos.txt";
        await File.WriteAllLinesAsync(ws.PathOf(argFile), args, new System.Text.UTF8Encoding(false), ct).ConfigureAwait(false);
        var r = await ExternalTool.RunAsync(qpdf, ["@" + argFile], ct, ws.Options).ConfigureAwait(false);
        ToolWorkspace.TryDelete(ws.PathOf(argFile));
        var produced = File.Exists(ws.PathOf(ToolWorkspace.OutputName));
        // 0 = ok; 3 = ok com avisos (PDF levemente danificado, por exemplo).
        if (r.ExitCode is (0 or 3) && produced) return;

        ToolWorkspace.TryDelete(ws.PathOf(ToolWorkspace.OutputName));
        if (wrongPassword is not null && r.Error.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConversionException(wrongPassword);
        }
        if (HasFatalError(r.Error)) throw Damaged(displayName);
        throw new ConversionException("QPDF falhou: " + LastLine(r.Error));
    }

    /// <summary>Linha "qpdf: ..." sem ser aviso: o QPDF não conseguiu ler o arquivo.</summary>
    private static bool HasFatalError(string stderr) =>
        stderr.Split('\n').Any(l => l.TrimStart().StartsWith("qpdf:", StringComparison.OrdinalIgnoreCase)
            && !l.Contains("succeeded with warnings", StringComparison.OrdinalIgnoreCase));

    internal static ConversionException Damaged(string displayName) =>
        new($"Não foi possível ler {displayName}: o arquivo está danificado ou não é um PDF.");

    internal static string LastLine(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? "erro desconhecido" : lines[^1];
    }
}
