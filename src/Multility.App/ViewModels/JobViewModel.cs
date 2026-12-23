using System.IO;
using System.Collections.Generic;
using System.Windows.Media;
using Multility.Core;

namespace Multility.App.ViewModels;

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
    private string? _warning;

    private static readonly Dictionary<string, (Brush, Brush)> Tints = [];

    private static (Brush, Brush) TintFor(FileKind kind)
    {
        var category = kind switch
        {
            FileKind.Image => "images",
            FileKind.Pdf => "pdf",
            FileKind.Audio or FileKind.Video => "media",
            FileKind.Text => "text",
            _ => "utilities",
        };
        if (Tints.TryGetValue(category, out var tint)) return tint;
        var accent = Core.Tools.ToolCatalog.Category(category).Accent;
        return Tints[category] = (ShellViewModel.BrushFrom(accent), ShellViewModel.BrushFrom(accent, 0x26));
    }

    /// <summary>Item de fila de ferramenta que não usa <see cref="MediaKind"/> (ex.: PDF).</summary>
    public JobViewModel(string path, bool supported, string unsupportedText = "Não suportado") : this(path)
    {
        IsSupported = supported;
        _state = supported ? JobState.Pending : JobState.Skipped;
        _status = supported ? "Na fila" : unsupportedText;
    }

    public JobViewModel(string path)
    {
        Path = path;
        Name = System.IO.Path.GetFileName(path);
        Badge = Formats.Badge(path);
        Kind = Formats.KindOf(path);
        InputBytes = File.Exists(path) ? new FileInfo(path).Length : 0;
        _sizeText = ConversionService.FormatSize(InputBytes);
        (Tint, TintSoft) = TintFor(FileKinds.Detect(path));
        IsSupported = Kind != MediaKind.Unknown;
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

    /// <summary>Cor do selo da extensão: a da categoria do tipo do arquivo, como na barra lateral.</summary>
    public Brush Tint { get; }
    public Brush TintSoft { get; }
    public long InputBytes { get; }
    public bool IsSupported { get; }

    /// <summary>Formato pedido para este item, nas conversões rápidas (a aba Conversor escolhe por tipo).</summary>
    public string? Target { get; init; }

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

    /// <summary>Aviso de uma conversão que deu certo (ou que não precisou mudar nada), mostrado abaixo do nome.</summary>
    public string? Warning
    {
        get => _warning;
        set
        {
            if (Set(ref _warning, value)) Raise(nameof(HasWarning));
        }
    }

    public bool HasWarning => !string.IsNullOrEmpty(Warning);

    public void Reset()
    {
        if (!IsSupported) return;
        Warning = null;
        Progress = 0;
        State = JobState.Pending;
        Status = "Na fila";
        Error = null;
        OutputPath = null;
        SizeText = ConversionService.FormatSize(InputBytes);
    }
}
