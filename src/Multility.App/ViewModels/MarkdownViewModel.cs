using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Threading;
using Multility.Core;
using Multility.Core.Text;

namespace Multility.App.ViewModels;

/// <summary>Editor Markdown com prévia. Sem arquivo aberto, o texto fica salvo como rascunho local.</summary>
public sealed class MarkdownViewModel : Observable, ITextFileTarget
{
    private static readonly string DraftPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Multility", "rascunho.md");

    private readonly DispatcherTimer _draftTimer;
    private string _text = "";
    private string? _filePath;
    private bool _isDirty;
    private string? _notice;

    public MarkdownViewModel()
    {
        _draftTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _draftTimer.Tick += (_, _) => { _draftTimer.Stop(); SaveDraft(); };
        try { if (File.Exists(DraftPath)) _text = TextFiles.Read(DraftPath); } catch (Exception ex) when (ex is IOException or ConversionException) { }
        NewCommand = new RelayCommand(_ => New());
    }

    public string Text
    {
        get => _text;
        set
        {
            if (!Set(ref _text, value ?? "")) return;
            IsDirty = FilePath is not null;
            if (FilePath is null) { _draftTimer.Stop(); _draftTimer.Start(); }
            Raise(nameof(Info));
        }
    }

    public string? FilePath
    {
        get => _filePath;
        private set { if (Set(ref _filePath, value)) Raise(nameof(DocumentTitle)); }
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set { if (Set(ref _isDirty, value)) Raise(nameof(DocumentTitle)); }
    }

    public string DocumentTitle => (FilePath is null ? "Rascunho" : Path.GetFileName(FilePath)) + (IsDirty ? " •" : "");

    public string Info
    {
        get
        {
            var s = TextStats.Of(Text);
            return $"{s.Words:N0} palavras · {TextStats.FormatDuration(s.ReadingTime)} de leitura";
        }
    }

    public string? Notice { get => _notice; set { if (Set(ref _notice, value)) Raise(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;

    public RelayCommand NewCommand { get; }

    public void LoadFiles(IReadOnlyList<string> files)
    {
        if (files.Count > 0) Open(files[0]);
    }

    public void Open(string path)
    {
        try
        {
            if (FilePath is null) SaveDraft();
            _text = TextFiles.Read(path);
            Raise(nameof(Text));
            Raise(nameof(Info));
            FilePath = path;
            IsDirty = false;
            Notice = null;
        }
        catch (Exception ex) when (ex is ConversionException or IOException or UnauthorizedAccessException)
        {
            Notice = ex is ConversionException ? ex.Message : "Não foi possível abrir: " + ex.Message;
        }
    }

    /// <summary>Salva no arquivo aberto, ou no caminho dado (Salvar como).</summary>
    public bool Save(string? path = null)
    {
        path ??= FilePath;
        if (path is null) return false;
        try
        {
            TextFiles.Write(path, Text);
            if (FilePath is null) TryDeleteDraft();
            FilePath = path;
            IsDirty = false;
            Notice = $"Salvo em {Path.GetFileName(path)}.";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "Não foi possível salvar: " + ex.Message;
            return false;
        }
    }

    public void ExportHtml(string path)
    {
        try
        {
            var title = FilePath is null ? "Documento" : Path.GetFileNameWithoutExtension(FilePath);
            File.WriteAllText(path, MarkdownRenderer.ToHtml(TextOps.Normalize(Text), title), new System.Text.UTF8Encoding(false));
            Notice = $"Exportado: {Path.GetFileName(path)}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "Não foi possível exportar: " + ex.Message;
        }
    }

    public string SuggestedName => FilePath is null ? "nota.md" : Path.GetFileName(FilePath);

    private void New()
    {
        if (FilePath is null && Text.Length > 0) SaveDraft();
        FilePath = null;
        _text = "";
        Raise(nameof(Text));
        Raise(nameof(Info));
        IsDirty = false;
        Notice = null;
        TryDeleteDraft();
    }

    private void SaveDraft()
    {
        if (FilePath is not null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DraftPath)!);
            if (Text.Length == 0) TryDeleteDraft();
            else TextFiles.Write(DraftPath, Text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDeleteDraft()
    {
        try { File.Delete(DraftPath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
