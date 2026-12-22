using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using Multility.Core;
using Multility.Core.Text;
using Multility.Core.Tools;

namespace Multility.App.ViewModels;

public sealed record StatItem(string Label, string Value);

/// <summary>Ferramentas de texto com entrada e saída: contar, limpar, maiúsculas e ordenar linhas.</summary>
public sealed class TextToolViewModel : Observable, ITextFileTarget
{
    public static readonly IReadOnlyCollection<string> ToolIds = ["word-count", "clean-text", "change-case", "sort-lines"];

    private ToolInfo _tool = ToolCatalog.ById("word-count")!;
    private string _input = "";
    private string _output = "";
    private string _inputInfo = "";
    private string _outputInfo = "";
    private string? _notice;
    private IReadOnlyList<StatItem> _stats = [];

    // Limpar
    private bool _joinLines = true, _fixHyphen = true, _collapseSpaces = true, _trimLines = true, _collapseBlank = true;
    private bool _removeBlank, _normalizeQuotes;
    // Maiúsculas
    private Choice<CaseMode> _caseMode;
    // Ordenar
    private Choice<SortOrder> _sortOrder;
    private bool _dedup = true, _removeEmpty = true, _ignoreCase = true, _trim = true, _natural = true;

    public TextToolViewModel()
    {
        _caseMode = CaseModes[2];
        _sortOrder = SortOrders[0];
        CopyCommand = new RelayCommand(_ => Copy(), _ => Output.Length > 0);
        ApplyCommand = new RelayCommand(_ => Input = Output, _ => Output.Length > 0 && Output != TextOps.Normalize(Input));
        ClearCommand = new RelayCommand(_ => Input = "", _ => Input.Length > 0);
        PasteCommand = new RelayCommand(_ => { if (Clipboard.ContainsText()) Input = Clipboard.GetText(); });
        Recompute();
    }

    public ToolInfo Tool => _tool;

    public void Configure(ToolInfo tool)
    {
        _tool = tool;
        Notice = null;
        Recompute();
        Raise(string.Empty);
    }

    public bool ShowStats => Tool.Id == "word-count";
    public bool ShowOutput => !ShowStats;
    public bool ShowClean => Tool.Id == "clean-text";
    public bool ShowCase => Tool.Id == "change-case";
    public bool ShowSort => Tool.Id == "sort-lines";

    public string InputPlaceholder => Tool.Id switch
    {
        "clean-text" => "Cole aqui o texto copiado de um PDF ou site…",
        "sort-lines" => "Uma linha por item…",
        _ => "Digite, cole (Ctrl+V) ou solte um arquivo .txt…",
    };

    public string Input
    {
        get => _input;
        set
        {
            if (!Set(ref _input, value ?? "")) return;
            Recompute();
        }
    }

    public string Output { get => _output; private set => Set(ref _output, value); }
    public string InputInfo { get => _inputInfo; private set => Set(ref _inputInfo, value); }
    public string OutputInfo { get => _outputInfo; private set => Set(ref _outputInfo, value); }
    public IReadOnlyList<StatItem> Stats { get => _stats; private set => Set(ref _stats, value); }

    public string? Notice
    {
        get => _notice;
        set { if (Set(ref _notice, value)) Raise(nameof(HasNotice)); }
    }

    public bool HasNotice => Notice is not null;

    public RelayCommand CopyCommand { get; }
    public RelayCommand ApplyCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand PasteCommand { get; }

    // ---- Opções ----

    public bool JoinLines { get => _joinLines; set { if (Set(ref _joinLines, value)) Recompute(); } }
    public bool FixHyphen { get => _fixHyphen; set { if (Set(ref _fixHyphen, value)) Recompute(); } }
    public bool CollapseSpaces { get => _collapseSpaces; set { if (Set(ref _collapseSpaces, value)) Recompute(); } }
    public bool TrimLines { get => _trimLines; set { if (Set(ref _trimLines, value)) Recompute(); } }
    public bool CollapseBlank { get => _collapseBlank; set { if (Set(ref _collapseBlank, value)) Recompute(); } }
    public bool RemoveBlank { get => _removeBlank; set { if (Set(ref _removeBlank, value)) Recompute(); } }
    public bool NormalizeQuotes { get => _normalizeQuotes; set { if (Set(ref _normalizeQuotes, value)) Recompute(); } }

    public IReadOnlyList<Choice<CaseMode>> CaseModes { get; } =
    [
        new("MAIÚSCULAS", Core.Text.CaseMode.Upper), new("minúsculas", Core.Text.CaseMode.Lower),
        new("Título (Nomes Próprios)", Core.Text.CaseMode.Title), new("Frase. Como em texto", Core.Text.CaseMode.Sentence),
        new("iNVERTER", Core.Text.CaseMode.Invert),
    ];

    public Choice<CaseMode> CaseMode { get => _caseMode; set { if (Set(ref _caseMode, value)) Recompute(); } }

    public IReadOnlyList<Choice<SortOrder>> SortOrders { get; } =
    [
        new("A → Z", Core.Text.SortOrder.Ascending), new("Z → A", Core.Text.SortOrder.Descending),
        new("Manter ordem", Core.Text.SortOrder.None), new("Inverter", Core.Text.SortOrder.Reverse),
        new("Embaralhar", Core.Text.SortOrder.Shuffle),
    ];

    public Choice<SortOrder> SortOrder { get => _sortOrder; set { if (Set(ref _sortOrder, value)) Recompute(); } }
    public bool Dedup { get => _dedup; set { if (Set(ref _dedup, value)) Recompute(); } }
    public bool RemoveEmpty { get => _removeEmpty; set { if (Set(ref _removeEmpty, value)) Recompute(); } }
    public bool IgnoreCase { get => _ignoreCase; set { if (Set(ref _ignoreCase, value)) Recompute(); } }
    public bool Trim { get => _trim; set { if (Set(ref _trim, value)) Recompute(); } }
    public bool Natural { get => _natural; set { if (Set(ref _natural, value)) Recompute(); } }

    // ---- Arquivos ----

    public void LoadFiles(IReadOnlyList<string> files)
    {
        if (files.Count > 0) LoadFile(files[0]);
    }

    public void LoadFile(string path)
    {
        try
        {
            Input = TextFiles.Read(path);
            Notice = null;
        }
        catch (Exception ex) when (ex is ConversionException or IOException or UnauthorizedAccessException)
        {
            Notice = ex is ConversionException ? ex.Message : "Não foi possível abrir: " + ex.Message;
        }
    }

    public void SaveOutput(string path)
    {
        try
        {
            TextFiles.Write(path, ShowStats ? Input : Output);
            Notice = $"Salvo em {Path.GetFileName(path)}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "Não foi possível salvar: " + ex.Message;
        }
    }

    private void Copy()
    {
        try { Clipboard.SetText(TextOps.ToWindows(Output)); Notice = "Copiado."; }
        catch (System.Runtime.InteropServices.ExternalException) { Notice = "A área de transferência está ocupada; tente de novo."; }
    }

    private void Recompute()
    {
        var stats = TextStats.Of(Input);
        InputInfo = Input.Length == 0 ? "" : Describe(stats);

        switch (Tool.Id)
        {
            case "word-count":
                Output = "";
                Stats =
                [
                    new("Palavras", stats.Words.ToString("N0")),
                    new("Caracteres", stats.Characters.ToString("N0")),
                    new("Sem espaços", stats.CharactersNoSpaces.ToString("N0")),
                    new("Frases", stats.Sentences.ToString("N0")),
                    new("Parágrafos", stats.Paragraphs.ToString("N0")),
                    new("Linhas", stats.Lines.ToString("N0")),
                    new("Leitura", TextStats.FormatDuration(stats.ReadingTime)),
                    new("Fala", TextStats.FormatDuration(stats.SpeakingTime)),
                ];
                OutputInfo = "";
                return;
            case "clean-text":
                Output = TextOps.Clean(Input, new CleanOptions
                {
                    JoinBrokenLines = JoinLines, FixHyphenation = FixHyphen, CollapseSpaces = CollapseSpaces, TrimLines = TrimLines,
                    CollapseBlankLines = CollapseBlank, RemoveBlankLines = RemoveBlank, NormalizeQuotes = NormalizeQuotes,
                });
                break;
            case "change-case":
                Output = TextOps.ChangeCase(Input, CaseMode.Value);
                break;
            case "sort-lines":
                var (text, before, after) = TextOps.SortLines(Input, new SortOptions
                {
                    Order = SortOrder.Value, RemoveDuplicates = Dedup, RemoveEmpty = RemoveEmpty, IgnoreCase = IgnoreCase,
                    Trim = Trim, Natural = Natural,
                });
                Output = text;
                OutputInfo = Input.Length == 0 ? "" : before == after ? $"{after:N0} linhas" : $"{before:N0} → {after:N0} linhas";
                return;
        }
        OutputInfo = Output.Length == 0 ? "" : Describe(TextStats.Of(Output));
    }

    private static string Describe(TextStats s) =>
        $"{s.Words:N0} {(s.Words == 1 ? "palavra" : "palavras")} · {s.Characters:N0} caracteres · {s.Lines:N0} {(s.Lines == 1 ? "linha" : "linhas")}";
}
