using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Multility.Core;

namespace Multility.App.ViewModels;

/// <summary>Fim de um lote de conversões rápidas.</summary>
/// <param name="Done">Arquivos convertidos.</param>
/// <param name="Failed">Arquivos com erro.</param>
/// <param name="FirstOutput">Primeiro arquivo gerado, ou null.</param>
public sealed record QuickConvertResult(int Done, int Failed, string? FirstOutput);

/// <summary>
/// Conversões rápidas: arquivo + formato já escolhidos fora da janela (menu do botão direito do Explorer). Convertem na
/// hora, ao lado do original, sem mexer na fila nem nas escolhas da aba Conversor. A tela é só para acompanhar.
/// </summary>
public sealed class QuickConvertViewModel : Observable
{
    /// <summary>Itens guardados na tela; os mais antigos já terminados saem.</summary>
    private const int MaxJobs = 300;

    /// <summary>O Explorer entrega um arquivo por vez: espera os próximos antes de dar o lote por encerrado.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(800);

    private readonly List<JobViewModel> _batch = [];
    private CancellationTokenSource _cts = new();
    private int _active;
    private int _wave;

    public QuickConvertViewModel()
    {
        CancelCommand = new RelayCommand(_ => _cts.Cancel(), _ => IsBusy);
        ClearCommand = new RelayCommand(_ =>
        {
            foreach (var job in Jobs.Where(j => j.IsFinished).ToList()) Jobs.Remove(job);
            RaiseQueue();
        }, _ => Jobs.Any(j => j.IsFinished));
        RemoveCommand = new RelayCommand(p =>
        {
            if (p is not JobViewModel { IsFinished: true } job) return;
            Jobs.Remove(job);
            RaiseQueue();
        }, p => p is JobViewModel { IsFinished: true });
        RevealCommand = new RelayCommand(p => ExplorerWindow.Reveal((p as JobViewModel)?.OutputPath));
    }

    /// <summary>Mais recentes primeiro.</summary>
    public ObservableCollection<JobViewModel> Jobs { get; } = [];

    public bool HasJobs => Jobs.Count > 0;
    public bool IsBusy => _active > 0;
    public string QueueTitle => Jobs.Count == 1 ? "1 arquivo" : $"{Jobs.Count} arquivos";

    public RelayCommand CancelCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand RevealCommand { get; }

    /// <summary>Todas as conversões pendentes terminaram (várias chamadas seguidas contam como um lote só).</summary>
    public event EventHandler<IReadOnlyList<JobViewModel>>? Completed;

    /// <summary>
    /// Converte já, ao lado do original e sem abrir a janela. Com tipos misturados, o formato vale para os arquivos que o
    /// aceitam; os demais, e os que já estão nele, ficam de fora. Chamar na thread da interface.
    /// </summary>
    /// <returns>Termina com o fim destes arquivos.</returns>
    public async Task<QuickConvertResult> ConvertNow(IEnumerable<string> paths, string formatId)
    {
        if (AutoConvert.FindFormat(formatId) is not { } format) return new(0, 0, null);

        var (files, _) = InputFiles.Expand(paths, AutoConvert.IsSupported);
        var jobs = new List<JobViewModel>();
        foreach (var file in files.Where(f => AutoConvert.CanConvert(AutoConvert.Detect(f), format)))
        {
            // O mesmo arquivo para o mesmo formato, ainda em andamento (duplo clique): uma vez só.
            if (Jobs.Any(j => !j.IsFinished && j.Target == format.Label && j.Path.Equals(file, StringComparison.OrdinalIgnoreCase))) continue;
            var job = new JobViewModel(file, supported: true) { Target = format.Label };
            if (AutoConvert.IsAlreadyIn(file, format.Id))
            {
                job.State = JobState.Skipped;
                job.Status = $"Já é {format.Label}";
            }
            Jobs.Insert(0, job);
            jobs.Add(job);
        }
        TrimFinished();
        if (jobs.Count == 0) return new(0, 0, null);

        _batch.AddRange(jobs);
        _wave++;
        _active++;
        RaiseQueue();
        var options = new ConversionOptions();
        var ct = _cts.Token;
        try
        {
            await Task.WhenAll(jobs.Where(j => !j.IsFinished).Select(j => JobConverter.RunAsync(j, format, options, ct)));
        }
        finally
        {
            _active--;
            if (_active == 0 && _cts.IsCancellationRequested)
            {
                _cts.Dispose();
                _cts = new CancellationTokenSource();
            }
            RaiseQueue();
            if (_active == 0) _ = FinishBatchAsync(_wave);
        }
        return new(jobs.Count(j => j.State == JobState.Done), jobs.Count(j => j.State == JobState.Failed),
            jobs.FirstOrDefault(j => j.State == JobState.Done)?.OutputPath);
    }

    private async Task FinishBatchAsync(int wave)
    {
        await Task.Delay(SettleTime);
        if (_active > 0 || wave != _wave || _batch.Count == 0) return; // chegou mais: o último avisa por todos
        var finished = _batch.ToList();
        _batch.Clear();
        Completed?.Invoke(this, finished);
    }

    private void TrimFinished()
    {
        for (var i = Jobs.Count - 1; i >= 0 && Jobs.Count > MaxJobs; i--)
        {
            if (Jobs[i].IsFinished && !_batch.Contains(Jobs[i])) Jobs.RemoveAt(i);
        }
    }

    private void RaiseQueue()
    {
        Raise(nameof(HasJobs));
        Raise(nameof(IsBusy));
        Raise(nameof(QueueTitle));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Texto do aviso ao fim do lote; null se não há o que avisar (tudo cancelado pelo usuário).</summary>
    public static string? Describe(IReadOnlyList<JobViewModel> jobs)
    {
        var done = jobs.Where(j => j.State == JobState.Done).ToList();
        var failed = jobs.Where(j => j.State == JobState.Failed).ToList();
        var skipped = jobs.Where(j => j.State == JobState.Skipped).ToList();
        if (done.Count == 0 && failed.Count == 0)
        {
            return skipped.Count switch
            {
                0 => null,
                1 => $"{skipped[0].Name}: {skipped[0].Status.ToLowerInvariant()}. Nada foi criado.",
                _ => "Nada a converter: os arquivos já estão nesse formato.",
            };
        }
        if (failed.Count == 0)
        {
            return done.Count == 1
                ? $"{System.IO.Path.GetFileName(done[0].OutputPath)} salvo na mesma pasta."
                : $"{done.Count} arquivos convertidos, na mesma pasta dos originais.";
        }
        return done.Count == 0 && failed.Count == 1
            ? $"Não foi possível converter {failed[0].Name}. Clique para ver o motivo."
            : $"{done.Count} convertido(s), {failed.Count} com erro. Clique para ver.";
    }
}
