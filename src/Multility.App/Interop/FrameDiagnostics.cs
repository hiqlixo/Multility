using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Multility.App.Interop;

/// <summary>
/// Diagnóstico do quadro da janela, usado pelo CI: Multility.exe --diag=PASTA [--name=X] [--frame-mode=N] [--no-tint].
/// Espera a janela renderizar, salva captura da tela (PNG) e um relatório com estilos, retângulos e atributos do DWM,
/// e encerra o app.
/// </summary>
internal static class FrameDiagnostics
{
    /// <summary>Linhas registradas durante a aplicação do quadro (HRESULTs etc.).</summary>
    public static readonly List<string> Log = [];

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; public override string ToString() => $"({Left},{Top})-({Right},{Bottom}) {Right - Left}x{Bottom - Top}"; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Pt { public int X, Y; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr h, ref Pt p);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int a, out Rect v, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);

    public static async Task RunAsync(MainWindow window, string dir, string name)
    {
        Directory.CreateDirectory(dir);
        window.Left = 40;
        window.Top = 40;
        window.Width = FrameExperiment.Size.Width;
        window.Height = FrameExperiment.Size.Height;
        var hwnd = new WindowInteropHelper(window).Handle;
        SetForegroundWindow(hwnd);
        if (FrameExperiment.Maximize) window.WindowState = WindowState.Maximized;
        var shell = window.ViewModel;
        if (FrameExperiment.Nav is { } nav && shell.Nav.Concat(shell.Categories).FirstOrDefault(n => n.Id == nav) is { } item) shell.Select(item);
        if (FrameExperiment.Palette is { } query)
        {
            shell.OpenPalette();
            shell.PaletteQuery = query;
        }
        if (FrameExperiment.Drag) window.DragOverlay.Visibility = Visibility.Visible;
        await Task.Delay(3000);

        var sb = new StringBuilder();
        sb.AppendLine($"name: {name}");
        sb.AppendLine($"os: {Environment.OSVersion.VersionString}");
        foreach (var line in Log) sb.AppendLine($"log: {line}");

        var style = GetWindowLong(hwnd, -16);
        var ex = GetWindowLong(hwnd, -20);
        sb.AppendLine($"style: 0x{style:X8} caption={(style & 0x00C00000) == 0x00C00000} border={(style & 0x00800000) != 0} dlgframe={(style & 0x00400000) != 0} thickframe={(style & 0x00040000) != 0} sysmenu={(style & 0x00080000) != 0}");
        sb.AppendLine($"exstyle: 0x{ex:X8}");

        GetWindowRect(hwnd, out var wr);
        GetClientRect(hwnd, out var cr);
        var origin = new Pt();
        ClientToScreen(hwnd, ref origin);
        sb.AppendLine($"windowRect: {wr}");
        sb.AppendLine($"clientRect: {cr} origin=({origin.X},{origin.Y}) => topInset={origin.Y - wr.Top} leftInset={origin.X - wr.Left}");
        sb.AppendLine($"extendedFrameBounds: hr=0x{DwmGetWindowAttribute(hwnd, 9, out Rect efb, Marshal.SizeOf<Rect>()):X8} {efb}");
        sb.AppendLine($"captionButtonBounds: hr=0x{DwmGetWindowAttribute(hwnd, 5, out Rect cbb, Marshal.SizeOf<Rect>()):X8} {cbb}");
        sb.AppendLine($"systemBackdropType: hr=0x{DwmGetWindowAttribute(hwnd, 38, out int sbt, sizeof(int)):X8} {sbt}");
        var dpi = VisualTreeHelper.GetDpi(window);
        sb.AppendLine($"dpi: {dpi.PixelsPerInchX} actual={window.ActualWidth}x{window.ActualHeight} rootMargin={window.Root.Margin}");

        // Captura da tela na área da janela (com 12 px de folga) e perfil de cores no topo.
        const int pad = 12;
        var x0 = wr.Left - pad;
        var y0 = wr.Top - pad;
        var w = wr.Right - wr.Left + pad * 2;
        var h = wr.Bottom - wr.Top + pad * 2;
        using var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(x0, y0, 0, 0, new System.Drawing.Size(w, h));
        }
        bmp.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);

        foreach (var px in new[] { 60, (wr.Right - wr.Left) / 2, wr.Right - wr.Left - 200 })
        {
            sb.Append($"column x={px}: ");
            for (var y = 0; y < 70; y += 2)
            {
                var c = bmp.GetPixel(Math.Clamp(px + pad, 0, w - 1), Math.Clamp(y + pad, 0, h - 1));
                sb.Append($"{y}:{c.R},{c.G},{c.B} ");
            }
            sb.AppendLine();
        }

        // Pixels vermelhos puros na faixa do topo: com --caption-color=000000FF, indicam que o DWM pintou a barra de título.
        var red = 0;
        for (var y = 0; y < Math.Min(h, pad + 60); y++)
            for (var x = 0; x < w; x++)
            {
                var c = bmp.GetPixel(x, y);
                if (c.R > 200 && c.G < 60 && c.B < 60) red++;
            }
        sb.AppendLine($"redCaptionPixels: {red}");

        // Resultado da ferramenta (--run): o CI confere que as ferramentas externas foram achadas e rodaram.
        if (window.ViewModel.CurrentTool is ViewModels.FileToolViewModel tool)
        {
            sb.AppendLine($"result: {tool.ResultText.ReplaceLineEndings(" ")}");
            sb.AppendLine($"resultError: {tool.ResultIsError}");
            foreach (var job in tool.Jobs)
            {
                sb.AppendLine($"job: {job.Name} | {job.State} | {job.Status} | {job.Error?.ReplaceLineEndings(" ")}");
            }
        }

        // Aba Conversor: estado, erro e aviso de cada arquivo (no CI, o motivo de um PDF do WebView2 não ter saído).
        // Conversões rápidas (--convert=): o mesmo.
        var jobs = window.ViewModel.CurrentTool switch
        {
            ViewModels.ConverterViewModel converter => converter.Jobs,
            ViewModels.QuickConvertViewModel quick => quick.Jobs,
            _ => null,
        };
        if (jobs is not null)
        {
            foreach (var job in jobs)
            {
                sb.AppendLine($"job: {job.Name} | {job.State} | {job.Status} | {job.Error?.ReplaceLineEndings(" ")} | {job.Warning?.ReplaceLineEndings(" ")}");
            }
        }

        File.WriteAllText(Path.Combine(dir, name + ".txt"), sb.ToString());
    }
}
