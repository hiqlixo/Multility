using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Multility.Core;
using Multility.Core.Tools;

namespace Multility.App.ViewModels;

/// <summary>Opção de lista (segmentos e chips) com rótulo para a tela e valor para o motor.</summary>
public sealed record Choice<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

/// <summary>
/// Base das ferramentas que processam uma fila de arquivos: fila (com ordem, quando juntam tudo num arquivo),
/// progresso, cancelar, resultado e saída ao lado do original. As subclasses trazem as opções e o motor.
/// </summary>
public abstract class FileToolViewModel : Observable
{
    private ToolInfo _tool;
    private bool _isBusy;
    private CancellationTokenSource? _cts;
    private string? _resultPath;
    private string _resultText = "";
    private bool _resultIsError;

    protected FileToolViewModel(ToolInfo initial)
    {
        _tool = initial;
        Jobs.CollectionChanged += (_, _) => RaiseQueue();

        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsBusy && Jobs.Any(j => j.IsSupported) && CanRunOptions);
        CancelCommand = new RelayCommand(_ => _cts?.Cancel(), _ => IsBusy);
        ClearCommand = new RelayCommand(_ => { Jobs.Clear(); ClearResult(); }, _ => !IsBusy && Jobs.Count > 0);
        RemoveCommand = new RelayCommand(p => { if (p is JobViewModel j && !IsBusy) Jobs.Remove(j); });
        MoveUpCommand = new RelayCommand(p => Move(p as JobViewModel, -1));
        MoveDownCommand = new RelayCommand(p => Move(p as JobViewModel, +1));
        RevealCommand = new RelayCommand(p => Reveal(p switch
        {
            JobViewModel j => j.OutputPath,
            string s => s,
            _ => ResultPath,
        }));
    }

    // ---- Para as subclasses ----

    public abstract bool IsCombined { get; }

    /// <summary>Verbo do botão principal ("Juntar", "Comprimir"...).</summary>
    protected abstract string Verb { get; }

    /// <summary>Nome do tipo na fila, no singular e no plural ("PDF"/"PDFs").</summary>
    protected abstract (string One, string Many) Noun { get; }

    /// <summary>Opções válidas para rodar (ex.: senhas conferem).</summary>
    protected virtual bool CanRunOptions => true;

    protected abstract Task<IReadOnlyList<string>> RunCombinedAsync(IReadOnlyList<string> inputs, IProgress<double> progress,
        CancellationToken ct);

    /// <summary>Lista vazia = nada a fazer (o item fica como <see cref="SkippedStatus"/>).</summary>
    protected abstract Task<IReadOnlyList<string>> RunOneAsync(string input, IProgress<double> progress, CancellationToken ct);

    protected virtual string SkippedStatus => "Já otimizado";
    protected virtual string SkippedDetail => "Não deixaria o arquivo menor; nada foi criado.";

    /// <summary>Texto de tamanho do item concluído com uma saída.</summary>
    protected virtual string DescribeSize(long inputBytes, long outputBytes) =>
        $"{ConversionService.FormatSize(inputBytes)} → {ConversionService.FormatSize(outputBytes)}";

    /// <summary>Chamado ao trocar de ferramenta, depois de refazer a fila.</summary>
    protected virtual void OnConfigured() { }

    // ---- Ferramenta ----

    public ToolInfo Tool => _tool;

    /// <summary>Prepara a tela para outra ferramenta. A fila é mantida se os arquivos servirem.</summary>
    public void Configure(ToolInfo tool)
    {
        if (IsBusy) return;
        _tool = tool;
        var keep = Jobs.Where(j => Accepts(j.Path)).Select(j => j.Path).ToList();
        Jobs.Clear();
        AddPaths(keep);
        ClearResult();
        OnConfigured();
        Raise(string.Empty); // quase todas as propriedades dependem da ferramenta
    }

    public virtual string QueueHint => IsCombined
        ? "Na ordem da lista. Use as setas para reordenar."
        : "Cada arquivo da fila é processado separadamente.";

    /// <summary>Convite da área de soltar.</summary>
    public virtual string DropHint => $"Solte {Noun.Many} aqui";

    public abstract string BrowseFilter { get; }

    // ---- Fila ----

    public ObservableCollection<JobViewModel> Jobs { get; } = [];
    public bool HasJobs => Jobs.Count > 0;
    public string QueueTitle => Jobs.Count == 1 ? "Fila · 1 arquivo" : $"Fila · {Jobs.Count} arquivos";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            Raise(nameof(RunLabel));
            // Sem isto o WPF só reavalia os botões no próximo clique/tecla: o botão principal e o "Limpar"
            // ficavam apagados depois de concluir.
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string RunLabel
    {
        get
        {
            if (IsBusy) return "Processando…";
            var n = Jobs.Count(j => j.IsSupported);
            if (IsCombined) return n < 2 ? Verb : $"{Verb} {n} arquivos";
            return n switch { 0 => Verb, 1 => $"{Verb} · 1 {Noun.One}", _ => $"{Verb} · {n} {Noun.Many}" };
        }
    }

    public string? ResultPath { get => _resultPath; private set { if (Set(ref _resultPath, value)) Raise(nameof(HasResultPath)); } }
    public bool HasResultPath => ResultPath is not null;
    public string ResultText { get => _resultText; private set { if (Set(ref _resultText, value)) Raise(nameof(HasResult)); } }
    public bool HasResult => ResultText.Length > 0;
    public bool ResultIsError { get => _resultIsError; private set => Set(ref _resultIsError, value); }

    public RelayCommand RunCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand MoveUpCommand { get; }
    public RelayCommand MoveDownCommand { get; }
    public RelayCommand RevealCommand { get; }

    /// <summary>Disparado ao fim: (concluídos, com erro).</summary>
    public event EventHandler<(int Done, int Failed)>? Completed;

    public bool Accepts(string path) => Tool.AcceptsKind(FileKinds.Detect(path));

    public void AddPaths(IEnumerable<string> paths)
    {
        if (IsBusy) return;
        var (files, truncated) = InputFiles.Expand(paths, Accepts, NaturalComparer.Instance);

        var existing = new HashSet<string>(Jobs.Select(j => j.Path), StringComparer.OrdinalIgnoreCase);
        foreach (var f in files.Where(existing.Add)) Jobs.Add(new JobViewModel(f, Accepts(f), $"Não é {Noun.One}"));
        ClearResult();
        if (truncated) ShowInfo($"Muitos arquivos: só os primeiros {InputFiles.DefaultMax:N0} entraram na fila.");
        else if (files.Count == 0) ShowInfo($"Nenhum arquivo compatível encontrado ({Noun.Many}).");
    }

    private void Move(JobViewModel? job, int delta)
    {
        if (job is null || IsBusy) return;
        var i = Jobs.IndexOf(job);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= Jobs.Count) return;
        Jobs.Move(i, j);
    }

    private async Task RunAsync()
    {
        var jobs = Jobs.Where(j => j.IsSupported).ToList();
        if (jobs.Count == 0) return;
        foreach (var job in jobs) job.Reset();
        ClearResult();

        IsBusy = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        int done = 0, failed = 0;
        try
        {
            // Um arquivo apagado ou movido depois de entrar na fila: avisa qual, em vez de um erro genérico.
            if (IsCombined && jobs.FirstOrDefault(j => !File.Exists(j.Path)) is { } missing)
            {
                missing.State = JobState.Failed;
                missing.Status = "Não encontrado";
                missing.Error = MissingText;
                ShowError($"{missing.Name}: {MissingText}");
                failed = 1;
            }
            else if (IsCombined)
            {
                foreach (var job in jobs) { job.State = JobState.Running; job.Status = "Processando…"; }
                var progress = new Progress<double>(v =>
                {
                    // Aviso atrasado, depois de terminar: não mexe mais no item.
                    foreach (var job in jobs) if (job.State == JobState.Running) job.Progress = v * 100;
                });
                try
                {
                    var outputs = await RunCombinedAsync(jobs.Select(j => j.Path).ToList(), progress, ct);
                    foreach (var job in jobs) { job.State = JobState.Done; job.Status = "Incluído"; job.Progress = 100; }
                    ShowResult(outputs);
                    done = 1;
                }
                catch (OperationCanceledException)
                {
                    foreach (var job in jobs) { job.State = JobState.Canceled; job.Status = "Cancelado"; }
                    ShowInfo("Cancelado.");
                }
                catch (Exception ex)
                {
                    foreach (var job in jobs) { job.State = JobState.Pending; job.Status = "Na fila"; job.Progress = 0; }
                    ShowError(Friendly(ex));
                    failed = 1;
                }
            }
            else
            {
                var all = new List<string>();
                var skipped = 0;
                foreach (var job in jobs)
                {
                    if (ct.IsCancellationRequested)
                    {
                        job.State = JobState.Canceled;
                        job.Status = "Cancelado";
                        continue;
                    }
                    if (!File.Exists(job.Path))
                    {
                        job.State = JobState.Failed;
                        job.Status = "Não encontrado";
                        job.Error = MissingText;
                        failed++;
                        continue;
                    }
                    job.State = JobState.Running;
                    job.Status = "Processando…";
                    var progress = new Progress<double>(v =>
                    {
                        if (job.State != JobState.Running) return; // atrasado: trocaria "Concluído" por "100%"
                        job.Progress = v * 100;
                        job.Status = $"{v:P0}";
                    });
                    try
                    {
                        var outputs = await RunOneAsync(job.Path, progress, ct);
                        job.Progress = 100;
                        if (outputs.Count == 0)
                        {
                            job.State = JobState.Skipped;
                            job.Status = SkippedStatus;
                            job.Error = SkippedDetail;
                            skipped++;
                            continue;
                        }
                        all.AddRange(outputs);
                        job.OutputPath = outputs[0];
                        job.State = JobState.Done;
                        job.Status = outputs.Count == 1 ? "Concluído" : $"{outputs.Count} arquivos";
                        job.SizeText = outputs.Count == 1
                            ? DescribeSize(job.InputBytes, new FileInfo(outputs[0]).Length)
                            : ConversionService.FormatSize(job.InputBytes);
                        done++;
                    }
                    catch (OperationCanceledException)
                    {
                        job.State = JobState.Canceled;
                        job.Status = "Cancelado";
                    }
                    catch (Exception ex)
                    {
                        job.State = JobState.Failed;
                        job.Status = "Erro";
                        job.Error = Friendly(ex);
                        failed++;
                    }
                }

                if (all.Count > 0)
                {
                    ShowResult(all);
                    if (failed > 0) ResultText += failed == 1 ? ". 1 arquivo com erro." : $". {failed} arquivos com erro.";
                }
                else if (failed > 0)
                {
                    var first = jobs.First(j => j.State == JobState.Failed);
                    // O motivo de cada um está no próprio item da fila.
                    ShowError(jobs.Count == 1 ? $"Não foi possível concluir {first.Name}." : (failed == 1 ? "1 arquivo com erro." : $"{failed} arquivos com erro.") + " O motivo aparece na fila.");
                }
                else if (skipped > 0) ShowInfo($"{SkippedStatus}: {SkippedDetail}");
                else if (ct.IsCancellationRequested) ShowInfo("Cancelado.");
            }
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            IsBusy = false;
            RaiseQueue();
        }

        Completed?.Invoke(this, (done, failed));
    }

    private void ShowResult(IReadOnlyList<string> outputs)
    {
        ResultIsError = false;
        ResultPath = outputs[0];
        var folder = Path.GetDirectoryName(outputs[0]);
        ResultText = outputs.Count == 1
            ? $"Pronto: {Path.GetFileName(outputs[0])} ({ConversionService.FormatSize(new FileInfo(outputs[0]).Length)})"
            : $"Pronto: {outputs.Count} arquivos em {Path.GetFileName(folder)}";
    }

    private void ShowInfo(string text)
    {
        ResultIsError = false;
        ResultPath = null;
        ResultText = text;
    }

    private void ShowError(string text)
    {
        ResultIsError = true;
        ResultPath = null;
        ResultText = text;
    }

    protected void ClearResult()
    {
        ResultIsError = false;
        ResultPath = null;
        ResultText = "";
    }

    private const string MissingText = "O arquivo não existe mais (foi movido, renomeado ou apagado). Remova-o da fila.";

    private static string Friendly(Exception ex) => FriendlyErrors.Describe(ex);

    private void Reveal(string? path)
    {
        if (path is null) return;
        if (!File.Exists(path))
        {
            ShowError("O arquivo de saída não existe mais (foi movido, renomeado ou apagado).");
            return;
        }
        if (!ExplorerWindow.Reveal(path)) ShowError("Não foi possível abrir o Explorador de Arquivos.");
    }

    private void RaiseQueue()
    {
        Raise(nameof(QueueTitle));
        Raise(nameof(HasJobs));
        Raise(nameof(RunLabel));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Ordena "foto 2" antes de "foto 10", como o Explorer.</summary>
    private sealed class NaturalComparer : IComparer<string>
    {
        public static readonly NaturalComparer Instance = new();

        [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int StrCmpLogicalW(string x, string y);

        public int Compare(string? x, string? y) => StrCmpLogicalW(x ?? "", y ?? "");
    }
}
