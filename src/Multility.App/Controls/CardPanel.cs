using System;
using System.Windows;
using System.Windows.Controls;

namespace Multility.App.Controls;

/// <summary>
/// Grade de cartões que se ajusta à largura: tantas colunas quantas couberem com pelo menos <see cref="MinItemWidth"/>,
/// todas iguais. Cada linha tem a altura do seu maior cartão (o UniformGrid usaria a do maior da grade toda).
/// </summary>
public sealed class CardPanel : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(nameof(MinItemWidth), typeof(double),
        typeof(CardPanel), new FrameworkPropertyMetadata(240.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double),
        typeof(CardPanel), new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }

    /// <summary>Espaço entre colunas e entre linhas.</summary>
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    private (int Columns, double ItemWidth) Layout(double width)
    {
        if (double.IsInfinity(width) || width <= 0) return (1, MinItemWidth);
        var columns = Math.Max(1, (int)((width + Gap) / (MinItemWidth + Gap)));
        return (columns, Math.Max(0, (width - Gap * (columns - 1)) / columns));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (columns, itemWidth) = Layout(availableSize.Width);
        double total = 0, row = 0;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            child.Measure(new Size(itemWidth, double.PositiveInfinity));
            if (i % columns == 0 && i > 0)
            {
                total += row + Gap;
                row = 0;
            }
            row = Math.Max(row, child.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(availableSize.Width) ? itemWidth : availableSize.Width, total + row);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (columns, itemWidth) = Layout(finalSize.Width);
        double y = 0;
        for (var start = 0; start < InternalChildren.Count; start += columns)
        {
            var end = Math.Min(start + columns, InternalChildren.Count);
            double height = 0;
            for (var i = start; i < end; i++) height = Math.Max(height, InternalChildren[i].DesiredSize.Height);
            for (var i = start; i < end; i++)
                InternalChildren[i].Arrange(new Rect((i - start) * (itemWidth + Gap), y, itemWidth, height));
            y += height + Gap;
        }
        return finalSize;
    }
}
