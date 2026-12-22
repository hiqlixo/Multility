using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Multility.Core.Text;

namespace Multility.App;

/// <summary>Preenche um TextBlock com os trechos de uma linha comparada, destacando o que mudou.</summary>
public static class DiffText
{
    public static readonly DependencyProperty PiecesProperty = DependencyProperty.RegisterAttached(
        "Pieces", typeof(IReadOnlyList<DiffPiece>), typeof(DiffText), new PropertyMetadata(null, OnPiecesChanged));

    public static void SetPieces(DependencyObject d, IReadOnlyList<DiffPiece>? value) => d.SetValue(PiecesProperty, value);
    public static IReadOnlyList<DiffPiece>? GetPieces(DependencyObject d) => (IReadOnlyList<DiffPiece>?)d.GetValue(PiecesProperty);

    private static readonly Brush AddedBack = Freeze(new SolidColorBrush(Color.FromArgb(0x70, 0x2E, 0xA0, 0x5A)));
    private static readonly Brush RemovedBack = Freeze(new SolidColorBrush(Color.FromArgb(0x70, 0xC8, 0x3C, 0x3C)));

    private static void OnPiecesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb) return;
        tb.Inlines.Clear();
        if (e.NewValue is not IReadOnlyList<DiffPiece> pieces) return;
        foreach (var p in pieces)
        {
            var run = new Run(p.Text);
            if (p.Kind == DiffKind.Added) run.Background = AddedBack;
            else if (p.Kind == DiffKind.Removed) { run.Background = RemovedBack; run.TextDecorations = TextDecorations.Strikethrough; }
            tb.Inlines.Add(run);
        }
        if (pieces.Count == 0 || (pieces.Count == 1 && pieces[0].Text.Length == 0)) tb.Inlines.Add(new Run(" "));
    }

    private static Brush Freeze(Brush b) { b.Freeze(); return b; }
}
