using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Multility.Core;
using Multility.Core.Pdf;
using Multility.Core.Tools;

namespace Multility.App.ViewModels;

/// <summary>Opção de lista (segmentos e chips) com rótulo para a tela e valor para o motor.</summary>
public sealed record Choice<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

/// <summary>
/// Tela comum das ferramentas de PDF: fila de arquivos (com ordem, quando a ferramenta junta tudo num arquivo),
/// opções da ferramenta, progresso, cancelar e saída ao lado do original.
/// </summary>
public sealed class PdfToolViewModel : Observable
{
    private ToolInfo _tool = ToolCatalog.ById("merge-pdf")!;
    private bool _isBusy;
    private CancellationTokenSource? _cts;
    private string _ranges = "";
    private Choice<SplitMode> _splitMode;
    private int _everyN = 2;
    private Choice<int> _rotation;
    private Choice<ImagePageSize> _pageSize;
    private Choice<RasterFormat> _rasterFormat;
    private Choice<int> _dpi;
    private Choice<NumberPosition> _numberPosition;
    private Choice<string> _numberPattern;
    private bool _skipFirstPage;
    private string _watermarkText = "CONFIDENCIAL";
    private int _watermarkOpacity = 25;
    private bool _watermarkDiagonal = true;
    private bool _backReversed = true;
    private Choice<CompressionLevel> _compression;
    private string _password = "";
    private string _passwordConfirm = "";
    private bool _allowPrint = true;
    private bool _allowCopy = true;
    private string? _resultPath;
    private string _resultText = "";
    private bool _resultIsError;

    public PdfToolViewModel()
    {
        _splitMode = SplitModes[0];
        _rotation = Rotations[0];
        _pageSize = PageSizes[0];
        _rasterFormat = RasterFormats[0];
        _dpi = DpiChoices[1];
        _numberPosition = NumberPositions[0];
        _numberPattern = NumberPatterns[1];
        _compression = CompressionLevels[1];

        Jobs.CollectionChanged += (_, _) => RaiseQueue();

        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsBusy && Jobs.Any(j => j.IsSupported) && PasswordReady);
        CancelCommand = new RelayCommand(_ => _cts?.Cancel(), _ => IsBusy);
        ClearCommand = new RelayCommand(_ => { Jobs.Clear(); ClearResult(); }, _ => !IsBusy && Jobs.Count > 0);
        RemoveCommand = new RelayCommand(p => { if (p is JobViewModel j && !IsBusy) Jobs.Remove(j); });
        MoveUpCommand = new RelayCommand(p => Move(p as JobViewModel, -1));
        MoveDownCommand = new RelayCommand(p => Move(p as JobViewModel, +1));
        RevealCommand = new RelayCommand(p =>
        {
            var path = p switch
            {
                JobViewModel j => j.OutputPath,
                string s => s,
                _ => ResultPath,
            };
            Reveal(path);
        });
    }

    // ---- Ferramenta ----

    public ToolInfo Tool => _tool;

    /// <summary>Prepara a tela para outra ferramenta de PDF. A fila é mantida se os arquivos servirem.</summary>
    public void Configure(ToolInfo tool)
    {
        if (IsBusy) return;
        _tool = tool;
        var keep = Jobs.Where(j => Accepts(j.Path)).Select(j => j.Path).ToList();
        Jobs.Clear();
        AddPaths(keep);
        ClearResult();
        _password = _passwordConfirm = "";
        PasswordsCleared?.Invoke(this, EventArgs.Empty);
        Raise(string.Empty); // todas as propriedades dependem da ferramenta
    }

    public bool IsCombined => PdfToolRunner.IsCombined(Tool.Id);
    public bool ShowRanges => Tool.Id is "delete-pages" or "rotate-pdf" or "pdf-to-images"
        || (Tool.Id == "split-pdf" && SplitMode.Value is Core.Pdf.SplitMode.Ranges or Core.Pdf.SplitMode.Extract);
    public bool ShowSplit => Tool.Id == "split-pdf";
    public bool ShowEveryN => Tool.Id == "split-pdf" && SplitMode.Value == Core.Pdf.SplitMode.EveryN;
    public bool ShowRotation => Tool.Id == "rotate-pdf";
    public bool ShowPageSize => Tool.Id == "images-to-pdf";
    public bool ShowRaster => Tool.Id == "pdf-to-images";
    public bool ShowNumbers => Tool.Id == "page-numbers";
    public bool ShowWatermark => Tool.Id == "watermark-pdf";
    public bool ShowInterleave => Tool.Id == "interleave-pdf";
    public bool ShowCompression => Tool.Id == "compress-pdf";
    public bool ShowProtect => Tool.Id == "protect-pdf";
    public bool ShowUnlock => Tool.Id == "unlock-pdf";

    /// <summary>A tela limpa as caixas de senha quando a ferramenta muda.</summary>
    public event EventHandler? PasswordsCleared;

    public string RangesLabel => Tool.Id switch
    {
        "delete-pages" => "Páginas a excluir",
        "rotate-pdf" => "Páginas (vazio = todas)",
        "pdf-to-images" => "Páginas (vazio = todas)",
        _ => "Páginas",
    };

    public string RangesHint => Tool.Id == "split-pdf" && SplitMode.Value == Core.Pdf.SplitMode.Ranges
        ? "Cada intervalo vira um arquivo. Ex.: 1-3, 4-6, 7-"
        : "Ex.: 1-3, 5, 8- (8 até a última)";

    /// <summary>Texto curto sobre a fila, que muda conforme a ferramenta.</summary>
    public string QueueHint => Tool.Id switch
    {
        "merge-pdf" => "PDFs e imagens, na ordem da lista. Use as setas para reordenar.",
        "images-to-pdf" => "Uma página por imagem, na ordem da lista.",
        "interleave-pdf" => "Dois PDFs: primeiro o das frentes, depois o dos versos.",
        _ => "Cada PDF da fila é processado separadamente.",
    };

    public string DropHint => Tool.AcceptsKind(FileKind.Image) && Tool.AcceptsKind(FileKind.Pdf)
        ? "Solte PDFs ou imagens · ou "
        : Tool.AcceptsKind(FileKind.Image) ? "Solte imagens aqui · ou " : "Solte PDFs aqui · ou ";

    public string BrowseFilter => Tool.AcceptsKind(FileKind.Image) && !Tool.AcceptsKind(FileKind.Pdf)
        ? "Imagens|*.jpg;*.jpeg;*.png;*.webp;*.heic;*.heif;*.tif;*.tiff;*.bmp;*.gif;*.avif|Todos os arquivos|*.*"
        : Tool.AcceptsKind(FileKind.Image)
            ? "PDFs e imagens|*.pdf;*.jpg;*.jpeg;*.png;*.webp;*.heic;*.heif;*.tif;*.tiff;*.bmp;*.gif;*.avif|Todos os arquivos|*.*"
            : "PDF|*.pdf|Todos os arquivos|*.*";

    // ---- Opções ----

    public IReadOnlyList<Choice<SplitMode>> SplitModes { get; } =
    [
        new("Cada página", Core.Pdf.SplitMode.EachPage),
        new("Intervalos", Core.Pdf.SplitMode.Ranges),
        new("A cada N", Core.Pdf.SplitMode.EveryN),
        new("Extrair", Core.Pdf.SplitMode.Extract),
    ];

    public IReadOnlyList<Choice<int>> Rotations { get; } = [new("90° →", 90), new("180°", 180), new("90° ←", 270)];
    public IReadOnlyList<Choice<ImagePageSize>> PageSizes { get; } = [new("A4", ImagePageSize.A4), new("Tamanho da imagem", ImagePageSize.FitImage)];
    public IReadOnlyList<Choice<RasterFormat>> RasterFormats { get; } = [new("PNG", Core.Pdf.RasterFormat.Png), new("JPG", Core.Pdf.RasterFormat.Jpeg)];
    public IReadOnlyList<Choice<int>> DpiChoices { get; } = [new("Tela · 96", 96), new("Padrão · 150", 150), new("Impressão · 300", 300)];

    public IReadOnlyList<Choice<NumberPosition>> NumberPositions { get; } =
    [
        new("Rodapé, centro", Core.Pdf.NumberPosition.BottomCenter),
        new("Rodapé, direita", Core.Pdf.NumberPosition.BottomRight),
        new("Topo, direita", Core.Pdf.NumberPosition.TopRight),
    ];

    public IReadOnlyList<Choice<string>> NumberPatterns { get; } =
        [new("1", "{n}"), new("1 de 10", "{n} de {total}"), new("Página 1 de 10", "Página {n} de {total}")];

    public string Ranges { get => _ranges; set => Set(ref _ranges, value ?? ""); }

    public Choice<SplitMode> SplitMode
    {
        get => _splitMode;
        set
        {
            if (!Set(ref _splitMode, value)) return;
            Raise(nameof(ShowRanges));
            Raise(nameof(ShowEveryN));
            Raise(nameof(RangesHint));
        }
    }

    public int EveryN { get => _everyN; set => Set(ref _everyN, Math.Clamp(value, 1, 500)); }
    public Choice<int> Rotation { get => _rotation; set => Set(ref _rotation, value); }
    public Choice<ImagePageSize> PageSize { get => _pageSize; set => Set(ref _pageSize, value); }
    public Choice<RasterFormat> RasterFormat { get => _rasterFormat; set => Set(ref _rasterFormat, value); }
    public Choice<int> Dpi { get => _dpi; set => Set(ref _dpi, value); }
    public Choice<NumberPosition> NumberPosition { get => _numberPosition; set => Set(ref _numberPosition, value); }
    public Choice<string> NumberPattern { get => _numberPattern; set => Set(ref _numberPattern, value); }
    public bool SkipFirstPage { get => _skipFirstPage; set => Set(ref _skipFirstPage, value); }
    public string WatermarkText { get => _watermarkText; set => Set(ref _watermarkText, value ?? ""); }
    public int WatermarkOpacity { get => _watermarkOpacity; set => Set(ref _watermarkOpacity, Math.Clamp(value, 5, 80)); }
    public bool WatermarkDiagonal { get => _watermarkDiagonal; set => Set(ref _watermarkDiagonal, value); }
    public bool BackReversed { get => _backReversed; set => Set(ref _backReversed, value); }

    public IReadOnlyList<Choice<CompressionLevel>> CompressionLevels { get; } =
    [
        new("Leve", CompressionLevel.Light),
        new("Recomendada", CompressionLevel.Recommended),
        new("Forte", CompressionLevel.Strong),
    ];

    public Choice<CompressionLevel> Compression
    {
        get => _compression;
        set { if (Set(ref _compression, value)) Raise(nameof(CompressionHint)); }
    }

    public string CompressionHint => Compression.Value switch
    {
        CompressionLevel.Light => "Imagens a 300 dpi. Quase sem perda; bom para imprimir.",
        CompressionLevel.Strong => "Imagens a 72 dpi. O menor arquivo; só para ler na tela.",
        _ => "Imagens a 150 dpi. Bom para e-mail e sistemas.",
    };

    /// <summary>Senhas vêm do PasswordBox (code-behind), não por binding.</summary>
    public string Password { get => _password; set { _password = value ?? ""; RaisePassword(); } }
    public string PasswordConfirm { get => _passwordConfirm; set { _passwordConfirm = value ?? ""; RaisePassword(); } }
    public bool AllowPrint { get => _allowPrint; set => Set(ref _allowPrint, value); }
    public bool AllowCopy { get => _allowCopy; set => Set(ref _allowCopy, value); }

    private bool PasswordReady => Tool.Id switch
    {
        "protect-pdf" => Password.Length > 0 && Password == PasswordConfirm,
        "unlock-pdf" => Password.Length > 0,
        _ => true,
    };

    public string PasswordHint => Tool.Id != "protect-pdf" || Password.Length == 0
        ? ""
        : PasswordConfirm.Length > 0 && Password != PasswordConfirm ? "As senhas não conferem." : "";

    private void RaisePassword()
    {
        Raise(nameof(PasswordHint));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    // ---- Fila ----

    public ObservableCollection<JobViewModel> Jobs { get; } = [];
    public bool HasJobs => Jobs.Count > 0;
    public string QueueTitle => Jobs.Count == 1 ? "Fila · 1 arquivo" : $"Fila · {Jobs.Count} arquivos";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value)) Raise(nameof(RunLabel));
        }
    }

    public string RunLabel
    {
        get
        {
            if (IsBusy) return "Processando…";
            var n = Jobs.Count(j => j.IsSupported);
            var verb = Tool.Id switch
            {
                "merge-pdf" => "Juntar",
                "images-to-pdf" => "Criar PDF",
                "interleave-pdf" => "Intercalar",
                "split-pdf" => "Dividir",
                "delete-pages" => "Excluir páginas",
                "rotate-pdf" => "Girar",
                "pdf-to-images" => "Exportar imagens",
                "page-numbers" => "Numerar",
                "watermark-pdf" => "Aplicar marca d'água",
                "compress-pdf" => "Comprimir",
                "protect-pdf" => "Proteger",
                "unlock-pdf" => "Desbloquear",
                _ => "Executar",
            };
            if (IsCombined) return n < 2 ? verb : $"{verb} {n} arquivos";
            return n switch { 0 => verb, 1 => $"{verb} · 1 PDF", _ => $"{verb} · {n} PDFs" };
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
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                files.AddRange(Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories)
                    .Where(Accepts)
                    .OrderBy(f => f, NaturalComparer.Instance));
            }
            else if (File.Exists(p))
            {
                files.Add(p);
            }
        }

        var existing = new HashSet<string>(Jobs.Select(j => j.Path), StringComparer.OrdinalIgnoreCase);
        var expected = Tool.AcceptsKind(FileKind.Image) && !Tool.AcceptsKind(FileKind.Pdf) ? "Não é imagem" : "Não é PDF";
        foreach (var f in files.Where(existing.Add)) Jobs.Add(new JobViewModel(f, Accepts(f), expected));
        ClearResult();
    }

    private void Move(JobViewModel? job, int delta)
    {
        if (job is null || IsBusy) return;
        var i = Jobs.IndexOf(job);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= Jobs.Count) return;
        Jobs.Move(i, j);
    }

    private PdfToolSettings Settings() => new()
    {
        Ranges = Ranges,
        SplitMode = SplitMode.Value,
        EveryN = EveryN,
        Rotation = Rotation.Value,
        PageSize = PageSize.Value,
        RasterFormat = RasterFormat.Value,
        Dpi = Dpi.Value,
        NumberPosition = NumberPosition.Value,
        NumberPattern = NumberPattern.Value,
        SkipFirstPage = SkipFirstPage,
        WatermarkText = WatermarkText,
        WatermarkOpacity = WatermarkOpacity / 100.0,
        WatermarkDiagonal = WatermarkDiagonal,
        BackReversed = BackReversed,
        Compression = Compression.Value,
        Password = Password,
        AllowPrint = AllowPrint,
        AllowCopy = AllowCopy,
    };

    private async Task RunAsync()
    {
        var jobs = Jobs.Where(j => j.IsSupported).ToList();
        if (jobs.Count == 0) return;
        var settings = Settings();
        foreach (var job in jobs) job.Reset();
        ClearResult();

        IsBusy = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        int done = 0, failed = 0;
        try
        {
            if (IsCombined)
            {
                foreach (var job in jobs) { job.State = JobState.Running; job.Status = "Processando…"; }
                var progress = new Progress<double>(v => { foreach (var job in jobs) job.Progress = v * 100; });
                try
                {
                    var outputs = await PdfToolRunner.RunCombinedAsync(Tool.Id, jobs.Select(j => j.Path).ToList(), settings, progress, ct);
                    foreach (var job in jobs) { job.State = JobState.Done; job.Status = "Incluído"; job.Progress = 100; }
                    ShowResult(outputs);
                    done = 1;
                }
                catch (OperationCanceledException)
                {
                    foreach (var job in jobs) { job.State = JobState.Canceled; job.Status = "Cancelado"; }
                }
                catch (Exception ex)
                {
                    foreach (var job in jobs) { job.State = JobState.Pending; job.Status = "Na fila"; job.Progress = 0; }
                    ShowError(ex);
                    failed = 1;
                }
            }
            else
            {
                var all = new List<string>();
                foreach (var job in jobs)
                {
                    if (ct.IsCancellationRequested)
                    {
                        job.State = JobState.Canceled;
                        job.Status = "Cancelado";
                        continue;
                    }
                    job.State = JobState.Running;
                    job.Status = "Processando…";
                    var progress = new Progress<double>(v => { job.Progress = v * 100; job.Status = $"{v:P0}"; });
                    try
                    {
                        var outputs = await PdfToolRunner.RunPerFileAsync(Tool.Id, job.Path, settings, progress, ct);
                        if (outputs.Count == 0)
                        {
                            job.Progress = 100;
                            job.State = JobState.Skipped;
                            job.Status = "Já otimizado";
                            job.Error = "A compressão não deixaria o arquivo menor; nada foi criado.";
                            continue;
                        }
                        all.AddRange(outputs);
                        job.OutputPath = outputs[0];
                        job.Progress = 100;
                        job.State = JobState.Done;
                        job.Status = outputs.Count == 1 ? "Concluído" : $"{outputs.Count} arquivos";
                        var outBytes = new FileInfo(outputs[0]).Length;
                        job.SizeText = outputs.Count != 1
                            ? ConversionService.FormatSize(job.InputBytes)
                            : Tool.Id == "compress-pdf"
                                ? $"{ConversionService.FormatSize(job.InputBytes)} → {ConversionService.FormatSize(outBytes)} (−{PdfCompressor.Percent(job.InputBytes, outBytes)})"
                                : $"{ConversionService.FormatSize(job.InputBytes)} → {ConversionService.FormatSize(outBytes)}";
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
                if (all.Count > 0) ShowResult(all);
                else if (failed == 0 && jobs.All(j => j.State is JobState.Skipped or JobState.Canceled) && Tool.Id == "compress-pdf")
                {
                    ResultIsError = false;
                    ResultText = "Os PDFs já estão otimizados: comprimir não reduziria o tamanho.";
                }
                if (failed > 0 && done == 0) ShowError(new ConversionException(jobs.First(j => j.State == JobState.Failed).Error!));
            }
        }
        finally
        {
            IsBusy = false;
            _cts.Dispose();
            _cts = null;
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

    private void ShowError(Exception ex)
    {
        ResultIsError = true;
        ResultPath = null;
        ResultText = Friendly(ex);
    }

    private void ClearResult()
    {
        ResultIsError = false;
        ResultPath = null;
        ResultText = "";
    }

    private static string Friendly(Exception ex) => ex is ConversionException ? ex.Message : "Erro inesperado: " + ex.Message;

    private static void Reveal(string? path)
    {
        if (path is null || !File.Exists(path)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    private void RaiseQueue()
    {
        Raise(nameof(QueueTitle));
        Raise(nameof(HasJobs));
        Raise(nameof(RunLabel));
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
