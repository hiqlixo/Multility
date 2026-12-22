using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Multility.Core;
using Multility.Core.Security;
using Multility.Core.Tools;

namespace Multility.App.ViewModels;

/// <summary>Remover metadados de imagens, PDFs e documentos do Office, em lote.</summary>
public sealed class MetadataToolViewModel() : FileToolViewModel(ToolCatalog.ById("strip-metadata")!)
{
    public override bool IsCombined => false;
    protected override string Verb => "Remover metadados";
    protected override (string One, string Many) Noun => ("arquivo", "arquivos");

    public override string DropHint => "Solte fotos, PDFs ou documentos · ou ";

    public override string BrowseFilter =>
        "Imagens, PDF e Office|*.jpg;*.jpeg;*.png;*.webp;*.heic;*.heif;*.tif;*.tiff;*.avif;*.pdf;*.docx;*.xlsx;*.pptx;*.docm;*.xlsm;*.pptm|Todos os arquivos|*.*";

    protected override Task<IReadOnlyList<string>> RunCombinedAsync(IReadOnlyList<string> inputs, IProgress<double> progress,
        CancellationToken ct) => throw new NotSupportedException();

    protected override Task<IReadOnlyList<string>> RunOneAsync(string input, IProgress<double> progress, CancellationToken ct) =>
        Task.Run<IReadOnlyList<string>>(() =>
        {
            if (FileKinds.Detect(input) == FileKind.Document && !MetadataStripper.IsOffice(input))
                throw new ConversionException("Formato antigo do Office (.doc/.xls/.ppt) ou ODT: salve como .docx/.xlsx/.pptx antes.");
            var ext = FileKinds.Detect(input) == FileKind.Image ? Core.Images.ImageOps.KeepExtension(input) : Path.GetExtension(input);
            var output = OutputPaths.WithSuffix(input, "_sem_metadados", ext, null);
            MetadataStripper.Strip(input, output);
            progress.Report(1);
            return [output];
        }, ct);
}
