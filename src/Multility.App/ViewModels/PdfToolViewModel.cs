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

/// <summary>
/// Tela comum das ferramentas de PDF: fila de arquivos (com ordem, quando a ferramenta junta tudo num arquivo),
/// opções da ferramenta, progresso, cancelar e saída ao lado do original.
/// </summary>
public sealed class PdfToolViewModel : FileToolViewModel
{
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
    private string _missingTool = "";

    public PdfToolViewModel() : base(ToolCatalog.ById("merge-pdf")!)
    {
        // O botão só reavalia se pode rodar com entrada do usuário; ao terminar sozinho, avisa (senão fica apagado).
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsBusy)) System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
        _splitMode = SplitModes[0];
        _rotation = Rotations[0];
        _pageSize = PageSizes[0];
        _rasterFormat = RasterFormats[0];
        _dpi = DpiChoices[1];
        _numberPosition = NumberPositions[0];
        _numberPattern = NumberPatterns[1];
        _compression = CompressionLevels[1];
    }

    // ---- Ferramenta ----

    protected override void OnConfigured()
    {
        _password = _passwordConfirm = "";
        PasswordsCleared?.Invoke(this, EventArgs.Empty);
        MissingTool = Tool.Id switch
        {
            "compress-pdf" when PdfCompressor.LocateGhostscript() is null => PdfCompressor.MissingMessage,
            "protect-pdf" or "unlock-pdf" when PdfSecurity.LocateQpdf() is null => PdfSecurity.MissingMessage,
            _ => "",
        };
    }

    /// <summary>Programa externo que falta para esta ferramenta (Ghostscript, QPDF); vazio se está tudo lá.</summary>
    public string MissingTool
    {
        get => _missingTool;
        private set { if (Set(ref _missingTool, value)) Raise(nameof(HasMissingTool)); }
    }

    public bool HasMissingTool => MissingTool.Length > 0;

    public override bool IsCombined => PdfToolRunner.IsCombined(Tool.Id);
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
    public override string QueueHint => Tool.Id switch
    {
        "merge-pdf" => "PDFs e imagens, na ordem da lista. Use as setas para reordenar.",
        "images-to-pdf" => "Uma página por imagem, na ordem da lista.",
        "interleave-pdf" => "Dois PDFs: primeiro o das frentes, depois o dos versos.",
        _ => base.QueueHint,
    };

    public override string DropHint => Tool.AcceptsKind(FileKind.Image) && Tool.AcceptsKind(FileKind.Pdf)
        ? "Solte PDFs ou imagens · ou "
        : base.DropHint;

    public override string BrowseFilter => Tool.AcceptsKind(FileKind.Image) && !Tool.AcceptsKind(FileKind.Pdf)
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

    protected override bool CanRunOptions => !HasMissingTool && Tool.Id switch
    {
        "protect-pdf" => Password.Length > 0 && Password == PasswordConfirm,
        // Senha em branco serve para PDF que abre sem senha e só bloqueia imprimir/copiar.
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

    protected override (string One, string Many) Noun =>
        Tool.Id == "images-to-pdf" ? ("imagem", "imagens") : ("PDF", "PDFs");

    protected override string Verb => Tool.Id switch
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

    protected override Task<IReadOnlyList<string>> RunCombinedAsync(IReadOnlyList<string> inputs, IProgress<double> progress,
        CancellationToken ct) => PdfToolRunner.RunCombinedAsync(Tool.Id, inputs, Settings(), progress, ct);

    protected override Task<IReadOnlyList<string>> RunOneAsync(string input, IProgress<double> progress, CancellationToken ct) =>
        PdfToolRunner.RunPerFileAsync(Tool.Id, input, Settings(), progress, ct);

    protected override string SkippedDetail => "A compressão não deixaria o PDF menor; nada foi criado.";

    protected override string DescribeSize(long inputBytes, long outputBytes) => Tool.Id == "compress-pdf"
        ? $"{base.DescribeSize(inputBytes, outputBytes)} (−{PdfCompressor.Percent(inputBytes, outputBytes)})"
        : base.DescribeSize(inputBytes, outputBytes);
}
