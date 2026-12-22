namespace Multility.Core.Pdf;

/// <summary>Opções das ferramentas de PDF, preenchidas pela tela.</summary>
public sealed record PdfToolSettings
{
    /// <summary>Páginas, ex.: "1-3, 5". Vazio = todas, onde isso faz sentido.</summary>
    public string Ranges { get; init; } = "";
    public SplitMode SplitMode { get; init; } = SplitMode.EachPage;
    public int EveryN { get; init; } = 2;
    public int Rotation { get; init; } = 90;
    public ImagePageSize PageSize { get; init; } = ImagePageSize.A4;
    public RasterFormat RasterFormat { get; init; } = RasterFormat.Png;
    public int Dpi { get; init; } = 150;
    public NumberPosition NumberPosition { get; init; } = NumberPosition.BottomCenter;
    public string NumberPattern { get; init; } = "{n} de {total}";
    public bool SkipFirstPage { get; init; }
    public string WatermarkText { get; init; } = "CONFIDENCIAL";
    public double WatermarkOpacity { get; init; } = 0.25;
    public bool WatermarkDiagonal { get; init; } = true;
    public bool BackReversed { get; init; } = true;
    public CompressionLevel Compression { get; init; } = CompressionLevel.Recommended;
    /// <summary>Senha para proteger ou desbloquear.</summary>
    public string Password { get; init; } = "";
    public bool AllowPrint { get; init; } = true;
    public bool AllowCopy { get; init; } = true;
    /// <summary>Nulo = ao lado do original.</summary>
    public string? OutputDirectory { get; init; }
}

/// <summary>Liga cada ferramenta de PDF do catálogo à operação e ao nome do arquivo de saída.</summary>
public static class PdfToolRunner
{
    public static readonly IReadOnlySet<string> ToolIds = new HashSet<string>
    {
        "merge-pdf", "split-pdf", "delete-pages", "rotate-pdf", "images-to-pdf", "pdf-to-images",
        "page-numbers", "watermark-pdf", "interleave-pdf", "compress-pdf", "protect-pdf", "unlock-pdf",
    };

    /// <summary>Ferramentas que juntam a fila inteira num arquivo só (a ordem da fila importa).</summary>
    public static bool IsCombined(string toolId) => toolId is "merge-pdf" or "images-to-pdf" or "interleave-pdf";

    public static Task<IReadOnlyList<string>> RunCombinedAsync(string toolId, IReadOnlyList<string> inputs, PdfToolSettings s,
        IProgress<double>? progress = null, CancellationToken ct = default) => Task.Run<IReadOnlyList<string>>(() =>
    {
        if (inputs.Count == 0) throw new ConversionException("Adicione arquivos à fila.");
        var first = inputs[0];
        switch (toolId)
        {
            case "merge-pdf":
            {
                if (inputs.Count < 2) throw new ConversionException("Adicione pelo menos dois arquivos para juntar.");
                var output = OutputPaths.WithSuffix(first, "_juntado", ".pdf", s.OutputDirectory);
                PdfOps.Merge(inputs, output, progress, ct);
                return [output];
            }
            case "images-to-pdf":
            {
                var output = OutputPaths.WithSuffix(first, inputs.Count > 1 ? "_e_outras" : "", ".pdf", s.OutputDirectory);
                PdfOps.ImagesToPdf(inputs, output, s.PageSize, progress, ct);
                return [output];
            }
            case "interleave-pdf":
            {
                if (inputs.Count != 2)
                {
                    throw new ConversionException("Use exatamente dois PDFs: primeiro o das frentes, depois o dos versos.");
                }
                var output = OutputPaths.WithSuffix(first, "_frente_e_verso", ".pdf", s.OutputDirectory);
                PdfOps.Interleave(inputs[0], inputs[1], s.BackReversed, output);
                progress?.Report(1);
                return [output];
            }
            default:
                throw new ArgumentException($"{toolId} não junta arquivos.", nameof(toolId));
        }
    }, ct);

    /// <summary>
    /// Executa uma ferramenta num PDF. Lista vazia = nada a fazer (ex.: a compressão não reduziria o arquivo).
    /// </summary>
    public static async Task<IReadOnlyList<string>> RunPerFileAsync(string toolId, string input, PdfToolSettings s,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        switch (toolId)
        {
            case "compress-pdf":
            {
                var result = await PdfCompressor.CompressAsync(input,
                    OutputPaths.WithSuffix(input, "_comprimido", ".pdf", s.OutputDirectory), s.Compression, ct).ConfigureAwait(false);
                progress?.Report(1);
                return result.OutputPath is { } path ? [path] : [];
            }
            case "protect-pdf":
            {
                var output = OutputPaths.WithSuffix(input, "_protegido", ".pdf", s.OutputDirectory);
                await PdfSecurity.ProtectAsync(input, output, s.Password, s.AllowPrint, s.AllowCopy, ct).ConfigureAwait(false);
                progress?.Report(1);
                return [output];
            }
            case "unlock-pdf":
            {
                var output = OutputPaths.WithSuffix(input, "_desbloqueado", ".pdf", s.OutputDirectory);
                await PdfSecurity.UnlockAsync(input, output, s.Password, ct).ConfigureAwait(false);
                progress?.Report(1);
                return [output];
            }
        }
        return await Task.Run(() => RunSync(toolId, input, s, progress, ct), ct).ConfigureAwait(false);
    }

    private static IReadOnlyList<string> RunSync(string toolId, string input, PdfToolSettings s, IProgress<double>? progress,
        CancellationToken ct)
    {
        string Single(string suffix) => OutputPaths.WithSuffix(input, suffix, ".pdf", s.OutputDirectory);

        switch (toolId)
        {
            case "split-pdf":
                return PdfOps.Split(input, s.SplitMode, s.Ranges, s.EveryN, Single, progress, ct);
            case "pdf-to-images":
                return PdfOps.ToImages(input, s.RasterFormat, s.Dpi, s.Ranges,
                    (suffix, ext) => OutputPaths.WithSuffix(input, suffix, ext, s.OutputDirectory), progress, ct);
        }

        string output;
        switch (toolId)
        {
            case "delete-pages":
                output = Single("_editado");
                PdfOps.DeletePages(input, s.Ranges, output);
                break;
            case "rotate-pdf":
                output = Single("_girado");
                PdfOps.Rotate(input, s.Rotation, s.Ranges, output);
                break;
            case "page-numbers":
                output = Single("_numerado");
                PdfOps.AddPageNumbers(input, output, s.NumberPosition, s.NumberPattern, 1, s.SkipFirstPage);
                break;
            case "watermark-pdf":
                output = Single("_marca_dagua");
                PdfOps.AddWatermark(input, output, s.WatermarkText, s.WatermarkOpacity, s.WatermarkDiagonal);
                break;
            default:
                throw new ArgumentException($"Ferramenta desconhecida: {toolId}", nameof(toolId));
        }
        progress?.Report(1);
        return [output];
    }
}
