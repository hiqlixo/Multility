using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Multility.Core.Ocr;
using Multility.Core.Tools;

namespace Multility.App.ViewModels;

/// <summary>OCR em lote: PDFs escaneados e fotos viram "_ocr.pdf" pesquisável (e, se pedido, "_ocr.txt").</summary>
public sealed class OcrToolViewModel : FileToolViewModel
{
    private Choice<string> _language;
    private Choice<int> _dpi;
    private bool _saveText;
    private bool _skipPagesWithText = true;
    private bool _tesseractMissing;

    public OcrToolViewModel() : base(ToolCatalog.ById("ocr-pdf")!)
    {
        _language = Languages[0];
        _dpi = DpiChoices[1];
        _tesseractMissing = OcrEngine.LocateTesseract() is null;
        // O botão só reavalia se pode rodar com entrada do usuário; ao terminar sozinho, avisa (senão fica apagado).
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsBusy)) System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
    }

    protected override void OnConfigured() => TesseractMissing = OcrEngine.LocateTesseract() is null;

    public override bool IsCombined => false;
    protected override string Verb => "Reconhecer texto";
    protected override (string One, string Many) Noun => ("arquivo", "arquivos");

    public override string QueueHint => "Cada arquivo vira um PDF pesquisável, com sufixo _ocr.";
    public override string DropHint => "Solte PDFs escaneados ou fotos · ou ";

    public override string BrowseFilter =>
        "PDFs e imagens|*.pdf;*.jpg;*.jpeg;*.png;*.webp;*.heic;*.heif;*.tif;*.tiff;*.bmp;*.gif;*.avif|Todos os arquivos|*.*";

    // ---- Opções ----

    public IReadOnlyList<Choice<string>> Languages { get; } =
    [
        new("Português + inglês", "por+eng"),
        new("Português", "por"),
        new("Inglês", "eng"),
    ];

    public IReadOnlyList<Choice<int>> DpiChoices { get; } = [new("Rápida · 200 dpi", 200), new("Alta · 300 dpi", 300)];

    public Choice<string> Language { get => _language; set => Set(ref _language, value); }
    public Choice<int> Dpi { get => _dpi; set => Set(ref _dpi, value); }
    public bool SaveText { get => _saveText; set => Set(ref _saveText, value); }
    public bool SkipPagesWithText { get => _skipPagesWithText; set => Set(ref _skipPagesWithText, value); }

    /// <summary>Sem o Tesseract ao lado do app, a tela avisa e o botão fica desligado.</summary>
    public bool TesseractMissing { get => _tesseractMissing; private set => Set(ref _tesseractMissing, value); }

    protected override bool CanRunOptions => !TesseractMissing;

    protected override string SkippedStatus => "Já tem texto";
    protected override string SkippedDetail =>
        "Todas as páginas já têm texto pesquisável; nada foi criado. Desmarque \"Pular páginas que já têm texto\" para refazer.";

    private OcrSettings Settings() => new()
    {
        Languages = Language.Value,
        Dpi = Dpi.Value,
        SaveText = SaveText,
        SkipPagesWithText = SkipPagesWithText,
    };

    protected override Task<IReadOnlyList<string>> RunCombinedAsync(IReadOnlyList<string> inputs, IProgress<double> progress,
        CancellationToken ct) => throw new NotSupportedException();

    protected override Task<IReadOnlyList<string>> RunOneAsync(string input, IProgress<double> progress, CancellationToken ct) =>
        OcrEngine.RunAsync(input, Settings(), progress, ct);
}
