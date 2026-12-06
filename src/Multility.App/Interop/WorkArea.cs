using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Multility.App.Interop;

/// <summary>
/// Maximizar sem barra de título nativa: o Windows cobriria a tela inteira (inclusive a barra de tarefas).
/// WM_GETMINMAXINFO limita a janela maximizada à área de trabalho do monitor, e <see cref="Overhang"/>
/// mede quanto ela ainda passa das bordas (o quadro de redimensionamento), para compensar com margem.
/// </summary>
internal static class WorkArea
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const int MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public Point Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    public static void Attach(Window window)
    {
        var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
        source?.AddHook(Hook);
    }

    private static IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmGetMinMaxInfo || !TryGetMonitor(hwnd, out var info)) return IntPtr.Zero;

        var mmi = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        mmi.MaxPosition.X = info.Work.Left - info.Monitor.Left;
        mmi.MaxPosition.Y = info.Work.Top - info.Monitor.Top;
        mmi.MaxSize.X = info.Work.Right - info.Work.Left;
        mmi.MaxSize.Y = info.Work.Bottom - info.Work.Top;
        Marshal.StructureToPtr(mmi, lParam, false);
        // Não marca como tratado: o WPF ainda aplica MinWidth/MinHeight às dimensões de arraste.
        return IntPtr.Zero;
    }

    /// <summary>Quanto a janela maximizada passa da área de trabalho, em unidades do WPF.</summary>
    public static Thickness Overhang(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !TryGetMonitor(hwnd, out var info) || !GetWindowRect(hwnd, out var r)) return new Thickness(0);

        var dpi = VisualTreeHelper.GetDpi(window);
        return new Thickness(
            Math.Max(0, info.Work.Left - r.Left) / dpi.DpiScaleX,
            Math.Max(0, info.Work.Top - r.Top) / dpi.DpiScaleY,
            Math.Max(0, r.Right - info.Work.Right) / dpi.DpiScaleX,
            Math.Max(0, r.Bottom - info.Work.Bottom) / dpi.DpiScaleY);
    }

    private static bool TryGetMonitor(IntPtr hwnd, out MonitorInfo info)
    {
        info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info);
    }
}
