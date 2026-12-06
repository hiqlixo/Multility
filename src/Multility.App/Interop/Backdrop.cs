using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Multility.App.Interop;

/// <summary>
/// Aplica o material "Acrylic" do Windows 11 (efeito vidro) à janela.
/// No Windows 10 ou se falhar, devolve false e a janela usa um fundo sólido.
/// </summary>
internal static class Backdrop
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    // COLORREF é 0x00BBGGRR.
    private const int CaptionColor = 0x0029201E; // RGB(30,32,41), igual ao fundo da janela
    private const int BorderColor = 0x00383434;  // RGB(52,52,56), borda discreta
    private const int DwmsbtTransientWindow = 3; // Acrylic
    private const int DwmwcpRound = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    private const int GwlStyle = -16;
    private const int WsSysMenu = 0x00080000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    /// <summary>
    /// Com o quadro estendido sobre a área cliente, o DWM desenha os botões nativos
    /// (minimizar/maximizar/fechar) por trás dos nossos, como "fantasmas". Tirar WS_SYSMENU
    /// impede esse desenho; os botões próprios da barra de título continuam funcionando.
    /// </summary>
    public static void HideNativeCaptionButtons(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        var style = GetWindowLong(hwnd, GwlStyle);
        if ((style & WsSysMenu) != 0) SetWindowLong(hwnd, GwlStyle, style & ~WsSysMenu);
    }

    public static bool TryApplyAcrylic(Window window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return false;

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;

        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget is null) return false;
        source.CompositionTarget.BackgroundColor = Colors.Transparent;

        var dark = 1;
        DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

        var corner = DwmwcpRound;
        DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));

        var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref margins);

        HideNativeCaptionButtons(window);

        // Sem isto o DWM pinta a faixa de título nativa e deixa uma linha clara no topo da janela.
        var caption = CaptionColor;
        DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref caption, sizeof(int));
        var border = BorderColor;
        DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref border, sizeof(int));

        var backdrop = DwmsbtTransientWindow;
        return DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref backdrop, sizeof(int)) == 0;
    }
}
