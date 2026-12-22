using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using Multility.Core.Utilities;

namespace Multility.App.ViewModels;

public sealed record CalcHistoryItem(string Expression, string Result);

/// <summary>Calculadora científica: resultado ao vivo, Enter grava no histórico, Esc limpa.</summary>
public sealed class CalculatorViewModel : Observable, IEscapeHandler, IDiagnosticInput
{
    private const int MaxHistory = 100;

    private string _expression = "";
    private Choice<AngleUnit> _angle;
    private string _preview = "";
    private bool _previewIsError;
    private double? _ans;
    private string? _notice;
    private string? _committed;

    public CalculatorViewModel()
    {
        _angle = Angles[0];
        UseHistoryCommand = new RelayCommand(p => { if (p is CalcHistoryItem h) Replace(h.Expression); });
        CopyCommand = new RelayCommand(p => Copy(p as string ?? CurrentResult));
        ClearHistoryCommand = new RelayCommand(_ => History.Clear(), _ => History.Count > 0);
        History.CollectionChanged += (_, _) => Raise(nameof(HasHistory));
    }

    /// <summary>A expressão foi trocada por inteiro (histórico, Enter): a tela põe o cursor no fim.</summary>
    public event System.Action? ExpressionReplaced;

    private void Replace(string expression)
    {
        Expression = expression;
        ExpressionReplaced?.Invoke();
    }

    public IReadOnlyList<Choice<AngleUnit>> Angles { get; } = [new("Graus", AngleUnit.Degrees), new("Radianos", AngleUnit.Radians)];

    public Choice<AngleUnit> Angle { get => _angle; set { if (value is not null && Set(ref _angle, value)) UpdatePreview(); } }

    public string Expression
    {
        get => _expression;
        set
        {
            if (Set(ref _expression, value ?? "")) UpdatePreview();
        }
    }

    /// <summary>"= 42", a mensagem de erro ou vazio (expressão incompleta enquanto se digita).</summary>
    public string Preview { get => _preview; private set => Set(ref _preview, value); }
    public bool PreviewIsError { get => _previewIsError; private set => Set(ref _previewIsError, value); }

    /// <summary>O campo mostra o resultado recém-calculado: digitar um número começa uma conta nova; um operador continua.</summary>
    public bool IsFreshResult => _committed is not null && Expression == _committed;

    public ObservableCollection<CalcHistoryItem> History { get; } = [];
    public bool HasHistory => History.Count > 0;

    public string? Notice { get => _notice; private set { if (Set(ref _notice, value)) Raise(nameof(HasNotice)); } }
    public bool HasNotice => Notice is not null;

    public RelayCommand UseHistoryCommand { get; }
    public RelayCommand CopyCommand { get; }
    public RelayCommand ClearHistoryCommand { get; }

    private string? CurrentResult =>
        ExpressionEvaluator.TryEvaluate(Expression, Angle.Value, _ans, out var v, out _, out _) ? ExpressionEvaluator.Format(v) : null;

    private void UpdatePreview()
    {
        Notice = null;
        if (string.IsNullOrWhiteSpace(Expression))
        {
            Preview = "";
            PreviewIsError = false;
            return;
        }
        if (ExpressionEvaluator.TryEvaluate(Expression, Angle.Value, _ans, out var value, out var error, out var incomplete))
        {
            Preview = "= " + ExpressionEvaluator.Format(value);
            PreviewIsError = false;
        }
        else
        {
            // Enquanto a conta está pela metade ("2 +"), não grita erro.
            Preview = incomplete ? "" : error ?? "";
            PreviewIsError = !incomplete;
        }
    }

    /// <summary>Enter: calcula, grava no histórico e deixa o resultado no campo para continuar a conta. false = erro.</summary>
    public bool Commit()
    {
        if (string.IsNullOrWhiteSpace(Expression)) return false;
        if (!ExpressionEvaluator.TryEvaluate(Expression, Angle.Value, _ans, out var value, out var error, out _))
        {
            Preview = error ?? "Expressão inválida.";
            PreviewIsError = true;
            return false;
        }
        var result = ExpressionEvaluator.Format(value);
        if (History.Count == 0 || History[0].Expression != Expression.Trim() || History[0].Result != result)
        {
            History.Insert(0, new CalcHistoryItem(Expression.Trim(), result));
            if (History.Count > MaxHistory) History.RemoveAt(History.Count - 1);
        }
        _ans = value;
        _committed = result;
        Replace(result);
        Preview = "";
        return true;
    }

    /// <summary>↑ no campo: traz a última expressão do histórico.</summary>
    public void RecallLast()
    {
        if (History.Count > 0) Replace(History[0].Expression);
    }

    public bool HandleEscape()
    {
        if (Expression.Length == 0) return false;
        Expression = "";
        return true;
    }

    private void Copy(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            Clipboard.SetText(text);
            Notice = $"Copiado: {text}";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Notice = "A área de transferência está ocupada; tente de novo.";
        }
    }

    /// <summary>--text="a|b|c": com --run, grava a e b no histórico e deixa c no campo.</summary>
    public void ApplyDiagnostic(string? text, string? mode, bool run)
    {
        if (mode is "radianos" or "rad") Angle = Angles[1];
        if (text is null) return;
        var parts = text.Split('|');
        if (run)
        {
            for (var i = 0; i < parts.Length - 1; i++)
            {
                Expression = parts[i];
                Commit();
            }
        }
        Expression = parts[^1];
    }
}
