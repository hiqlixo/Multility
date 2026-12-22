using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Multility.Core;
using Multility.Core.Text;

namespace Multility.App.ViewModels;

/// <summary>
/// Editor Markdown com prévia. Sem arquivo aberto, o texto fica salvo como rascunho local (gravado sozinho).
/// Com arquivo aberto, trocar de arquivo, "Novo" ou sair do app perguntam antes de descartar alterações não salvas.
/// </summary>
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
        _text = ReadDraft();
        NewCommand = new RelayCommand(_ => New());
        _infoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _infoTimer.Tick += (_, _) => { _infoTimer.Stop(); UpdateInfo(); };
        UpdateInfo();
        // Fechar o app logo depois de digitar não pode perder o rascunho (o timer ainda não disparou).
        if (Application.Current is { } app) app.Dispatcher.ShutdownStarted += (_, _) => { if (_draftTimer.IsEnabled) SaveDraft(); };
    }

    private readonly DispatcherTimer _infoTimer;
    private string _info = "";

    private static string ReadDraft()
    {
        try { return File.Exists(DraftPath) ? TextFiles.Read(DraftPath) : ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ConversionException) { return ""; }
    }

    public string Text
    {
        get => _text;
        set
        {
            if (!Set(ref _text, value ?? "")) return;
            IsDirty = FilePath is not null;
            if (FilePath is null) { _draftTimer.Stop(); _draftTimer.Start(); }
            // Contar palavras de um texto grande a cada tecla travaria a digitação.
            _infoTimer.Stop();
            if (_text.Length < LiveWork.ImmediateLimit) UpdateInfo(); else _infoTimer.Start();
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

    public string Info { get => _info; private set => Set(ref _info, value); }

    private void UpdateInfo()
    {
        var s = TextStats.Of(Text);
        Info = $"{s.Words:N0} {(s.Words == 1 ? "palavra" : "palavras")} · {TextStats.FormatDuration(s.ReadingTime)} de leitura";
    }

    public string? Notice { get => _notice; set { if (Set(ref _notice, value)) Raise(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;

    public RelayCommand NewCommand { get; }

    public void LoadFiles(IReadOnlyList<string> files)
    {
        if (files.Count > 0) Open(files[0]);
    }

    /// <summary>
    /// Antes de trocar de documento ou sair: se o arquivo aberto tem alterações não salvas, pergunta se salva.
    /// false = o usuário cancelou (ou salvar falhou) e nada deve ser descartado. O rascunho não pergunta: é gravado sozinho.
    /// </summary>
    public bool ConfirmDiscardChanges()
    {
        if (FilePath is null)
        {
            _draftTimer.Stop();
            SaveDraft();
            return true;
        }
        if (!IsDirty) return true;
        var answer = MessageBox.Show(Owner(), $"Salvar as alterações em {Path.GetFileName(FilePath)}?", "Editor Markdown",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
        return answer switch
        {
            MessageBoxResult.Yes => Save(),
            MessageBoxResult.No => true,
            _ => false,
        };
    }

    private static Window? Owner() => Application.Current?.MainWindow is { IsVisible: true } w ? w : null;

    public void Open(string path)
    {
        if (FilePath is not null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(FilePath), StringComparison.OrdinalIgnoreCase) && !IsDirty)
            return;
        if (!ConfirmDiscardChanges()) return;
        try
        {
            var text = TextFiles.Read(path);
            _text = text;
            Raise(nameof(Text));
            UpdateInfo();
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

    /// <summary>
    /// Com um arquivo aberto, volta ao rascunho (o que ficou guardado antes de abrir o arquivo reaparece, nada some).
    /// No rascunho com texto, pergunta antes de apagá-lo para começar em branco.
    /// </summary>
    private void New()
    {
        if (FilePath is not null)
        {
            if (!ConfirmDiscardChanges()) return;
            FilePath = null;
            IsDirty = false;
            _text = ReadDraft();
            Raise(nameof(Text));
            UpdateInfo();
            Notice = _text.Length > 0 ? "Este é o rascunho que estava guardado. Clique em Novo de novo para começar em branco." : null;
            return;
        }
        if (Text.Trim().Length > 0)
        {
            var answer = MessageBox.Show(Owner(), "Apagar o rascunho e começar em branco?\n\nPara guardar o texto, use Salvar como… antes.",
                "Editor Markdown", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
            if (answer != MessageBoxResult.OK) return;
        }
        _draftTimer.Stop();
        _text = "";
        Raise(nameof(Text));
        UpdateInfo();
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
