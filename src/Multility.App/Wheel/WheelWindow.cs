using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Multility.Core;

namespace Multility.App.Wheel;

/// <summary>
/// A roda de formatos: janela sem moldura, sempre no topo e que nunca recebe o foco (o arrasto continua no Explorer).
/// Ao abrir ela fica invisível até o Windows avisar que há arquivos sendo arrastados sobre ela; se o arrasto for de
/// outra coisa (texto, uma janela), some sem aparecer.
/// </summary>
internal sealed class WheelWindow : Window
{
    private const double Side = 420;
    private const double Outer = 200;
    private const double Inner = 68;
    private const double Center = Side / 2;

    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x80;
    private const int WsExNoActivate = 0x08000000;
    private const uint SwpNoActivate = 0x10;
    private const int MonitorDefaultToNearest = 2;

    private static readonly IntPtr HwndTopmost = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct Pt { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rc { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rc Monitor, Work; public int Flags; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Pt p, int flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

    /// <summary>Uma fatia desenhada; <c>Option</c> nulo = "Mais opções".</summary>
    private sealed record Slice(WheelOption? Option, Path Shape, TextBlock Label, TextBlock? Detail);

    private readonly Canvas _canvas = new() { Width = Side, Height = Side };
    private readonly Canvas _wheel = new() { Width = Side, Height = Side, RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly TextBlock _title = CenterText(13, FontWeights.SemiBold);
    private readonly TextBlock _hint = CenterText(11, FontWeights.Normal);
    private readonly Grid _hub = new() { Width = Inner * 2, Height = Inner * 2 };
    private readonly List<Slice> _slices = [];
    private readonly DispatcherTimer _closeTimer = new();

    private string[] _paths = [];
    private WheelMenu? _menu;
    private int _hover = -1;
    private int _session; // muda a cada abertura: a leitura de uma pasta grande não pode preencher uma roda mais nova

    public WheelWindow()
    {
        Title = "Roda do Multility";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        Focusable = false;
        AllowDrop = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = Height = Side;
        FontFamily = (FontFamily)FindResource("UiFont");
        UseLayoutRounding = true;

        // Quase transparente, mas não zero: é o que faz a área da roda receber o arrasto antes de ela aparecer.
        var probe = new Ellipse { Width = Outer * 2, Height = Outer * 2, Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
        Canvas.SetLeft(probe, Center - Outer);
        Canvas.SetTop(probe, Center - Outer);
        _canvas.Children.Add(probe);
        _wheel.RenderTransform = _scale;
        _canvas.Children.Add(_wheel);
        Content = new Viewbox { Child = _canvas, Stretch = Stretch.Uniform }; // o tamanho em pixels vem do monitor

        _title.Foreground = Res("Text");
        _hint.Foreground = Res("TextMuted");
        _hub.Children.Add(new Ellipse { Margin = new Thickness(5), Fill = Res("PaletteBackground"), Stroke = Res("Stroke"), StrokeThickness = 1 });
        _hub.Children.Add(new StackPanel { Width = Inner * 2 - 30, VerticalAlignment = VerticalAlignment.Center, Children = { _title, _hint } });
        Canvas.SetLeft(_hub, Center - Inner);
        Canvas.SetTop(_hub, Center - Inner);

        _closeTimer.Tick += (_, _) => Dismiss();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd, GwlExStyle, GetWindowLong(hwnd, GwlExStyle) | WsExToolWindow | WsExNoActivate);
        };
    }

    public event EventHandler? Dismissed;
    public event EventHandler<(IReadOnlyList<string> Files, WheelOption Option)>? FormatChosen;
    public event EventHandler<IReadOnlyList<string>>? MoreChosen;

    /// <summary>Cria a janela escondida, para a primeira abertura ser imediata.</summary>
    public void Prepare() => new WindowInteropHelper(this).EnsureHandle();

    /// <summary>Abre centrada no cursor (em pixels da tela), sem passar das bordas do monitor.</summary>
    public void OpenAt(int x, int y)
    {
        Reset();
        var monitor = MonitorFromPoint(new Pt { X = x, Y = y }, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(monitor, ref info);
        var dpi = GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 ? dpiX : 96;
        var size = (int)Math.Round(Side * dpi / 96.0);
        var area = info.Monitor;
        var left = Math.Clamp(x - size / 2, area.Left, Math.Max(area.Left, area.Right - size));
        var top = Math.Clamp(y - size / 2, area.Top, Math.Max(area.Top, area.Bottom - size));

        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowPos(hwnd, HwndTopmost, left, top, size, size, SwpNoActivate);
        Show();
        // De novo depois de mostrar: ao mudar para um monitor com outra escala, o WPF redimensiona a janela.
        SetWindowPos(hwnd, HwndTopmost, left, top, size, size, SwpNoActivate);
        CloseIn(600); // sem arquivos sobre a roda nesse prazo, o arrasto era de outra coisa
    }

    /// <summary>
    /// O botão do mouse foi solto. Espera um pouco antes de fechar, porque o aviso de soltar chega pelo programa de origem.
    /// </summary>
    public void ReleaseSoon() => CloseIn(500);

    public void Dismiss()
    {
        if (!IsVisible) return;
        Reset();
        Hide();
        Dismissed?.Invoke(this, EventArgs.Empty);
    }

    private void CloseIn(int milliseconds)
    {
        _closeTimer.Stop();
        _closeTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _closeTimer.Start();
    }

    private void Reset()
    {
        _session++;
        _closeTimer.Stop();
        _paths = [];
        _menu = null;
        _hover = -1;
        _slices.Clear();
        _wheel.Children.Clear();
    }

    // ---- Arrasto ----

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (_paths.Length > 0) return; // o cursor saiu e voltou
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths)
        {
            Dispatcher.BeginInvoke(Dismiss);
            return;
        }
        _closeTimer.Stop();
        _paths = paths;
        _ = LoadAsync(paths, _session);
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Handled = true;
        var p = e.GetPosition(_canvas);
        SetHover(WheelGeometry.SliceAt(p.X - Center, p.Y - Center, _slices.Count, Inner, Outer));
        e.Effects = _hover >= 0 ? SafeEffect(e.AllowedEffects) : DragDropEffects.None;
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        SetHover(-1);
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        e.Handled = true;
        var p = e.GetPosition(_canvas);
        var index = WheelGeometry.SliceAt(p.X - Center, p.Y - Center, _slices.Count, Inner, Outer);
        e.Effects = index >= 0 ? SafeEffect(e.AllowedEffects) : DragDropEffects.None;
        if (index >= 0 && _menu is { } menu)
        {
            var option = _slices[index].Option;
            var paths = _paths;
            // Depois de devolver o controle ao programa de origem, que fica parado enquanto este método roda.
            Dispatcher.BeginInvoke(() =>
            {
                if (option is null) MoreChosen?.Invoke(this, paths);
                else FormatChosen?.Invoke(this, (menu.Files, option));
            });
        }
        Dispatcher.BeginInvoke(Dismiss);
    }

    /// <summary>Nunca "mover": com esse efeito o programa de origem apagaria o original depois de soltar.</summary>
    private static DragDropEffects SafeEffect(DragDropEffects allowed) =>
        allowed.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
        : allowed.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link
        : DragDropEffects.None;

    private async Task LoadAsync(string[] paths, int session)
    {
        // Fora da tela: abrir uma pasta grande demora, e o Explorer espera a resposta do arrasto.
        var menu = await Task.Run(() => WheelMenu.For(paths));
        if (session != _session) return;
        ShowMenu(menu);
    }

    // ---- Desenho ----

    /// <summary>Desenha a roda e a faz aparecer.</summary>
    internal void ShowMenu(WheelMenu menu)
    {
        _menu = menu;
        _slices.Clear();
        _wheel.Children.Clear();

        var options = menu.Options.Cast<WheelOption?>().Append(null).ToList();
        for (var i = 0; i < options.Count; i++) AddSlice(options[i], i, options.Count);

        _wheel.Children.Add(_hub);
        _title.Text = menu.Title;
        UpdateHint();

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = SystemParameters.ClientAreaAnimation ? TimeSpan.FromMilliseconds(140) : TimeSpan.Zero;
        _wheel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, 1, time) { EasingFunction = ease });
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1, time) { EasingFunction = ease });
    }

    private void AddSlice(WheelOption? option, int index, int count)
    {
        var step = 360.0 / count;
        var shape = new Path
        {
            Data = SliceGeometry(index * step - step / 2, step, count),
            Fill = Res("PaletteBackground"),
            Stroke = Res("Stroke"),
            StrokeThickness = 1,
        };
        _wheel.Children.Add(shape);

        var middle = PointAt(index * step, (Inner + Outer) / 2 + 4);
        var label = new TextBlock
        {
            Text = option?.Label ?? "Mais",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("Text"),
            TextAlignment = TextAlignment.Center,
        };
        var detailText = option is null ? "opções" : option.Detail;
        var detail = detailText is null ? null : new TextBlock
        {
            Text = detailText,
            FontSize = 11,
            Foreground = Res("TextMuted"),
            TextAlignment = TextAlignment.Center,
        };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(label);
        if (detail is not null) stack.Children.Add(detail);
        var box = new Grid { Width = 100, Height = 50, Children = { stack } };
        Canvas.SetLeft(box, middle.X - 50);
        Canvas.SetTop(box, middle.Y - 25);
        _wheel.Children.Add(box);
        _slices.Add(new Slice(option, shape, label, detail));
    }

    /// <summary>Setor de anel, com uma folga fixa entre as fatias.</summary>
    private static Geometry SliceGeometry(double from, double step, int count)
    {
        if (count == 1)
        {
            return new CombinedGeometry(GeometryCombineMode.Exclude,
                new EllipseGeometry(new Point(Center, Center), Outer, Outer), new EllipseGeometry(new Point(Center, Center), Inner, Inner));
        }
        const double gap = 2.5; // metade da folga, em pixels
        double Trim(double radius) => Math.Asin(gap / radius) * 180 / Math.PI;
        var (o1, o2) = (from + Trim(Outer), from + step - Trim(Outer));
        var (i1, i2) = (from + Trim(Inner), from + step - Trim(Inner));
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(PointAt(o1, Outer), isFilled: true, isClosed: true);
            g.ArcTo(PointAt(o2, Outer), new Size(Outer, Outer), 0, o2 - o1 > 180, SweepDirection.Clockwise, true, true);
            g.LineTo(PointAt(i2, Inner), true, true);
            g.ArcTo(PointAt(i1, Inner), new Size(Inner, Inner), 0, i2 - i1 > 180, SweepDirection.Counterclockwise, true, true);
        }
        geometry.Freeze();
        return geometry;
    }

    /// <summary>Ponto da roda pelo ângulo (0° no topo, sentido horário).</summary>
    private static Point PointAt(double degrees, double radius)
    {
        var a = degrees * Math.PI / 180;
        return new Point(Center + Math.Sin(a) * radius, Center - Math.Cos(a) * radius);
    }

    private void SetHover(int index)
    {
        if (index == _hover) return;
        _hover = index;
        for (var i = 0; i < _slices.Count; i++)
        {
            var on = i == index;
            var s = _slices[i];
            s.Shape.Fill = Res(on ? "Accent" : "PaletteBackground");
            s.Label.Foreground = Res(on ? "OnAccent" : "Text");
            if (s.Detail is not null) s.Detail.Foreground = Res(on ? "OnAccent" : "TextMuted");
        }
        UpdateHint();
    }

    private void UpdateHint()
    {
        if (_menu is null) return;
        _hint.Text = _hover < 0 || _hover >= _slices.Count
            ? _slices.Count > 1 ? "Solte num formato" : "Sem conversão direta"
            : _slices[_hover].Option is { } o ? $"Converter para {(o.Detail is null ? o.Label : $"{o.Label} {o.Detail}")}" : "Abrir no Multility";
    }

    private Brush Res(string key) => (Brush)FindResource(key);

    private static TextBlock CenterText(double size, FontWeight weight) => new()
    {
        FontSize = size,
        FontWeight = weight,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        MaxHeight = size * 2.8,
    };
}
