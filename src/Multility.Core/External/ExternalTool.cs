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

    /// <summary>Ajustes opcionais da execução.</summary>
    public sealed record RunOptions
    {
        /// <summary>Pasta de trabalho do processo (nulo = a atual).</summary>
        public string? WorkingDirectory { get; init; }
        /// <summary>Chamado a cada linha das saídas padrão e de erro (em outra thread), para acompanhar o progresso.</summary>
        public Action<string>? OnLine { get; init; }
        /// <summary>Variáveis de ambiente do processo; valor nulo remove a variável.</summary>
        public IReadOnlyDictionary<string, string?>? Environment { get; init; }
    }

    /// <summary>Executa sem janela e devolve código de saída e o fim das saídas. Cancelar mata o processo.</summary>
    public static async Task<Result> RunAsync(string exe, IEnumerable<string> args, CancellationToken ct = default,
        RunOptions? options = null)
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
        if (options?.WorkingDirectory is { } wd) psi.WorkingDirectory = wd;
        if (options?.Environment is { } env)
        {
            foreach (var (name, value) in env)
            {
                if (value is null) psi.Environment.Remove(name);
                else psi.Environment[name] = value;
            }
        }
        var onLine = options?.OnLine;

        using var process = new Process { StartInfo = psi };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stdout) Append(stdout, e.Data);
            onLine?.Invoke(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stderr) Append(stderr, e.Data);
            onLine?.Invoke(e.Data);
        };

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
            // No Windows o arquivo de saída só é liberado quando o processo termina de fato.
            try { process.WaitForExit(5000); } catch { /* já terminou */ }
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
