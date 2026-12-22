using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Multility.Core;
using Multility.Core.Text;
using Multility.Core.Tools;

namespace Multility.App.ViewModels;

public sealed record StatItem(string Label, string Value);

/// <summary>Ferramentas de texto com entrada e saída: contar, limpar, maiúsculas e ordenar linhas.</summary>
public sealed class TextToolViewModel : Observable, ITextFileTarget
{
    public static readonly IReadOnlyCollection<string> ToolIds = ["word-count", "clean-text", "change-case", "sort-lines", "anonymize-text"];

    private ToolInfo _tool = ToolCatalog.ById("word-count")!;
    private string _input = "";
    private string _output = "";
    private string _inputInfo = "";
    private string _outputInfo = "";
    private string? _notice;
    private IReadOnlyList<StatItem> _stats = [];
    private readonly LiveWork _work = new();
    private bool _outputDiffers;
    private bool _isBusy;

    // Limpar
    private bool _joinLines = true, _fixHyphen = true, _collapseSpaces = true, _trimLines = true, _collapseBlank = true;
    private bool _removeBlank, _normalizeQuotes;
    // Maiúsculas
    private Choice<CaseMode> _caseMode;
    // Ordenar
    private Choice<SortOrder> _sortOrder;
    private bool _dedup = true, _removeEmpty = true, _ignoreCase = true, _trim = true, _natural = true;
    // Anonimizar
    private bool _anNames = true, _anCpf = true, _anCnpj = true, _anCns = true, _anRg = true, _anPhones = true, _anEmails = true;
    private bool _anCep = true, _anDates = true, _anRecords = true, _anLabels = true;
    private string _anExtra = "";

    public TextToolViewModel()
    {
        _caseMode = CaseModes[2];
        _sortOrder = SortOrders[0];
        CopyCommand = new RelayCommand(_ => Copy(), _ => Output.Length > 0);
        ApplyCommand = new RelayCommand(_ => Input = Output, _ => _outputDiffers);
        ClearCommand = new RelayCommand(_ => Input = "", _ => Input.Length > 0);
        PasteCommand = new RelayCommand(_ => Paste());
        _work.BusyChanged += busy => IsBusy = busy;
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
    public bool ShowAnonymize => Tool.Id == "anonymize-text";

    public string InputPlaceholder => Tool.Id switch
    {
        "clean-text" => "Cole aqui o texto copiado de um PDF ou site…",
        "sort-lines" => "Uma linha por item…",
        "anonymize-text" => "Cole o texto com dados pessoais (evolução, laudo, e-mail)…",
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

    /// <summary>Texto grande sendo processado em segundo plano.</summary>
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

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

    public bool AnNames { get => _anNames; set { if (Set(ref _anNames, value)) Recompute(); } }
    public bool AnCpf { get => _anCpf; set { if (Set(ref _anCpf, value)) Recompute(); } }
    public bool AnCnpj { get => _anCnpj; set { if (Set(ref _anCnpj, value)) Recompute(); } }
    public bool AnCns { get => _anCns; set { if (Set(ref _anCns, value)) Recompute(); } }
    public bool AnRg { get => _anRg; set { if (Set(ref _anRg, value)) Recompute(); } }
    public bool AnPhones { get => _anPhones; set { if (Set(ref _anPhones, value)) Recompute(); } }
    public bool AnEmails { get => _anEmails; set { if (Set(ref _anEmails, value)) Recompute(); } }
    public bool AnCep { get => _anCep; set { if (Set(ref _anCep, value)) Recompute(); } }
    public bool AnDates { get => _anDates; set { if (Set(ref _anDates, value)) Recompute(); } }
    public bool AnRecords { get => _anRecords; set { if (Set(ref _anRecords, value)) Recompute(); } }
    public bool AnLabels { get => _anLabels; set { if (Set(ref _anLabels, value)) Recompute(); } }
    public string AnExtra { get => _anExtra; set { if (Set(ref _anExtra, value ?? "")) Recompute(); } }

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

    private void Paste()
    {
        try
        {
            if (Clipboard.ContainsText()) Input = Clipboard.GetText();
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Notice = "A área de transferência está ocupada; tente de novo.";
        }
    }

    private void Copy()
    {
        try { Clipboard.SetText(TextOps.ToWindows(Output)); Notice = "Copiado."; }
        catch (System.Runtime.InteropServices.ExternalException) { Notice = "A área de transferência está ocupada; tente de novo."; }
    }

    private sealed record Computed(string Output, string InputInfo, string OutputInfo, IReadOnlyList<StatItem>? Stats);

    /// <summary>Recalcula com as opções atuais. Texto grande vai para segundo plano (ver <see cref="LiveWork"/>).</summary>
    private void Recompute()
    {
        // Copia tudo o que o cálculo usa agora, na thread da interface.
        var input = Input;
        var toolId = Tool.Id;
        var clean = new CleanOptions
        {
            JoinBrokenLines = JoinLines, FixHyphenation = FixHyphen, CollapseSpaces = CollapseSpaces, TrimLines = TrimLines,
            CollapseBlankLines = CollapseBlank, RemoveBlankLines = RemoveBlank, NormalizeQuotes = NormalizeQuotes,
        };
        var caseMode = CaseMode.Value;
        var anonymize = new AnonymizeOptions
        {
            Names = AnNames, Cpf = AnCpf, Cnpj = AnCnpj, Cns = AnCns, Rg = AnRg, Phones = AnPhones, Emails = AnEmails,
            Cep = AnCep, Dates = AnDates, Records = AnRecords, UseLabels = AnLabels, ExtraTerms = AnExtra,
        };
        var sort = new SortOptions
        {
            Order = SortOrder.Value, RemoveDuplicates = Dedup, RemoveEmpty = RemoveEmpty, IgnoreCase = IgnoreCase, Trim = Trim, Natural = Natural,
        };

        _work.Run(input.Length, () => Compute(toolId, input, clean, caseMode, anonymize, sort), r =>
        {
            Output = r.Output;
            InputInfo = r.InputInfo;
            OutputInfo = r.OutputInfo;
            if (r.Stats is not null) Stats = r.Stats;
            _outputDiffers = r.Output.Length > 0 && r.Output != TextOps.Normalize(input);
            CommandManager.InvalidateRequerySuggested();
        }, ex =>
        {
            Output = "";
            OutputInfo = "";
            Notice = "Não foi possível processar este texto: " + ex.Message;
        });
    }

    private static Computed Compute(string toolId, string input, CleanOptions clean, CaseMode caseMode, AnonymizeOptions anonymize,
        SortOptions sort)
    {
        var stats = TextStats.Of(input);
        var inputInfo = input.Length == 0 ? "" : Describe(stats);
        switch (toolId)
        {
            case "word-count":
                return new Computed("", inputInfo, "",
                [
                    new("Palavras", stats.Words.ToString("N0")),
                    new("Caracteres", stats.Characters.ToString("N0")),
                    new("Sem espaços", stats.CharactersNoSpaces.ToString("N0")),
                    new("Frases", stats.Sentences.ToString("N0")),
                    new("Parágrafos", stats.Paragraphs.ToString("N0")),
                    new("Linhas", stats.Lines.ToString("N0")),
                    new("Leitura", TextStats.FormatDuration(stats.ReadingTime)),
                    new("Fala", TextStats.FormatDuration(stats.SpeakingTime)),
                ]);
            case "anonymize-text":
                var anon = Anonymizer.Anonymize(input, anonymize);
                return new Computed(anon.Text, inputInfo, input.Length == 0 ? "" : anon.Summary(), null);
            case "sort-lines":
                var (text, before, after) = TextOps.SortLines(input, sort);
                var info = input.Length == 0 ? "" : before == after ? Lines(after) : $"{before:N0} → {Lines(after)}";
                return new Computed(text, inputInfo, info, null);
        }
        var output = toolId switch
        {
            "clean-text" => TextOps.Clean(input, clean),
            "change-case" => TextOps.ChangeCase(input, caseMode),
            _ => "",
        };
        return new Computed(output, inputInfo, output.Length == 0 ? "" : Describe(TextStats.Of(output)), null);
    }

    private static string Lines(int n) => $"{n:N0} {(n == 1 ? "linha" : "linhas")}";

    private static string Describe(TextStats s) =>
        $"{s.Words:N0} {(s.Words == 1 ? "palavra" : "palavras")} · {s.Characters:N0} caracteres · {s.Lines:N0} {(s.Lines == 1 ? "linha" : "linhas")}";
}
