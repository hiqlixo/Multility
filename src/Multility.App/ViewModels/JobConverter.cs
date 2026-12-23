using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Multility.Core;

namespace Multility.App.ViewModels;

/// <summary>
/// Converte um item de fila e atualiza o estado mostrado na tela. Os limites de paralelismo são do app inteiro:
/// valem para a aba Conversor e para as conversões rápidas ao mesmo tempo.
/// </summary>
internal static class JobConverter
{
    // Imagens em paralelo (no máximo 4: uma foto de 50 MP ocupa 200 MB e o ImageMagick já usa vários núcleos);
    // áudio e vídeo (o FFmpeg também usa vários núcleos) dois por vez; PDFs um por vez (o PDFium não é paralelo).
    private static readonly SemaphoreSlim ImageGate = new(Math.Clamp(Environment.ProcessorCount / 2, 2, 4));
    private static readonly SemaphoreSlim MediaGate = new(2);
    private static readonly SemaphoreSlim PdfGate = new(1);
    // Fotos RAW: a revelação de uma foto de 45 MP passa de 600 MB de memória; no máximo duas por vez.
    private static readonly SemaphoreSlim RawGate = new(2);
    private static readonly SemaphoreSlim MarkupGate = new(1); // Markdown/HTML → PDF: um WebView2 por vez

    /// <summary>Não lança: erro e cancelamento ficam no estado do item. Chamar na thread da interface.</summary>
    /// <returns>Tamanho total gerado, ou null se nada foi criado.</returns>
    public static async Task<long?> RunAsync(JobViewModel job, OutputFormat format, ConversionOptions options, CancellationToken ct)
    {
        var kind = AutoConvert.Detect(job.Path);
        var gate = kind switch
        {
            SourceKind.Image when Formats.IsCameraRaw(job.Path) => RawGate,
            SourceKind.Image => ImageGate,
            SourceKind.Pdf => PdfGate,
            SourceKind.Markup => MarkupGate,
            _ => MediaGate,
        };

        var entered = false;
        try
        {
            await gate.WaitAsync(ct).ConfigureAwait(true);
            entered = true;
            ct.ThrowIfCancellationRequested();
            job.State = JobState.Running;
            job.Status = "Convertendo…";
            var progress = new Progress<double>(v =>
            {
                if (job.IsFinished) return; // aviso atrasado: não troca "Concluído" por "100%"
                job.Progress = v * 100;
                job.Status = $"{v:P0}";
            });
            string? note = null; // aviso da conversão (ex.: caracteres trocados por "?" no ANSI)
            var outputs = await AutoConvert.ConvertAsync(job.Path, format, options with { Note = n => note = n }, progress, ct)
                .ConfigureAwait(true);
            job.Warning = note;
            job.OutputPath = outputs.Count > 0 ? outputs[0] : null;
            job.Progress = 100;
            if (outputs.Count == 0)
            {
                // Nada a mudar (ex.: o texto já estava em UTF-8): o aviso diz por quê.
                job.State = JobState.Skipped;
                job.Status = "Sem mudança";
                job.SizeText = ConversionService.FormatSize(job.InputBytes);
                return null;
            }
            var outBytes = outputs.Sum(p => File.Exists(p) ? new FileInfo(p).Length : 0);
            job.State = JobState.Done;
            job.Status = outputs.Count == 1 ? "Concluído" : $"{outputs.Count} {(kind == SourceKind.Pdf ? "imagens" : "arquivos")}";
            job.SizeText = $"{ConversionService.FormatSize(job.InputBytes)} → {ConversionService.FormatSize(outBytes)}";
            return outBytes;
        }
        catch (OperationCanceledException)
        {
            job.State = JobState.Canceled;
            job.Status = "Cancelado";
            return null;
        }
        catch (Exception ex)
        {
            job.State = JobState.Failed;
            job.Status = "Erro";
            job.Error = FriendlyErrors.Describe(ex);
            return null;
        }
        finally
        {
            if (entered) gate.Release();
        }
    }
}
