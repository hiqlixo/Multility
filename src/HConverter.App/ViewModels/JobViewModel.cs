using System.IO;
using HConverter.Core;

namespace HConverter.App.ViewModels;

public enum JobState
{
    Pending,
    Running,
    Done,
    Failed,
    Skipped,
    Canceled,
}

public sealed class JobViewModel : Observable
{
    private double _progress;
    private JobState _state = JobState.Pending;
    private string _status = "Na fila";
    private string _sizeText;
    private string? _outputPath;
    private string? _error;

    public JobViewModel(string path)
    {
        Path = path;
        Name = System.IO.Path.GetFileName(path);
        Badge = Formats.Badge(path);
        Kind = Formats.KindOf(path);
        InputBytes = File.Exists(path) ? new FileInfo(path).Length : 0;
        _sizeText = ConversionService.FormatSize(InputBytes);
        if (Kind == MediaKind.Unknown)
        {
            _state = JobState.Skipped;
            _status = "Não suportado";
        }
    }

    public string Path { get; }
    public string Name { get; }
    public string Badge { get; }
    public MediaKind Kind { get; }
    public long InputBytes { get; }

    public double Progress { get => _progress; set => Set(ref _progress, value); }

    public JobState State
    {
        get => _state;
        set
        {
            if (Set(ref _state, value)) Raise(nameof(IsFinished));
        }
    }

    public bool IsFinished => State is JobState.Done or JobState.Failed or JobState.Skipped or JobState.Canceled;

    public string Status { get => _status; set => Set(ref _status, value); }

    public string SizeText { get => _sizeText; set => Set(ref _sizeText, value); }

    public string? OutputPath { get => _outputPath; set => Set(ref _outputPath, value); }

    /// <summary>Mensagem completa do erro, mostrada como dica ao passar o mouse.</summary>
    public string? Error { get => _error; set => Set(ref _error, value); }

    public void Reset()
    {
        if (Kind == MediaKind.Unknown) return;
        Progress = 0;
        State = JobState.Pending;
        Status = "Na fila";
        Error = null;
        OutputPath = null;
        SizeText = ConversionService.FormatSize(InputBytes);
    }
}
