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

namespace Multility.App.ViewModels;

public sealed class CategoryOption(MediaKind kind, string label)
{
    public MediaKind Kind { get; } = kind;
    public string Label { get; } = label;
}

public sealed class ConverterViewModel : Observable, IDiagnosticInput
{
    private CategoryOption _category;
    private OutputFormat? _format;
    private int _quality = 80;
    private bool _stripMetadata = true;
    private bool _keepBesideOriginal = true;
    private string? _outputFolder;
    private bool _isBusy;
    private CancellationTokenSource? _cts;

    public ConverterViewModel()
    {
        Categories =
        [
            new CategoryOption(MediaKind.Image, "Imagem"),
            new CategoryOption(MediaKind.Audio, "Áudio"),
            new CategoryOption(MediaKind.Video, "Vídeo"),
        ];
        _category = Categories[0];
        _format = OutputFormats.FirstOrDefault();

        Jobs.CollectionChanged += (_, _) => RaiseSummary();

        ConvertCommand = new RelayCommand(async _ => await ConvertAllAsync(), _ => !IsBusy && Jobs.Any(j => j.Kind != MediaKind.Unknown));
        CancelCommand = new RelayCommand(_ => _cts?.Cancel(), _ => IsBusy);
        ClearCommand = new RelayCommand(_ => Jobs.Clear(), _ => !IsBusy && Jobs.Count > 0);
        RemoveCommand = new RelayCommand(p => { if (p is JobViewModel j && !IsBusy) Jobs.Remove(j); });
        RevealCommand = new RelayCommand(p =>
        {
            if (p is JobViewModel { OutputPath: { } path } && File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            }
        });
    }

    public ObservableCollection<JobViewModel> Jobs { get; } = [];

    public IReadOnlyList<CategoryOption> Categories { get; }

    public CategoryOption Category
    {
        get => _category;
        set
        {
            if (!Set(ref _category, value)) return;
            Raise(nameof(OutputFormats));
            Format = OutputFormats.FirstOrDefault();
            Raise(nameof(ShowQuality));
        }
    }

    public IReadOnlyList<OutputFormat> OutputFormats => Formats.ForCategory(Category.Kind);

    public OutputFormat? Format
    {
        get => _format;
        set
        {
            if (Set(ref _format, value)) Raise(nameof(ShowQuality));
        }
    }

    /// <summary>Formatos sem perda (PNG, WAV, FLAC...) e o GIF animado não usam o controle de qualidade.</summary>
    public bool ShowQuality => Format?.Id is not ("png" or "bmp" or "tiff" or "ico" or "wav" or "flac" or "gif" or "gif-anim");

    public int Quality { get => _quality; set => Set(ref _quality, Math.Clamp(value, 10, 100)); }

    public bool StripMetadata { get => _stripMetadata; set => Set(ref _stripMetadata, value); }

    public bool KeepBesideOriginal
    {
        get => _keepBesideOriginal;
        set
        {
            if (Set(ref _keepBesideOriginal, value)) Raise(nameof(OutputFolderText));
        }
    }

    public string? OutputFolder
    {
        get => _outputFolder;
        set
        {
            if (Set(ref _outputFolder, value)) Raise(nameof(OutputFolderText));
        }
    }

    public string OutputFolderText => KeepBesideOriginal || string.IsNullOrEmpty(OutputFolder)
        ? "Ao lado do original"
        : OutputFolder!;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            Raise(nameof(ConvertLabel));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string QueueTitle => Jobs.Count == 1 ? "Fila · 1 arquivo" : $"Fila · {Jobs.Count} arquivos";

    public string Summary
    {
        get
        {
            var total = Jobs.Sum(j => j.InputBytes);
            var done = Jobs.Where(j => j.State == JobState.Done).ToList();
            if (done.Count == 0) return Jobs.Count == 0 ? "" : $"Total: {ConversionService.FormatSize(total)}";
            var before = done.Sum(j => j.InputBytes);
            var after = done.Sum(j => j.OutputPath is { } p && File.Exists(p) ? new FileInfo(p).Length : 0);
            return $"Convertidos: {ConversionService.FormatSize(before)} → {ConversionService.FormatSize(after)}";
        }
    }

    public string ConvertLabel
    {
        get
        {
            if (IsBusy) return "Convertendo…";
            var n = Jobs.Count(j => j.Kind != MediaKind.Unknown);
            return n switch { 0 => "Converter", 1 => "Converter 1 arquivo", _ => $"Converter {n} arquivos" };
        }
    }

    public bool HasJobs => Jobs.Count > 0;

    public RelayCommand ConvertCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand RevealCommand { get; }

    /// <summary>
    /// Se true, a categoria de saída acompanha o tipo dos arquivos adicionados.
    /// Ferramentas com destino fixo (ex.: Extrair áudio) desligam isso.
    /// </summary>
    public bool AutoSelectCategory { get; set; } = true;

    /// <summary>Prepara o conversor para uma ferramenta do painel.</summary>
    public void Configure(MediaKind category, string? formatId, bool autoSelectCategory)
    {
        if (IsBusy) return;
        AutoSelectCategory = autoSelectCategory;
        Category = Categories.First(c => c.Kind == category);
        if (formatId is not null)
        {
            Format = OutputFormats.FirstOrDefault(f => f.Id == formatId) ?? Format;
        }
    }

    public void AddPaths(IEnumerable<string> paths)
    {
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                // Pastas protegidas (ex.: "Configurações locais") são puladas em vez de derrubar o app.
                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
                files.AddRange(Directory.EnumerateFiles(p, "*", options).Where(f => Formats.KindOf(f) != MediaKind.Unknown));
            }
            else if (File.Exists(p))
            {
                files.Add(p);
            }
        }

        var existing = new HashSet<string>(Jobs.Select(j => j.Path), StringComparer.OrdinalIgnoreCase);
        var added = files.Where(existing.Add).Select(f => new JobViewModel(f)).ToList();
        foreach (var job in added) Jobs.Add(job);

        // Seleciona automaticamente a categoria do tipo mais comum entre os arquivos novos.
        var dominant = added.Where(j => j.Kind != MediaKind.Unknown)
            .GroupBy(j => j.Kind).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
        if (AutoSelectCategory && dominant is { } kind && !IsBusy)
        {
            Category = Categories.First(c => c.Kind == kind);
        }
    }

    private async Task ConvertAllAsync()
    {
        if (Format is null) return;
        var format = Format;
        var options = new ConversionOptions
        {
            Quality = Quality,
            StripMetadata = StripMetadata,
            OutputDirectory = KeepBesideOriginal ? null : OutputFolder,
        };

        var jobs = Jobs.Where(j => j.Kind != MediaKind.Unknown).ToList();
        foreach (var job in jobs) job.Reset();

        IsBusy = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        // Imagens em paralelo (no máximo 4: uma foto de 50 MP ocupa 200 MB e o ImageMagick já usa vários núcleos);
        // áudio e vídeo (o FFmpeg também usa vários núcleos) dois por vez.
        var parallel = format.Kind == MediaKind.Image ? Math.Clamp(Environment.ProcessorCount / 2, 2, 4) : 2;
        using var gate = new SemaphoreSlim(parallel);

        var tasks = jobs.Select(async job =>
        {
            if (!format.CanConvert(job.Kind))
            {
                job.State = JobState.Skipped;
                job.Status = $"Ignorado ({ConversionService.Describe(job.Kind)})";
                return;
            }

            await gate.WaitAsync(ct).ConfigureAwait(true);
            try
            {
                ct.ThrowIfCancellationRequested();
                job.State = JobState.Running;
                job.Status = "Convertendo…";
                var progress = new Progress<double>(v =>
                {
                    job.Progress = v * 100;
                    job.Status = $"{v:P0}";
                });
                var result = await ConversionService.ConvertAsync(job.Path, format, options, progress, ct).ConfigureAwait(true);
                job.OutputPath = result.OutputPath;
                job.Progress = 100;
                job.State = JobState.Done;
                job.Status = "Concluído";
                job.SizeText = $"{ConversionService.FormatSize(result.InputBytes)} → {ConversionService.FormatSize(result.OutputBytes)}";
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
                job.Error = ex is ConversionException ? ex.Message : "Erro inesperado: " + ex.Message;
            }
            finally
            {
                gate.Release();
            }
        }).ToList();

        try
        {
            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException)
        {
            foreach (var job in jobs.Where(j => j.State == JobState.Pending))
            {
                job.State = JobState.Canceled;
                job.Status = "Cancelado";
            }
        }
        finally
        {
            IsBusy = false;
            _cts.Dispose();
            _cts = null;
            RaiseSummary();
        }

        var done = jobs.Count(j => j.State == JobState.Done);
        var failed = jobs.Count(j => j.State == JobState.Failed);
        Completed?.Invoke(this, (done, failed));
    }

    /// <summary>Disparado ao fim de um lote: (concluídos, com erro).</summary>
    public event EventHandler<(int Done, int Failed)>? Completed;

    private void RaiseSummary()
    {
        Raise(nameof(QueueTitle));
        Raise(nameof(Summary));
        Raise(nameof(ConvertLabel));
        Raise(nameof(HasJobs));
        // O RelayCommand só reavalia o CanExecute em eventos de teclado/mouse: sem isto o botão
        // continuava apagado depois de terminar (ou de os arquivos chegarem pela linha de comando).
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Captura (--diag): --mode= escolhe o formato pelo id (ex.: webp, mp3) e --run converte.</summary>
    public void ApplyDiagnostic(string? text, string? mode, bool run)
    {
        if (mode is not null && Formats.All.FirstOrDefault(f => f.Id.Equals(mode, StringComparison.OrdinalIgnoreCase)) is { } format)
        {
            Category = Categories.First(c => c.Kind == format.Kind);
            Format = OutputFormats.FirstOrDefault(f => f.Id == format.Id) ?? Format;
        }
        if (run && ConvertCommand.CanExecute(null)) ConvertCommand.Execute(null);
    }
}
