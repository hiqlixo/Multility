using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Multility.Core;
using Multility.Core.Pdf;

namespace Multility.App.ViewModels;

/// <summary>Página na tela "Organizar páginas".</summary>
public sealed class PdfPageItem : Observable
{
    private BitmapSource? _thumbnail;
    private int _rotation;
    private bool _isSelected;

    public PdfPageItem(int sourcePage) => SourcePage = sourcePage;

    /// <summary>Número da página no PDF original (a partir de 1).</summary>
    public int SourcePage { get; }
    public BitmapSource? Thumbnail { get => _thumbnail; set => Set(ref _thumbnail, value); }

    /// <summary>Rotação extra escolhida aqui, em graus (0, 90, 180, 270).</summary>
    public int Rotation
    {
        get => _rotation;
        set
        {
            if (Set(ref _rotation, ((value % 360) + 360) % 360)) Raise(nameof(IsRotated));
        }
    }

    public bool IsRotated => Rotation != 0;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public string Label => $"Pág. {SourcePage}";
}

/// <summary>Organizar páginas de um PDF: arrastar para reordenar, girar e excluir, com miniaturas.</summary>
public sealed class PdfPagesViewModel : Observable
{
    private string? _path;
    private string _status = "";
    private bool _isLoading;
    private bool _isSaving;
    private string? _resultPath;
    private string _resultText = "";
    private bool _resultIsError;
    private CancellationTokenSource? _loadCts;

    public PdfPagesViewModel()
    {
        Pages.CollectionChanged += (_, _) => RaiseState();
        SaveCommand = new RelayCommand(async _ => await SaveAsync(), _ => CanSave);
        ResetCommand = new RelayCommand(async _ => { if (_path is not null) await LoadAsync(_path); }, _ => _path is not null && !IsBusy);
        RotateCommand = new RelayCommand(p => { if (p is PdfPageItem i) { i.Rotation += 90; Changed(); } });
        DeleteCommand = new RelayCommand(p => { if (p is PdfPageItem i && !IsBusy) { Pages.Remove(i); Changed(); } });
        RotateSelectedCommand = new RelayCommand(_ => { foreach (var i in Selected) i.Rotation += 90; Changed(); }, _ => Selected.Any());
        DeleteSelectedCommand = new RelayCommand(_ => DeleteSelected(), _ => Selected.Any() && !IsBusy);
        RevealCommand = new RelayCommand(_ =>
        {
            if (ResultPath is { } p && File.Exists(p))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{p}\"") { UseShellExecute = true });
            }
        });
    }

    public ObservableCollection<PdfPageItem> Pages { get; } = [];

    public string FileName => _path is null ? "" : Path.GetFileName(_path);
    public bool HasFile => _path is not null;
    public string Status { get => _status; private set => Set(ref _status, value); }
    public bool IsLoading { get => _isLoading; private set { if (Set(ref _isLoading, value)) RaiseState(); } }
    public bool IsSaving { get => _isSaving; private set { if (Set(ref _isSaving, value)) RaiseState(); } }
    public bool IsBusy => IsLoading || IsSaving;
    public bool CanSave => HasFile && Pages.Count > 0 && !IsBusy;
    public string SaveLabel => IsSaving ? "Salvando…" : $"Salvar PDF · {Pages.Count} pág.";

    public string? ResultPath { get => _resultPath; private set { if (Set(ref _resultPath, value)) Raise(nameof(HasResultPath)); } }
    public bool HasResultPath => ResultPath is not null;
    public string ResultText { get => _resultText; private set { if (Set(ref _resultText, value)) Raise(nameof(HasResult)); } }
    public bool HasResult => ResultText.Length > 0;
    public bool ResultIsError { get => _resultIsError; private set => Set(ref _resultIsError, value); }

    public RelayCommand SaveCommand { get; }
    public RelayCommand ResetCommand { get; }
    public RelayCommand RotateCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand RotateSelectedCommand { get; }
    public RelayCommand DeleteSelectedCommand { get; }
    public RelayCommand RevealCommand { get; }

    private IEnumerable<PdfPageItem> Selected => Pages.Where(p => p.IsSelected);

    /// <summary>Abre o primeiro PDF da lista (esta ferramenta trabalha com um arquivo por vez).</summary>
    public void AddPaths(IEnumerable<string> paths)
    {
        var pdf = paths.FirstOrDefault(p => FileKinds.Detect(p) == FileKind.Pdf && File.Exists(p));
        if (pdf is not null && !IsSaving) _ = LoadAsync(pdf);
    }

    public async Task LoadAsync(string path)
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        _path = path;
        Pages.Clear();
        ClearResult();
        Raise(nameof(FileName));
        Raise(nameof(HasFile));
        IsLoading = true;
        Status = "Lendo páginas…";

        try
        {
            var bytes = await File.ReadAllBytesAsync(path, cts.Token);
            var count = await Task.Run(() => PdfOps.PageCount(path), cts.Token);
            var items = Enumerable.Range(1, count).Select(n => new PdfPageItem(n)).ToList();
            foreach (var item in items) Pages.Add(item);
            Status = count == 1 ? "1 página" : $"{count} páginas";

            // Miniaturas em segundo plano, na ordem; a tela já pode ser usada enquanto carregam.
            foreach (var item in items)
            {
                cts.Token.ThrowIfCancellationRequested();
                var png = await Task.Run(() => PdfOps.Thumbnail(bytes, item.SourcePage - 1, 240), cts.Token);
                item.Thumbnail = Decode(png);
            }
        }
        catch (OperationCanceledException)
        {
            // Outro arquivo foi aberto.
        }
        catch (Exception ex)
        {
            Pages.Clear();
            ShowError(ex is ConversionException ? ex.Message : "Não foi possível abrir o PDF: " + ex.Message);
            Status = "";
        }
        finally
        {
            if (ReferenceEquals(cts, _loadCts)) IsLoading = false;
        }
    }

    /// <summary>Move uma página para a posição de outra (arrastar e soltar).</summary>
    public void MovePage(PdfPageItem item, int newIndex)
    {
        var old = Pages.IndexOf(item);
        if (old < 0 || IsBusy) return;
        newIndex = Math.Clamp(newIndex, 0, Pages.Count - 1);
        if (newIndex == old) return;
        Pages.Move(old, newIndex);
        Changed();
    }

    public void DeleteSelected()
    {
        foreach (var item in Selected.ToList()) Pages.Remove(item);
        Changed();
    }

    private async Task SaveAsync()
    {
        if (_path is null) return;
        var source = _path;
        var plan = Pages.Select(p => (p.SourcePage, p.Rotation)).ToList();
        IsSaving = true;
        ClearResult();
        try
        {
            var output = OutputPaths.WithSuffix(source, "_organizado", ".pdf");
            await Task.Run(() => PdfOps.Rearrange(source, plan, output));
            ResultIsError = false;
            ResultPath = output;
            ResultText = $"Pronto: {Path.GetFileName(output)} ({plan.Count} pág., {ConversionService.FormatSize(new FileInfo(output).Length)})";
        }
        catch (Exception ex)
        {
            ShowError(ex is ConversionException ? ex.Message : "Erro inesperado: " + ex.Message);
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void Changed()
    {
        ClearResult();
        RaiseState();
    }

    private void ShowError(string message)
    {
        ResultIsError = true;
        ResultPath = null;
        ResultText = message;
    }

    private void ClearResult()
    {
        ResultIsError = false;
        ResultPath = null;
        ResultText = "";
    }

    private void RaiseState()
    {
        Raise(nameof(IsBusy));
        Raise(nameof(CanSave));
        Raise(nameof(SaveLabel));
        // Comandos só reavaliam CanExecute com entrada do usuário; avisa quando o estado muda sozinho (fim do carregamento).
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private static BitmapSource Decode(byte[] png)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        return image;
    }
}
