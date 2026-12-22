using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Multility.Core.Images;
using Img = Multility.Core.Images;
using Multility.Core.Tools;

namespace Multility.App.ViewModels;

/// <summary>Ferramentas de imagem em lote: comprimir, redimensionar, recortar, girar, metadados, marca d'água e juntar.</summary>
public sealed class ImageToolViewModel : FileToolViewModel
{
    private int _quality = 75;
    private Choice<CompressTarget> _compressTarget;
    private Choice<int> _compressMaxSide;
    private Choice<ResizeMode> _resizeMode;
    private int _resizeValue = 1920;
    private Choice<(int W, int H)> _ratio;
    private Choice<CropAnchor> _anchor;
    private Choice<int> _rotation;
    private bool _flipH;
    private bool _flipV;
    private string _watermarkText = "";
    private int _watermarkOpacity = 40;
    private Choice<WatermarkPlace> _watermarkPlace;
    private Choice<bool> _combineVertical;
    private int _combineSpacing;
    private bool _combineWhite = true;

    public ImageToolViewModel() : base(ToolCatalog.ById("compress-image")!)
    {
        _compressTarget = CompressTargets[0];
        _compressMaxSide = MaxSides[0];
        _resizeMode = ResizeModes[0];
        _ratio = Ratios[0];
        _anchor = Anchors[0];
        _rotation = Rotations[0];
        _watermarkPlace = WatermarkPlaces[0];
        _combineVertical = Layouts[0];
        RequeryWhenIdle(this);
    }

    /// <summary>
    /// O RelayCommand só reavalia o CanExecute em eventos de teclado/mouse: ao terminar (ou ao receber arquivos
    /// pela linha de comando), o botão principal e o "Limpar" continuavam apagados até o próximo clique.
    /// </summary>
    internal static void RequeryWhenIdle(FileToolViewModel vm)
    {
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(IsBusy) or nameof(RunLabel)) System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        };
    }

    public override bool IsCombined => ImageToolRunner.IsCombined(Tool.Id);
    protected override (string One, string Many) Noun => ("imagem", "imagens");

    protected override string Verb => Tool.Id switch
    {
        "compress-image" => "Comprimir",
        "resize-image" => "Redimensionar",
        "crop-image" => "Recortar",
        "rotate-image" => "Girar",
        "strip-exif" => "Remover metadados",
        "watermark-image" => "Aplicar marca d'água",
        "combine-images" => "Juntar",
        _ => "Executar",
    };

    public override string BrowseFilter =>
        "Imagens|*.jpg;*.jpeg;*.jfif;*.png;*.webp;*.heic;*.heif;*.tif;*.tiff;*.bmp;*.gif;*.avif;*.svg;*.jxl;*.psd|Todos os arquivos|*.*";

    public override string QueueHint => Tool.Id == "combine-images"
        ? "Na ordem da lista: da esquerda para a direita ou de cima para baixo."
        : base.QueueHint;

    protected override bool CanRunOptions => Tool.Id != "watermark-image" || WatermarkText.Trim().Length > 0;

    public bool ShowCompress => Tool.Id == "compress-image";
    public bool ShowResize => Tool.Id == "resize-image";
    public bool ShowCrop => Tool.Id == "crop-image";
    public bool ShowRotate => Tool.Id == "rotate-image";
    public bool ShowStrip => Tool.Id == "strip-exif";
    public bool ShowWatermark => Tool.Id == "watermark-image";
    public bool ShowCombine => Tool.Id == "combine-images";

    // ---- Opções ----

    public IReadOnlyList<Choice<CompressTarget>> CompressTargets { get; } =
        [new("Manter", Img.CompressTarget.Keep), new("JPG", Img.CompressTarget.Jpeg), new("WebP", Img.CompressTarget.WebP)];

    public IReadOnlyList<Choice<int>> MaxSides { get; } =
        [new("Original", 0), new("2560 px", 2560), new("1920 px", 1920), new("1280 px", 1280)];

    public IReadOnlyList<Choice<ResizeMode>> ResizeModes { get; } =
        [new("Lado maior", Img.ResizeMode.MaxSide), new("Largura", Img.ResizeMode.Width), new("Porcentagem", Img.ResizeMode.Percent)];

    public IReadOnlyList<Choice<(int W, int H)>> Ratios { get; } =
    [
        new("1:1", (1, 1)), new("4:3", (4, 3)), new("3:4", (3, 4)), new("16:9", (16, 9)), new("9:16", (9, 16)),
        new("3:2", (3, 2)), new("A4", (210, 297)),
    ];

    public IReadOnlyList<Choice<CropAnchor>> Anchors { get; } =
        [new("Centro", CropAnchor.Center), new("Topo", CropAnchor.Top), new("Base", CropAnchor.Bottom)];

    public IReadOnlyList<Choice<int>> Rotations { get; } =
        [new("90° →", 90), new("180°", 180), new("90° ←", 270), new("Não girar", 0)];

    public IReadOnlyList<Choice<WatermarkPlace>> WatermarkPlaces { get; } =
        [new("Canto", Img.WatermarkPlace.BottomRight), new("Centro", Img.WatermarkPlace.Center), new("Repetida", Img.WatermarkPlace.Tile)];

    public IReadOnlyList<Choice<bool>> Layouts { get; } = [new("Um embaixo do outro", true), new("Lado a lado", false)];

    public int Quality { get => _quality; set => Set(ref _quality, Math.Clamp(value, 10, 100)); }
    public Choice<CompressTarget> CompressTarget { get => _compressTarget; set => Set(ref _compressTarget, value); }
    public Choice<int> CompressMaxSide { get => _compressMaxSide; set => Set(ref _compressMaxSide, value); }

    public Choice<ResizeMode> ResizeMode
    {
        get => _resizeMode;
        set
        {
            if (!Set(ref _resizeMode, value)) return;
            ResizeValue = value.Value == Img.ResizeMode.Percent ? 50 : 1920;
            Raise(nameof(ResizeUnit));
        }
    }

    public int ResizeValue { get => _resizeValue; set => Set(ref _resizeValue, Math.Clamp(value, 1, 20000)); }
    public string ResizeUnit => ResizeMode.Value == Img.ResizeMode.Percent ? "%" : "px";
    public Choice<(int W, int H)> Ratio { get => _ratio; set => Set(ref _ratio, value); }
    public Choice<CropAnchor> Anchor { get => _anchor; set => Set(ref _anchor, value); }
    public Choice<int> Rotation { get => _rotation; set => Set(ref _rotation, value); }
    public bool FlipHorizontal { get => _flipH; set => Set(ref _flipH, value); }
    public bool FlipVertical { get => _flipV; set => Set(ref _flipV, value); }

    public string WatermarkText
    {
        get => _watermarkText;
        set
        {
            if (Set(ref _watermarkText, value ?? "")) System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    public int WatermarkOpacity { get => _watermarkOpacity; set => Set(ref _watermarkOpacity, Math.Clamp(value, 5, 100)); }
    public Choice<WatermarkPlace> WatermarkPlace { get => _watermarkPlace; set => Set(ref _watermarkPlace, value); }
    public Choice<bool> CombineVertical { get => _combineVertical; set => Set(ref _combineVertical, value); }
    public int CombineSpacing { get => _combineSpacing; set => Set(ref _combineSpacing, Math.Clamp(value, 0, 200)); }
    public bool CombineWhite { get => _combineWhite; set => Set(ref _combineWhite, value); }

    private ImageToolSettings Settings() => new()
    {
        Quality = Quality,
        CompressTarget = CompressTarget.Value,
        CompressMaxSide = CompressMaxSide.Value,
        ResizeMode = ResizeMode.Value,
        ResizeValue = ResizeValue,
        RatioW = Ratio.Value.W,
        RatioH = Ratio.Value.H,
        CropAnchor = Anchor.Value,
        Rotation = Rotation.Value,
        FlipHorizontal = FlipHorizontal,
        FlipVertical = FlipVertical,
        WatermarkText = WatermarkText.Trim(),
        WatermarkOpacity = WatermarkOpacity / 100.0,
        WatermarkPlace = WatermarkPlace.Value,
        CombineVertical = CombineVertical.Value,
        CombineSpacing = CombineSpacing,
        CombineWhiteBackground = CombineWhite,
    };

    protected override Task<IReadOnlyList<string>> RunCombinedAsync(IReadOnlyList<string> inputs, IProgress<double> progress,
        CancellationToken ct) => ImageToolRunner.RunCombinedAsync(Tool.Id, inputs, Settings(), progress, ct);

    protected override Task<IReadOnlyList<string>> RunOneAsync(string input, IProgress<double> progress, CancellationToken ct) =>
        ImageToolRunner.RunPerFileAsync(Tool.Id, input, Settings(), progress, ct);

    protected override string SkippedDetail => "A compressão não deixaria a imagem menor; nada foi criado.";

    protected override string DescribeSize(long inputBytes, long outputBytes) => Tool.Id == "compress-image"
        ? $"{base.DescribeSize(inputBytes, outputBytes)} (−{Multility.Core.Pdf.PdfCompressor.Percent(inputBytes, outputBytes)})"
        : base.DescribeSize(inputBytes, outputBytes);
}
