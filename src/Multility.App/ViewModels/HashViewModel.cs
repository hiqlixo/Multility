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
    private IReadOnlyList<HashRow> _rows = [];
    private string? _match;
    private string? _error;

    public HashFileViewModel(string path)
    {
        Path = path;
        Name = System.IO.Path.GetFileName(path);
        SizeText = File.Exists(path) ? ConversionService.FormatSize(new FileInfo(path).Length) : "";
    }

    public string Path { get; }
    public string Name { get; }
    public string SizeText { get; }
    public bool IsBusy { get => _isBusy; set => Set(ref _isBusy, value); }
    public double Progress { get => _progress; set => Set(ref _progress, value); }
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

/// <summary>Hash de arquivo: MD5, SHA-1, SHA-256 e SHA-512, e conferência com um hash colado.</summary>
public sealed class HashViewModel : Observable
{
    private string _expected = "";
    private CancellationTokenSource? _cts;

    public HashViewModel()
    {
        CopyCommand = new RelayCommand(p =>
        {
            if (p is not string s) return;
            try { Clipboard.SetText(s); } catch (System.Runtime.InteropServices.ExternalException) { }
        });
        ClearCommand = new RelayCommand(_ => { _cts?.Cancel(); Files.Clear(); Raise(nameof(HasFiles)); });
        PasteExpectedCommand = new RelayCommand(_ => { if (Clipboard.ContainsText()) Expected = Clipboard.GetText(); });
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

    public async void AddPaths(IEnumerable<string> paths)
    {
        var files = paths.SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p) : [p]).Where(File.Exists).ToList();
        if (files.Count == 0) return;
        _cts ??= new CancellationTokenSource();
        var ct = _cts.Token;
        var items = files.Select(f => new HashFileViewModel(f)).ToList();
        foreach (var item in items) Files.Insert(0, item);
        Raise(nameof(HasFiles));

        foreach (var item in items)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                var progress = new Progress<double>(v => item.Progress = v * 100);
                var h = await Task.Run(() => FileHasher.ComputeAsync(item.Path, progress, ct), ct);
                item.Hashes = h;
                item.Rows = h.All.Select(x => new HashRow(x.Name, x.Value)).ToList();
                item.Compare(Expected);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                item.Error = "Não foi possível ler: " + ex.Message;
            }
            finally
            {
                item.IsBusy = false;
            }
        }

        if (ct.IsCancellationRequested) { _cts.Dispose(); _cts = null; }
    }
}
