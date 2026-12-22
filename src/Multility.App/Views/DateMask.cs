using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Multility.App.Views;

/// <summary>
/// Campo dd/mm/aaaa: aceita só dígitos e separadores e põe as barras sozinho enquanto se digita ("25122026" → "25/12/2026").
/// Uso: <c>views:DateMask.IsEnabled="True"</c> num TextBox.
/// </summary>
public static class DateMask
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(DateMask), new PropertyMetadata(false, OnChanged));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box) return;
        if ((bool)e.NewValue)
        {
            box.MaxLength = 10;
            box.PreviewTextInput += OnPreviewTextInput;
            box.TextChanged += OnTextChanged;
            box.GotKeyboardFocus += OnFocus;
        }
        else
        {
            box.PreviewTextInput -= OnPreviewTextInput;
            box.TextChanged -= OnTextChanged;
            box.GotKeyboardFocus -= OnFocus;
        }
    }

    private static void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        var box = (TextBox)sender;
        // A barra automática já está lá: digitar outra não duplica.
        var duplicateSlash = e.Text is "/" or "-" or "." && box.CaretIndex == box.Text.Length && box.Text.EndsWith('/') && box.SelectionLength == 0;
        e.Handled = duplicateSlash || !e.Text.All(c => char.IsDigit(c) || c is '/' or '-' or '.');
    }

    private static void OnFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Selecionar tudo ao entrar com Tab facilita trocar a data inteira.
        if (sender is TextBox box && e.KeyboardDevice.IsKeyDown(Key.Tab)) box.SelectAll();
    }

    private static void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        var box = (TextBox)sender;
        // Só ao digitar no fim (não ao apagar nem ao editar no meio).
        if (!e.Changes.Any(c => c.AddedLength > 0 && c.RemovedLength == 0) || box.CaretIndex != box.Text.Length) return;
        var t = box.Text;
        string? fixedText = null;
        if (t.Length == 8 && t.All(char.IsDigit)) fixedText = $"{t[..2]}/{t[2..4]}/{t[4..]}";
        else if ((t.Length == 2 || t.Length == 5) && char.IsDigit(t[^1]) && t.Count(c => c == '/') == t.Length / 3) fixedText = t + "/";
        if (fixedText is null || fixedText == t) return;
        box.Text = fixedText;
        box.CaretIndex = fixedText.Length;
    }
}
