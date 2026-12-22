using System.Diagnostics;
using System.Text;

namespace Multility.Core.External;

/// <summary>Programas de linha de comando embutidos ao lado do Multility (QPDF, Ghostscript...).</summary>
public static class ExternalTool
{
    /// <summary>
    /// Procura, nesta ordem: variável de ambiente, subpasta ao lado do app, ao lado do app e PATH.
    /// </summary>
    public static string? Locate(string envVar, string subfolder, params string[] names)
    {
        var env = Environment.GetEnvironmentVariable(envVar);
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;

        var baseDir = AppContext.BaseDirectory;
        var dirs = new List<string> { Path.Combine(baseDir, subfolder), Path.Combine(baseDir, subfolder, "bin"), baseDir };
        dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(d => d.Trim()));

        foreach (var dir in dirs)
        {
            foreach (var name in names)
            {
                var candidate = Path.Combine(dir, name);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    public sealed record Result(int ExitCode, string Output, string Error);

    /// <summary>Executa sem janela e devolve código de saída e o fim das saídas. Cancelar mata o processo.</summary>
    public static async Task<Result> RunAsync(string exe, IEnumerable<string> args, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (stdout) Append(stdout, e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (stderr) Append(stderr, e.Data); };

        try
        {
            if (!process.Start()) throw new ConversionException($"Não foi possível iniciar {Path.GetFileName(exe)}.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new ConversionException($"Não foi possível iniciar {Path.GetFileName(exe)}: {ex.Message}", ex);
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* já terminou */ }
            throw;
        }

        string o, e;
        lock (stdout) o = stdout.ToString().Trim();
        lock (stderr) e = stderr.ToString().Trim();
        return new Result(process.ExitCode, o, e);
    }

    /// <summary>Guarda só os últimos ~4 KB, suficientes para a mensagem de erro.</summary>
    private static void Append(StringBuilder sb, string line)
    {
        sb.AppendLine(line);
        if (sb.Length > 4096) sb.Remove(0, sb.Length - 4096);
    }
}
