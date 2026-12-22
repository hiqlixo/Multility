using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Multility.Core;
using Multility.Core.Text;

namespace Multility.App.ViewModels;

/// <summary>Recebe arquivos de texto soltos na janela ou colados.</summary>
public interface ITextFileTarget
{
    void LoadFiles(IReadOnlyList<string> files);
}

public sealed record DiffLineViewModel(DiffKind Kind, string OldNumber, string NewNumber, IReadOnlyList<DiffPiece> Pieces)
{
    public string Sign => Kind switch { DiffKind.Added => "+", DiffKind.Removed => "−", _ => "" };
}

/// <summary>Comparar textos: duas versões e o que mudou, por linha e por palavra.</summary>
public sealed class DiffViewModel : Observable, ITextFileTarget
{
    private string _old = "";
    private string _new = "";
    private bool _ignoreCase;
    private bool _ignoreWhitespace = true;
    private bool _onlyChanges;
    private IReadOnlyList<DiffLineViewModel> _lines = [];
    private string _summary = "";
    private string? _notice;
    private string _oldTitle = "Original";
    private string _newTitle = "Nova versão";
    private readonly LiveWork _work = new();

    public DiffViewModel()
    {
        SwapCommand = new RelayCommand(_ =>
        {
            // Os nomes de arquivo acompanham o texto; os títulos padrão ficam no lugar.
            var (oldTitle, newTitle) = (OldTitle, NewTitle);
            OldTitle = newTitle == "Nova versão" ? "Original" : newTitle;
            NewTitle = oldTitle == "Original" ? "Nova versão" : oldTitle;
            (Old, New) = (New, Old);
        });
        ClearCommand = new RelayCommand(_ => { Old = New = ""; OldTitle = "Original"; NewTitle = "Nova versão"; });
        _work.BusyChanged += busy => { if (busy) Summary = "Comparando…"; };
    }

    public string Old { get => _old; set { if (Set(ref _old, value ?? "")) Recompute(); } }
    public string New { get => _new; set { if (Set(ref _new, value ?? "")) Recompute(); } }
    public string OldTitle { get => _oldTitle; private set => Set(ref _oldTitle, value); }
    public string NewTitle { get => _newTitle; private set => Set(ref _newTitle, value); }
    public bool IgnoreCase { get => _ignoreCase; set { if (Set(ref _ignoreCase, value)) Recompute(); } }
    public bool IgnoreWhitespace { get => _ignoreWhitespace; set { if (Set(ref _ignoreWhitespace, value)) Recompute(); } }
    public bool OnlyChanges { get => _onlyChanges; set { if (Set(ref _onlyChanges, value)) Recompute(); } }
    public IReadOnlyList<DiffLineViewModel> Lines { get => _lines; private set => Set(ref _lines, value); }
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public string? Notice { get => _notice; private set { if (Set(ref _notice, value)) Raise(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;

    public RelayCommand SwapCommand { get; }
    public RelayCommand ClearCommand { get; }

    /// <summary>Um arquivo vai para a caixa vazia (primeiro a original); dois preenchem as duas.</summary>
    public void LoadFiles(IReadOnlyList<string> files)
    {
        try
        {
            if (files.Count >= 2)
            {
                Old = TextFiles.Read(files[0]); OldTitle = Path.GetFileName(files[0]);
                New = TextFiles.Read(files[1]); NewTitle = Path.GetFileName(files[1]);
            }
            else if (files.Count == 1)
            {
                var text = TextFiles.Read(files[0]);
                if (Old.Length == 0 || New.Length > 0) { Old = text; OldTitle = Path.GetFileName(files[0]); }
                else { New = text; NewTitle = Path.GetFileName(files[0]); }
            }
            Notice = null;
        }
        catch (Exception ex) when (ex is ConversionException or IOException or UnauthorizedAccessException)
        {
            Notice = ex is ConversionException ? ex.Message : "Não foi possível abrir: " + ex.Message;
        }
    }

    public void LoadOld(string path) => Load(path, t => { Old = t; OldTitle = Path.GetFileName(path); });
    public void LoadNew(string path) => Load(path, t => { New = t; NewTitle = Path.GetFileName(path); });

    private void Load(string path, Action<string> apply)
    {
        try { apply(TextFiles.Read(path)); Notice = null; }
        catch (Exception ex) when (ex is ConversionException or IOException or UnauthorizedAccessException)
        {
            Notice = ex is ConversionException ? ex.Message : "Não foi possível abrir: " + ex.Message;
        }
    }

    private void Recompute()
    {
        if (Old.Length == 0 && New.Length == 0)
        {
            _work.Cancel();
            Lines = [];
            Summary = "Cole as duas versões para ver as diferenças.";
            return;
        }
        // Copia o que o cálculo usa; textos grandes são comparados em segundo plano.
        var (oldText, newText, ignoreCase, ignoreWhitespace, onlyChanges) = (Old, New, IgnoreCase, IgnoreWhitespace, OnlyChanges);
        _work.Run(oldText.Length + newText.Length, () =>
        {
            var r = TextDiff.Compare(oldText, newText, ignoreCase, ignoreWhitespace);
            IEnumerable<DiffLine> lines = r.Lines;
            if (onlyChanges) lines = lines.Where(l => l.Kind != DiffKind.Equal);
            var rows = lines.Select(l => new DiffLineViewModel(l.Kind, l.OldNumber?.ToString() ?? "", l.NewNumber?.ToString() ?? "", l.Pieces))
                .ToList();
            var summary = r.Identical
                ? "Os textos são iguais."
                : $"{r.Removed:N0} {(r.Removed == 1 ? "linha removida" : "linhas removidas")} · {r.Added:N0} {(r.Added == 1 ? "linha adicionada" : "linhas adicionadas")}";
            return (rows, summary);
        }, result =>
        {
            Lines = result.rows;
            Summary = result.summary;
        }, ex =>
        {
            Lines = [];
            Summary = "Não foi possível comparar: " + ex.Message;
        });
    }
}
