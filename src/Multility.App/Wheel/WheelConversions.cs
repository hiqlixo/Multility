using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Multility.App.ViewModels;
using Multility.Core;

namespace Multility.App.Wheel;

/// <summary>
/// Converte o que foi solto numa fatia, com fila própria: a fila aberta na aba Conversor não muda.
/// Um lote por vez; os seguintes esperam. O andamento aparece no aviso do canto da tela.
/// </summary>
internal sealed class WheelConversions
{
    private readonly SemaphoreSlim _gate = new(1);
    private WheelToast? _toast;
    private int _pending;

    public bool IsBusy => _pending > 0;

    /// <param name="settings">Aba Conversor: valem a qualidade, os metadados e a pasta de saída escolhidos nela.</param>
    public async Task RunAsync(ConverterViewModel settings, IReadOnlyList<string> files, WheelOption option)
    {
        var format = option.Detail is null ? option.Label : $"{option.Label} ({option.Detail})";
        var what = files.Count == 1 ? Path.GetFileName(files[0]) : $"{files.Count} arquivos";
        var toast = _toast ??= new WheelToast();
        var item = toast.Add($"Convertendo para {format}", what, option.FormatId);
        _pending++;
        try
        {
            await _gate.WaitAsync();
            try
            {
                var queue = new ConverterViewModel
                {
                    Quality = settings.Quality,
                    StripMetadata = settings.StripMetadata,
                    KeepBesideOriginal = settings.KeepBesideOriginal,
                    OutputFolder = settings.OutputFolder,
                };
                queue.Configure(AutoConvert.Order.ToDictionary(k => k, _ => option.FormatId));
                queue.AddPaths(files);
                foreach (var job in queue.Jobs)
                {
                    job.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(JobViewModel.Progress)) item.Progress = queue.Jobs.Average(j => j.Progress);
                    };
                }
                await queue.ConvertAllAsync();
                Finish(item, queue, format, what);
            }
            finally { _gate.Release(); }
        }
        catch (Exception ex)
        {
            // O erro de cada arquivo já é tratado na fila; aqui é o inesperado, que não pode deixar o aviso rodando para sempre.
            item.Finish($"Não foi possível converter para {format}", FriendlyErrors.Describe(ex), null, hasError: true);
        }
        finally { _pending--; }
        _ = toast.RemoveLaterAsync(item, TimeSpan.FromSeconds(item.HasError ? 15 : 6));
    }

    private static void Finish(WheelToastItem item, ConverterViewModel queue, string format, string what)
    {
        var done = queue.Jobs.Where(j => j.State == JobState.Done).ToList();
        var problem = queue.Jobs.FirstOrDefault(j => j.State == JobState.Failed);
        var notes = queue.Jobs.Select(j => j.Warning).FirstOrDefault(w => !string.IsNullOrEmpty(w));
        var output = done.FirstOrDefault()?.OutputPath;

        if (problem is not null)
        {
            var failed = queue.Jobs.Count(j => j.State == JobState.Failed);
            var title = queue.Jobs.Count == 1 ? $"Não foi possível converter para {format}" : $"{done.Count} convertido(s), {failed} com erro";
            item.Finish(title, $"{problem.Name}: {problem.Error}", output, hasError: true);
        }
        else if (done.Count == 0)
        {
            item.Finish("Nada a converter", notes ?? what, null, hasError: false);
        }
        else
        {
            var name = done.Count == 1 && output is not null ? Path.GetFileName(output) : $"{done.Count} arquivos em {format}";
            item.Finish("Conversão concluída", notes is null ? name : $"{name}. {notes}", output, hasError: false);
        }
    }
}
