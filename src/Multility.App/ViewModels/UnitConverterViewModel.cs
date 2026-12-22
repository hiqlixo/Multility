using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using Multility.Core.Utilities;

namespace Multility.App.ViewModels;

/// <summary>Linha do resultado: o valor numa unidade.</summary>
public sealed class UnitRowViewModel(Unit unit, string text, bool isSource)
{
    public Unit Unit { get; } = unit;
    public string Name => Unit.Name;
    public string Symbol => Unit.Symbol;
    public string Text { get; } = text;
    public bool IsSource { get; } = isSource;
}

/// <summary>Conversor de unidades: um valor numa unidade, visto em todas as unidades da categoria.</summary>
public sealed class UnitConverterViewModel : Observable, IDiagnosticInput
{
    private Choice<UnitCategory> _category;
    private Choice<Unit> _unit;
    private string _input = "1";
    private string? _error;
    private string? _notice;

    public UnitConverterViewModel()
    {
        Categories = UnitConverter.Categories.Select(c => new Choice<UnitCategory>(c.Name, c)).ToList();
        _category = Categories[0];
        _unit = null!;
        Units = [];
        CopyCommand = new RelayCommand(p => Copy(p as UnitRowViewModel));
        UseCommand = new RelayCommand(p => Use(p as UnitRowViewModel));
        LoadUnits();
        Recalculate();
    }

    public IReadOnlyList<Choice<UnitCategory>> Categories { get; }
    public ObservableCollection<Choice<Unit>> Units { get; }
    public ObservableCollection<UnitRowViewModel> Rows { get; } = [];

    public Choice<UnitCategory> Category
    {
        get => _category;
        set
        {
            if (value is null || !Set(ref _category, value)) return;
            LoadUnits();
            Raise(nameof(Note));
            Raise(nameof(HasNote));
            Recalculate();
        }
    }

    public Choice<Unit> Unit
    {
        get => _unit;
        set
        {
            if (value is null || !Set(ref _unit, value)) return;
            Raise(nameof(UnitName));
            Recalculate();
        }
    }

    public string UnitName => Unit is null ? "" : $"{Unit.Value.Name} ({Unit.Value.Symbol})";

    public string Input
    {
        get => _input;
        set
        {
            if (Set(ref _input, value ?? "")) Recalculate();
        }
    }

    public string? Error { get => _error; private set { if (Set(ref _error, value)) Raise(nameof(HasError)); } }
    public bool HasError => Error is not null;

    public string? Note => Category.Value.Note;
    public bool HasNote => Note is not null;

    public string? Notice { get => _notice; private set { if (Set(ref _notice, value)) Raise(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;

    public RelayCommand CopyCommand { get; }
    public RelayCommand UseCommand { get; }

    private void LoadUnits()
    {
        Units.Clear();
        foreach (var u in Category.Value.Units) Units.Add(new Choice<Unit>(u.Symbol, u));
        _unit = Units.First(u => u.Value.Id == Category.Value.DefaultUnitId);
        Raise(nameof(Unit));
        Raise(nameof(UnitName));
    }

    private void Recalculate()
    {
        Rows.Clear();
        if (string.IsNullOrWhiteSpace(Input))
        {
            Error = null;
            return;
        }
        if (!NumberText.TryParse(Input, out var value))
        {
            Error = "Digite um número, como 12,5 ou 1.250.";
            return;
        }
        try
        {
            foreach (var r in UnitConverter.ConvertAll(Category.Value, value, Unit.Value))
                Rows.Add(new UnitRowViewModel(r.Unit, r.Text, r.Unit.Id == Unit.Value.Id));
            Error = null;
        }
        catch (Core.ConversionException ex)
        {
            Error = ex.Message;
        }
    }

    private void Copy(UnitRowViewModel? row)
    {
        if (row is null) return;
        try
        {
            Clipboard.SetText(row.Text);
            Notice = $"Copiado: {row.Text} {row.Symbol}";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Notice = "A área de transferência está ocupada; tente de novo.";
        }
    }

    /// <summary>Clicar numa linha a torna a unidade de origem, com o mesmo valor.</summary>
    private void Use(UnitRowViewModel? row)
    {
        if (row is null || row.IsSource) return;
        _input = row.Text;
        Raise(nameof(Input));
        Unit = Units.First(u => u.Value.Id == row.Unit.Id);
    }

    public void ApplyDiagnostic(string? text, string? mode, bool run)
    {
        if (mode is not null && Categories.FirstOrDefault(c => c.Value.Id == mode) is { } c) Category = c;
        if (text is not null) Input = text;
    }
}
