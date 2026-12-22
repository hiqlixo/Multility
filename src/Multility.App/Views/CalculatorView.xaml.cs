using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Multility.App.ViewModels;

namespace Multility.App.Views;

public partial class CalculatorView : UserControl
{
    public CalculatorView()
    {
        InitializeComponent();
        Loaded += (_, _) => CaretToEnd();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is CalculatorViewModel old) old.ExpressionReplaced -= CaretToEnd;
            if (e.NewValue is CalculatorViewModel vm) vm.ExpressionReplaced += CaretToEnd;
        };
    }

    // Trocar graus/radianos com o mouse não tira o teclado do campo.
    private void OnAngleChanged(object sender, SelectionChangedEventArgs e) => ExprBox.Focus();

    private CalculatorViewModel? Vm => DataContext as CalculatorViewModel;

    private void OnExprKeyDown(object sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;
        switch (e.Key)
        {
            case Key.Enter:
                vm.Commit();
                e.Handled = true;
                break;
            case Key.Up when ExprBox.Text.Length == 0 || vm.IsFreshResult:
                vm.RecallLast();
                e.Handled = true;
                break;
        }
    }

    /// <summary>Depois do Enter, digitar um número começa conta nova; um operador continua a partir do resultado.</summary>
    private void OnExprTextInput(object sender, TextCompositionEventArgs e)
    {
        if (Vm is { IsFreshResult: true } && StartsNewExpression(e.Text) && ExprBox.SelectionLength == 0
            && ExprBox.CaretIndex == ExprBox.Text.Length)
        {
            ExprBox.Clear();
        }
    }

    private static bool StartsNewExpression(string text) =>
        text.Length > 0 && (char.IsDigit(text[0]) || char.IsLetter(text[0]) || text[0] is '(' or '√' or 'π' or ',' or '.');

    private void OnKey(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { Tag: string tag } || Vm is not { } vm) return;
        switch (tag)
        {
            case "[C]":
                vm.Expression = "";
                break;
            case "[=]":
                vm.Commit();
                break;
            case "[BS]":
                Backspace();
                break;
            default:
                if (vm.IsFreshResult && StartsNewExpression(tag)) vm.Expression = "";
                Insert(tag);
                break;
        }
        ExprBox.Focus();
    }

    private void Insert(string text)
    {
        var start = ExprBox.SelectionStart;
        var t = ExprBox.Text;
        ExprBox.Text = t[..start] + text + t[(start + ExprBox.SelectionLength)..];
        ExprBox.CaretIndex = start + text.Length;
    }

    private void Backspace()
    {
        if (ExprBox.SelectionLength > 0)
        {
            Insert("");
            return;
        }
        var i = ExprBox.CaretIndex;
        if (i == 0) return;
        ExprBox.Text = ExprBox.Text.Remove(i - 1, 1);
        ExprBox.CaretIndex = i - 1;
    }

    private void CaretToEnd()
    {
        ExprBox.CaretIndex = ExprBox.Text.Length;
        ExprBox.Focus();
    }
}
