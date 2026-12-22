using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Multility.Core;
using Multility.Core.Security;

namespace Multility.App.ViewModels;

public sealed class HashRow(string name, string value)
{
    public string Name { get; } = name;
    public string Value { get; } = value;
}

public sealed class HashFileViewModel : Observable
{
    private bool _isBusy = true;
    private double _progress;
    private string _status = "Na fila";
    private IReadOnlyList<HashRow> _rows = [];
    private string? _match;
    private string? _error;

    public HashFileViewModel(string path)
    {
        Path = path;
        Name = System.IO.Path.GetFileName(path);
        try { SizeText = ConversionService.FormatSize(new FileInfo(path).Length); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SizeText = ""; }
        CancelCommand = new RelayCommand(_ => Cancellation.Cancel(), _ => IsBusy);
    }

    public string Path { get; }
    public string Name { get; }
    public string SizeText { get; }
    /// <summary>Cancela só este arquivo (o botão no cartão); "Limpar lista" cancela todos.</summary>
    public CancellationTokenSource Cancellation { get; } = new();
    public RelayCommand CancelCommand { get; }
    public bool IsBusy { get => _isBusy; set => Set(ref _isBusy, value); }
    public double Progress { get => _progress; set => Set(ref _progress, value); }
    /// <summary>"Na fila", "Calculando… 37%" enquanto trabalha.</summary>
    public string Status { get => _status; set => Set(ref _status, value); }
    public IReadOnlyList<HashRow> Rows { get => _rows; set => Set(ref _rows, value); }
    public FileHashes? Hashes { get; set; }
    public string? Error { get => _error; set { if (Set(ref _error, value)) Raise(nameof(HasError)); } }
    public bool HasError => Error is not null;

    /// <summary>"confere", "não confere" ou nada (sem hash esperado).</summary>
    public string? Match { get => _match; set { if (Set(ref _match, value)) { Raise(nameof(HasMatch)); Raise(nameof(IsMatch)); } } }
    public bool HasMatch => Match is not null;
    public bool IsMatch { get; private set; }

    public void Compare(string expected)
    {
        if (Hashes is null || FileHasher.NormalizeHex(expected).Length == 0) { IsMatch = false; Match = null; return; }
        var algo = Hashes.Match(expected);
        IsMatch = algo is not null;
        Match = algo is not null ? $"✓ Confere ({algo})" : "✗ Não confere com nenhum dos hashes";
        Raise(nameof(IsMatch));
    }
}

/// <summary>
/// Hash de arquivo: MD5, SHA-1, SHA-256 e SHA-512, e conferência com um hash colado. Os arquivos entram numa fila e são
/// lidos um por vez, fora da thread da tela; cada um pode ser cancelado (arquivos de vários GB levam minutos).
/// </summary>
public sealed class HashViewModel : Observable
{
    private readonly Queue<HashFileViewModel> _queue = new();
    private string _expected = "";
    private bool _running;

    public HashViewModel()
    {
        CopyCommand = new RelayCommand(p =>
        {
            if (p is not string s) return;
            try { Clipboard.SetText(s); } catch (System.Runtime.InteropServices.ExternalException) { }
        });
        ClearCommand = new RelayCommand(_ => Clear());
        PasteExpectedCommand = new RelayCommand(_ =>
        {
            try { if (Clipboard.ContainsText()) Expected = Clipboard.GetText(); }
            catch (System.Runtime.InteropServices.ExternalException) { }
        });
    }

    public ObservableCollection<HashFileViewModel> Files { get; } = [];
    public bool HasFiles => Files.Count > 0;

    public string Expected
    {
        get => _expected;
        set
        {
            if (!Set(ref _expected, value ?? "")) return;
            foreach (var f in Files) f.Compare(_expected);
        }
    }

    public RelayCommand CopyCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand PasteExpectedCommand { get; }

    public void AddPaths(IEnumerable<string> paths)
    {
        var files = new List<string>();
        foreach (var p in paths)
        {
            try
            {
                if (Directory.Exists(p)) files.AddRange(Directory.EnumerateFiles(p));
                else if (File.Exists(p)) files.Add(p);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Pasta sem permissão: ignora e segue com o resto.
            }
        }
        if (files.Count == 0) return;
        foreach (var f in files)
        {
            var item = new HashFileViewModel(f);
            Files.Insert(0, item);
            _queue.Enqueue(item);
        }
        Raise(nameof(HasFiles));
        _ = ProcessQueueAsync();
    }

    private void Clear()
    {
        foreach (var f in Files) f.Cancellation.Cancel();
        _queue.Clear();
        Files.Clear();
        Raise(nameof(HasFiles));
    }

    private async Task ProcessQueueAsync()
    {
        if (_running) return;
        _running = true;
        try
        {
            while (_queue.TryDequeue(out var item))
            {
                var ct = item.Cancellation.Token;
                try
                {
                    ct.ThrowIfCancellationRequested();
                    item.Status = "Calculando…";
                    var progress = new Progress<double>(v =>
                    {
                        // O Progress entrega depois, na thread da tela: ignora avisos que chegam após o fim.
                        if (!item.IsBusy || ct.IsCancellationRequested) return;
                        item.Progress = v * 100;
                        item.Status = $"Calculando… {v * 100:0}%";
                    });
                    var h = await Task.Run(() => FileHasher.ComputeAsync(item.Path, progress, ct), ct);
                    item.Hashes = h;
                    item.Rows = h.All.Select(x => new HashRow(x.Name, x.Value)).ToList();
                    item.Compare(Expected);
                }
                catch (OperationCanceledException)
                {
                    item.Error = "Cancelado.";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    item.Error = ex is UnauthorizedAccessException
                        ? "Sem permissão para ler este arquivo."
                        : "Não foi possível ler (o arquivo está em uso ou foi removido?): " + ex.Message;
                }
                catch (Exception ex)
                {
                    // Qualquer outra falha fica no cartão do arquivo; a fila segue com os próximos.
                    item.Error = "Não foi possível calcular: " + ex.Message;
                }
                finally
                {
                    item.IsBusy = false;
                    item.Status = "";
                }
            }
        }
        finally
        {
            _running = false;
        }
    }
}
