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

/// <summary>Grupo de chips de um bloco (ex.: no vídeo, "Vídeo" e "Só o áudio"). Só um formato do bloco fica marcado.</summary>
public sealed class FormatGroupViewModel : Observable
{
    private readonly ConvertBlockViewModel _block;
    private OutputFormat? _selected;

    public FormatGroupViewModel(ConvertBlockViewModel block, TargetGroup group, bool showLabel)
    {
        _block = block;
        Label = group.Label;
        Hint = group.Hint;
        Formats = group.Formats;
        ShowLabel = showLabel;
    }

    public string Label { get; }
    public string? Hint { get; }
    public bool HasHint => !string.IsNullOrEmpty(Hint);
    public bool ShowLabel { get; }
    public IReadOnlyList<OutputFormat> Formats { get; }

    public OutputFormat? Selected
    {
        get => _selected;
        set
        {
            // null chega quando o outro grupo do bloco foi marcado: não muda a escolha do bloco.
            if (Set(ref _selected, value) && value is not null) _block.Choose(value, byUser: true);
        }
    }

    internal void Sync(OutputFormat format)
    {
        var mine = Formats.Contains(format) ? format : null;
        if (!Equals(_selected, mine))
        {
            _selected = mine;
            Raise(nameof(Selected));
        }
    }
}

/// <summary>Bloco de opções de um tipo presente na fila: "Imagens · 3 arquivos → PNG, JPG, WebP…".</summary>
public sealed class ConvertBlockViewModel : Observable
{
    private readonly Action<ConvertBlockViewModel, bool> _changed;
    private OutputFormat _selected;
    private int _count;

    public ConvertBlockViewModel(SourceKind kind, int count, OutputFormat initial, Action<ConvertBlockViewModel, bool> changed)
    {
        Kind = kind;
        _count = count;
        _changed = changed;
        var groups = AutoConvert.GroupsFor(kind);
        Groups = groups.Select(g => new FormatGroupViewModel(this, g, showLabel: groups.Count > 1 || g.Hint is not null)).ToList();
        _selected = initial;
        foreach (var g in Groups) g.Sync(initial);
    }

    public SourceKind Kind { get; }
    public IReadOnlyList<FormatGroupViewModel> Groups { get; }
    public string Title => AutoConvert.Title(Kind, _count);
    public OutputFormat Selected => _selected;

    public int Count
    {
        get => _count;
        set
        {
            if (Set(ref _count, value)) Raise(nameof(Title));
        }
    }

    /// <summary>Marca o formato do bloco. <paramref name="byUser"/>: escolha feita na tela (fica lembrada).</summary>
    public void Choose(OutputFormat format, bool byUser)
    {
        if (!AutoConvert.CanConvert(Kind, format)) return;
        var changed = !Equals(_selected, format);
        _selected = format;
        foreach (var g in Groups) g.Sync(format);
        if (!changed) return;
        Raise(nameof(Selected));
        _changed(this, byUser);
    }
}

/// <summary>
/// Aba Conversor: uma fila que aceita imagens, áudios, vídeos e PDFs ao mesmo tempo. Cada tipo presente ganha um bloco
/// com os formatos possíveis para ele, e cada arquivo é convertido para o formato do bloco do seu tipo.
/// Também atende "Converter imagem", "Converter áudio/vídeo" e "Extrair áudio" (com o formato pré-selecionado).
/// </summary>
public sealed class ConverterViewModel : Observable, IDiagnosticInput
{
    private readonly Dictionary<SourceKind, OutputFormat> _chosen = [];
    private readonly Dictionary<JobViewModel, long> _outputBytes = [];
    private int _quality = 80;
    private bool _stripMetadata = true;
    private bool _keepBesideOriginal = true;
    private string? _outputFolder;
    private bool _isBusy;
    private bool _adding;
    private CancellationTokenSource? _cts;

    public ConverterViewModel()
    {
        Jobs.CollectionChanged += (_, _) =>
        {
            if (_adding) return;
            RefreshBlocks();
            RaiseSummary();
        };

        ConvertCommand = new RelayCommand(async _ => await ConvertAllAsync(), _ => !IsBusy && Jobs.Any(j => j.IsSupported));
        CancelCommand = new RelayCommand(_ => _cts?.Cancel(), _ => IsBusy);
        ClearCommand = new RelayCommand(_ => Jobs.Clear(), _ => !IsBusy && Jobs.Count > 0);
        RemoveCommand = new RelayCommand(p => { if (p is JobViewModel j && !IsBusy) Jobs.Remove(j); });
        RevealCommand = new RelayCommand(p =>
        {
            if (p is JobViewModel { OutputPath: { } path } && File.Exists(path))
            {
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // Sem Explorador de Arquivos: nada a mostrar.
                }
            }
        });
    }

    public ObservableCollection<JobViewModel> Jobs { get; } = [];

    /// <summary>Um bloco por tipo presente na fila, na ordem imagem, vídeo, áudio, PDF.</summary>
    public ObservableCollection<ConvertBlockViewModel> Blocks { get; } = [];

    public bool HasBlocks => Blocks.Count > 0;

    /// <summary>Última escolha de formato por tipo (preferências do usuário). O painel liga isto a <see cref="UserPrefs"/>.</summary>
    public IDictionary<string, string>? RememberedFormats { get; set; }

    /// <summary>O usuário trocou um formato: hora de salvar as preferências.</summary>
    public event EventHandler? RememberedFormatsChanged;

    /// <summary>JPG/WebP/AVIF e os formatos de áudio e vídeo com perda usam a qualidade; PNG, WAV, FLAC, GIF... não.</summary>
    public bool ShowQuality => Blocks.Any(b => b.Kind != SourceKind.Pdf && UsesQuality(b.Selected));

    private static bool UsesQuality(OutputFormat f) => f.Id is not ("png" or "bmp" or "tiff" or "ico" or "wav" or "flac" or "gif" or "gif-anim" or "pdf"
        or "tga" or "qoi" or "aiff" or "alac") && f.Kind != MediaKind.Unknown; // sem perda, e legendas/textos/PDF (Kind Unknown)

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
            var after = done.Sum(j => _outputBytes.GetValueOrDefault(j));
            return $"Convertidos: {ConversionService.FormatSize(before)} → {ConversionService.FormatSize(after)}";
        }
    }

    public string ConvertLabel
    {
        get
        {
            if (IsBusy) return "Convertendo…";
            var n = Jobs.Count(j => j.IsSupported);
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
    /// Prepara a aba para quem a abriu. <paramref name="preset"/> pré-seleciona formatos por tipo (ex.: Extrair áudio:
    /// vídeo → MP3) sem virar preferência; sem preset, valem a última escolha do usuário e os padrões.
    /// </summary>
    public void Configure(IReadOnlyDictionary<SourceKind, string>? preset = null)
    {
        if (IsBusy) return;
        _chosen.Clear();
        if (preset is not null)
        {
            foreach (var (kind, id) in preset)
            {
                if (Formats.All.FirstOrDefault(f => f.Id == id) is { } format && AutoConvert.CanConvert(kind, format)) _chosen[kind] = format;
            }
        }
        foreach (var block in Blocks) block.Choose(InitialFormat(block.Kind), byUser: false);
        Raise(nameof(ShowQuality));
    }

    /// <summary>Adiciona arquivos (pastas são abertas, só com os tipos convertíveis). Devolve um aviso, ou null.</summary>
    public string? AddPaths(IEnumerable<string> paths)
    {
        if (IsBusy) return "Espere terminar para adicionar mais arquivos.";
        var (files, truncated) = InputFiles.Expand(paths, AutoConvert.IsSupported);

        var existing = new HashSet<string>(Jobs.Select(j => j.Path), StringComparer.OrdinalIgnoreCase);
        _adding = true;
        try
        {
            foreach (var f in files.Where(existing.Add))
            {
                Jobs.Add(new JobViewModel(f, AutoConvert.IsSupported(f), AutoConvert.UnsupportedText));
            }
        }
        finally
        {
            _adding = false;
        }
        RefreshBlocks();
        RaiseSummary();

        if (truncated) return $"Muitos arquivos: só os primeiros {InputFiles.DefaultMax:N0} entraram na fila.";
        if (files.Count == 0) return "Nenhum arquivo convertível encontrado (imagem, áudio, vídeo, PDF, legenda, texto, CSV/JSON ou Markdown/HTML).";
        return null;
    }

    private OutputFormat InitialFormat(SourceKind kind)
    {
        if (_chosen.TryGetValue(kind, out var chosen)) return chosen;
        string? remembered = null;
        RememberedFormats?.TryGetValue(kind.ToString(), out remembered);
        return AutoConvert.DefaultFor(kind, Jobs.Select(j => j.Path).Where(p => AutoConvert.Detect(p) == kind), remembered);
    }

    /// <summary>Acompanha a fila: cria o bloco de um tipo novo, atualiza contagens e tira os tipos que saíram.</summary>
    private void RefreshBlocks()
    {
        var summary = AutoConvert.Summarize(Jobs.Select(j => j.Path));
        var present = summary.ToDictionary(s => s.Kind, s => s.Count);

        foreach (var gone in Blocks.Where(b => !present.ContainsKey(b.Kind)).ToList()) Blocks.Remove(gone);
        for (var i = 0; i < summary.Count; i++)
        {
            var (kind, count) = summary[i];
            var block = Blocks.FirstOrDefault(b => b.Kind == kind);
            if (block is null)
            {
                block = new ConvertBlockViewModel(kind, count, InitialFormat(kind), OnBlockChanged);
                Blocks.Insert(i, block);
            }
            else
            {
                block.Count = count;
            }
        }
        Raise(nameof(HasBlocks));
        Raise(nameof(ShowQuality));
    }

    private void OnBlockChanged(ConvertBlockViewModel block, bool byUser)
    {
        Raise(nameof(ShowQuality));
        if (!byUser) return;
        _chosen[block.Kind] = block.Selected;
        if (RememberedFormats is not null)
        {
            RememberedFormats[block.Kind.ToString()] = block.Selected.Id;
            RememberedFormatsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    internal async Task ConvertAllAsync()
    {
        var plan = Blocks.ToDictionary(b => b.Kind, b => b.Selected);
        var options = new ConversionOptions
        {
            Quality = Quality,
            StripMetadata = StripMetadata,
            OutputDirectory = KeepBesideOriginal ? null : OutputFolder,
        };

        var jobs = Jobs.Where(j => j.IsSupported).ToList();
        foreach (var job in jobs)
        {
            job.Reset();
            _outputBytes.Remove(job);
        }

        IsBusy = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        // Imagens em paralelo (no máximo 4: uma foto de 50 MP ocupa 200 MB e o ImageMagick já usa vários núcleos);
        // áudio e vídeo (o FFmpeg também usa vários núcleos) dois por vez; PDFs um por vez (o PDFium não é paralelo).
        using var imageGate = new SemaphoreSlim(Math.Clamp(Environment.ProcessorCount / 2, 2, 4));
        using var mediaGate = new SemaphoreSlim(2);
        using var pdfGate = new SemaphoreSlim(1);
        // Fotos RAW: a revelação de uma foto de 45 MP passa de 600 MB de memória; no máximo duas por vez.
        using var rawGate = new SemaphoreSlim(2);
        using var markupGate = new SemaphoreSlim(1); // Markdown/HTML → PDF: um WebView2 por vez

        var tasks = jobs.Select(async job =>
        {
            var kind = AutoConvert.Detect(job.Path);
            if (!plan.TryGetValue(kind, out var format))
            {
                job.State = JobState.Skipped;
                job.Status = AutoConvert.UnsupportedText;
                return;
            }

            var gate = kind switch { SourceKind.Image when Formats.IsCameraRaw(job.Path) => rawGate, SourceKind.Image => imageGate, SourceKind.Pdf => pdfGate, SourceKind.Markup => markupGate, _ => mediaGate };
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
                string? note = null; // aviso da conversão (ex.: caracteres trocados por "?" no ANSI)
                var outputs = await AutoConvert.ConvertAsync(job.Path, format, options with { Note = n => note = n }, progress, ct)
                    .ConfigureAwait(true);
                job.Warning = note;
                var outBytes = outputs.Sum(p => File.Exists(p) ? new FileInfo(p).Length : 0);
                _outputBytes[job] = outBytes;
                job.OutputPath = outputs.Count > 0 ? outputs[0] : null;
                job.Progress = 100;
                if (outputs.Count == 0)
                {
                    // Nada a mudar (ex.: o texto já estava em UTF-8): o aviso diz por quê.
                    job.State = JobState.Skipped;
                    job.Status = "Sem mudança";
                    job.SizeText = ConversionService.FormatSize(job.InputBytes);
                    _outputBytes.Remove(job);
                    return;
                }
                job.State = JobState.Done;
                job.Status = outputs.Count == 1 ? "Concluído" : $"{outputs.Count} {(kind == SourceKind.Pdf ? "imagens" : "arquivos")}";
                job.SizeText = $"{ConversionService.FormatSize(job.InputBytes)} → {ConversionService.FormatSize(outBytes)}";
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
                job.Error = FriendlyErrors.Describe(ex);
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

    /// <summary>
    /// Captura (--diag): --mode= escolhe o formato pelo id ("webp", vale para todo tipo que o aceita) ou por tipo
    /// ("image:webp,video:mp3,pdf:png"); --run converte.
    /// </summary>
    public void ApplyDiagnostic(string? text, string? mode, bool run)
    {
        foreach (var (kind, format) in AutoConvert.ParseChoices(mode))
        {
            _chosen[kind] = format;
            Blocks.FirstOrDefault(b => b.Kind == kind)?.Choose(format, byUser: false);
        }
        Raise(nameof(ShowQuality));
        if (run && ConvertCommand.CanExecute(null)) ConvertCommand.Execute(null);
    }
}
