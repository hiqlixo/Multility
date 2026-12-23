using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Multility.Core.External;

/// <summary>Programas de linha de comando embutidos ao lado do Multility (QPDF, Ghostscript...).</summary>
public static class ExternalTool
{
    /// <summary>
    /// Pastas do app: a do executável (no pacote single-file, onde ficam as subpastas ffmpeg, qpdf...) e a dos
    /// assemblies (em desenvolvimento e nos testes). Normalmente são a mesma.
    /// </summary>
    public static IReadOnlyList<string> AppDirectories()
    {
        var dirs = new List<string>();
        if (Environment.ProcessPath is { } exe && Path.GetDirectoryName(exe) is { Length: > 0 } exeDir) dirs.Add(exeDir);
        var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (baseDir.Length > 0 && !dirs.Contains(baseDir, StringComparer.OrdinalIgnoreCase)) dirs.Insert(0, baseDir);
        return dirs;
    }

    /// <summary>
    /// Procura, nesta ordem: variável de ambiente, subpasta ao lado do app, ao lado do app e PATH.
    /// </summary>
    public static string? Locate(string envVar, string subfolder, params string[] names)
    {
        var env = Environment.GetEnvironmentVariable(envVar);
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;

        var dirs = new List<string>();
        foreach (var appDir in AppDirectories())
        {
            dirs.AddRange([Path.Combine(appDir, subfolder), Path.Combine(appDir, subfolder, "bin"), appDir]);
        }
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

    /// <summary>Proxy que não existe (porta "discard" da própria máquina).</summary>
    public const string DeadProxy = "http://127.0.0.1:9";

    /// <summary>
    /// O Multility não usa a internet, e os programas que ele chama também não podem: se algum tentar (o Tesseract traz a
    /// libcurl e o FFmpeg sabe abrir endereços), a conexão vai para um proxy morto e falha ali mesmo.
    /// </summary>
    public static void BlockNetwork(ProcessStartInfo psi)
    {
        // No Linux (testes) as variáveis diferenciam maiúsculas; no Windows as duas grafias são a mesma variável.
        foreach (var name in new[] { "http_proxy", "https_proxy", "ftp_proxy", "all_proxy" })
        {
            psi.Environment.Remove(name.ToUpperInvariant());
            psi.Environment[name] = DeadProxy;
        }
        psi.Environment.Remove("no_proxy");
        psi.Environment.Remove("NO_PROXY");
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

    /// <summary>
    /// Executa sem janela e devolve código de saída e o fim das saídas. Cancelar mata o processo.
    /// As saídas são lidas como UTF-8: FFmpeg, QPDF, Ghostscript e Tesseract escrevem UTF-8 também no Windows
    /// (nomes com acento saem certos; a página de código OEM do console não se aplica, pois não há console).
    /// </summary>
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
        BlockNetwork(psi);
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
        // Exceção num destes callbacks (outra thread) derrubaria o app inteiro: o acompanhamento é opcional.
        void Notify(string line)
        {
            if (onLine is null) return;
            try { onLine(line); }
            catch (Exception) { /* progresso não é essencial */ }
        }
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stdout) Append(stdout, e.Data);
            Notify(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stderr) Append(stderr, e.Data);
            Notify(e.Data);
        };

        try
        {
            if (!process.Start()) throw new ConversionException($"Não foi possível iniciar {Path.GetFileName(exe)}.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new ConversionException($"Não foi possível iniciar {Path.GetFileName(exe)}: {ex.Message}", ex);
        }
        Track(process);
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

    /// <summary>
    /// Amarra o processo ao Multility (Windows): se o app fechar ou travar no meio de um trabalho, o Windows encerra
    /// o processo junto, em vez de deixar um ffmpeg/gswin64c órfão segurando o arquivo. Chame logo depois de Start().
    /// </summary>
    public static void Track(Process process)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var job = KillOnCloseJob.Value;
            if (job != IntPtr.Zero) AssignProcessToJobObject(job, process.Handle);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or DllNotFoundException
                                       or EntryPointNotFoundException)
        {
            // Sem o Job Object o processo ainda é encerrado ao cancelar; só não morre junto se o app cair.
        }
    }

    // ---- Job Object do Windows com "matar ao fechar" ----

    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JobObjectLimitKillOnJobClose = 0x2000;

    /// <summary>Criado uma vez; o handle fica aberto até o processo do app terminar (aí o Windows fecha e mata os filhos).</summary>
    private static readonly Lazy<IntPtr> KillOnCloseJob = new(() =>
    {
        var job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) return IntPtr.Zero;
        var info = new JobObjectExtendedLimit { BasicLimitInformation = { LimitFlags = JobObjectLimitKillOnJobClose } };
        var size = Marshal.SizeOf<JobObjectExtendedLimit>();
        return SetInformationJobObject(job, JobObjectExtendedLimitInformation, ref info, (uint)size) ? job : IntPtr.Zero;
    });

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimit
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimit
    {
        public JobObjectBasicLimit BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref JobObjectExtendedLimit info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    /// <summary>Guarda só os últimos ~4 KB, suficientes para a mensagem de erro.</summary>
    private static void Append(StringBuilder sb, string line)
    {
        sb.AppendLine(line);
        if (sb.Length > 4096) sb.Remove(0, sb.Length - 4096);
    }
}
