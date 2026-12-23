using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Multility.App.Controls;

/// <summary>Movimento curto da interface. Com as animações desligadas no Windows (Acessibilidade), nada se move.</summary>
internal static class Motion
{
    private static readonly IEasingFunction EaseOut = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });

    private static IEasingFunction Frozen(EasingFunctionBase ease)
    {
        ease.Freeze();
        return ease;
    }

    /// <summary>Entrada de uma tela: aparece subindo alguns pixels. Se outra entrada começar no meio, recomeça sem travar nada.</summary>
    public static void Enter(FrameworkElement element, double offset = 8, int milliseconds = 160)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        if (element.RenderTransform is not TranslateTransform { IsFrozen: false } shift)
            element.RenderTransform = shift = new TranslateTransform();
        var duration = TimeSpan.FromMilliseconds(milliseconds);
        element.BeginAnimation(UIElement.OpacityProperty, Animate(0, 1, duration));
        shift.BeginAnimation(TranslateTransform.YProperty, Animate(offset, 0, duration));
    }

    // FillBehavior.Stop: no fim volta ao valor normal, sem deixar uma animação presa ao elemento.
    private static DoubleAnimation Animate(double from, double to, TimeSpan duration) =>
        new(from, to, duration, FillBehavior.Stop) { EasingFunction = EaseOut };
}
