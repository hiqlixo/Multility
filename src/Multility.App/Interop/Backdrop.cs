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
/// <remarks>
/// O vidro (quadro estendido para dentro da área cliente) vem do WindowChrome em MainWindow.xaml, estendido
/// só a partir da borda de baixo. Com a "folha de vidro" (-1) o DWM pinta a barra de título nativa
/// (~30 px) por cima do Acrylic, mesmo com a barra escondida: era a faixa no topo. Conferido pelo CI de captura
/// (workflow ui-capture), pintando a barra de vermelho com DWMWA_CAPTION_COLOR.
/// </remarks>
internal static class Backdrop
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmsbtTransientWindow = 3; // Acrylic
    private const int DwmwcpRound = 2;
    private const int BorderColor = 0x00383434;  // COLORREF 0x00BBGGRR = RGB(52,52,56)

    private const int GwlStyle = -16;
    private const int WsSysMenu = 0x00080000;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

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
        // A borda de 1 px do Windows 11 fica mais clara no topo da janela ativa; com cor fixa ela fica uniforme.
        var border = BorderColor;
        DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref border, sizeof(int));

        if (FrameExperiment.CaptionColor is { } cc)
        {
            var c = unchecked((int)cc);
            DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref c, sizeof(int));
        }

        HideNativeCaptionButtons(window);

        var backdrop = DwmsbtTransientWindow;
        var hr = DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref backdrop, sizeof(int));
        FrameDiagnostics.Log.Add($"TryApplyAcrylic backdrop hr=0x{hr:X8}");
        return hr == 0;
    }

    /// <summary>
    /// Sem WS_SYSMENU o DWM não desenha os botões nativos (minimizar/maximizar/fechar) atrás dos nossos.
    /// O WPF pode recolocar o bit ao trocar de estado; chame de novo.
    /// </summary>
    public static void HideNativeCaptionButtons(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        var style = GetWindowLong(hwnd, GwlStyle);
        if ((style & WsSysMenu) != 0) SetWindowLong(hwnd, GwlStyle, style & ~WsSysMenu);
    }
}
