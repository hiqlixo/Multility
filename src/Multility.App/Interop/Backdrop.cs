using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Multility.App.Interop;

/// <summary>Como o quadro da janela é montado no Windows 11.</summary>
public enum FrameMode
{
    /// <summary>Acrylic, sem barra de título nativa (WS_CAPTION removido). Padrão.</summary>
    AcrylicNoCaption = 0,
    /// <summary>Mica, sem barra de título nativa.</summary>
    MicaNoCaption = 1,
    /// <summary>Mica, com a barra nativa por trás (o DWM pinta a barra com Mica).</summary>
    MicaWithCaption = 2,
    /// <summary>Acrylic com a barra nativa por trás (comportamento antigo, para comparação).</summary>
    AcrylicWithCaption = 3,
}

/// <summary>
/// Aplica o material do Windows 11 (Acrylic ou Mica) à janela de barra de título própria.
/// No Windows 10 ou se falhar, devolve false e a janela usa um fundo sólido.
/// </summary>
/// <remarks>
/// Com o quadro estendido sobre toda a área cliente, o DWM continua desenhando a barra de título
/// nativa (cerca de 30 px no topo) quando a janela tem WS_CAPTION: ela aparece como uma faixa
/// de outro tom atrás do conteúdo. Sem WS_CAPTION não há barra para desenhar; WS_THICKFRAME fica,
/// então a janela mantém redimensionamento, sombra e cantos arredondados.
/// </remarks>
internal static class Backdrop
{
    public const int ModeCount = 4;

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmsbtMainWindow = 2;      // Mica
    private const int DwmsbtTransientWindow = 3; // Acrylic
    private const int DwmwcpRound = 2;
    private const int BorderColor = 0x00383434;  // COLORREF 0x00BBGGRR = RGB(52,52,56)

    private const int GwlStyle = -16;
    private const int WsCaption = 0x00C00000;
    private const int WsSysMenu = 0x00080000;

    private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010, SwpFrameChanged = 0x0020;

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    public static bool IsSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    public static string Describe(FrameMode mode) => mode switch
    {
        FrameMode.AcrylicNoCaption => "Acrylic, sem barra nativa",
        FrameMode.MicaNoCaption => "Mica, sem barra nativa",
        FrameMode.MicaWithCaption => "Mica, com barra nativa",
        _ => "Acrylic, com barra nativa (antigo)",
    };

    public static bool TryApply(Window window, FrameMode mode)
    {
        if (!IsSupported) return false;

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;

        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget is null) return false;
        source.CompositionTarget.BackgroundColor = Colors.Transparent;

        var dark = 1;
        var hrDark = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
        var corner = DwmwcpRound;
        var hrCorner = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));
        // A borda de 1 px do Windows 11 fica mais clara no topo da janela ativa; com cor fixa ela fica uniforme.
        var border = BorderColor;
        var hrBorder = DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref border, sizeof(int));

        ApplyStyle(window, mode);

        if (FrameExperiment.StyleAdd != 0 || FrameExperiment.StyleRemove != 0)
        {
            var st = GetWindowLong(hwnd, GwlStyle);
            SetWindowLong(hwnd, GwlStyle, (st | FrameExperiment.StyleAdd) & ~FrameExperiment.StyleRemove);
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpFrameChanged | SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }
        if (FrameExperiment.CaptionColor is { } cc)
        {
            var c = unchecked((int)cc);
            FrameDiagnostics.Log.Add($"captionColor 0x{cc:X8} hr=0x{DwmSetWindowAttribute(hwnd, 35, ref c, sizeof(int)):X8}");
        }

        var hrExtend = 0;
        if (!FrameExperiment.NoExtend)
        {
            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            hrExtend = DwmExtendFrameIntoClientArea(hwnd, ref margins);
        }

        if (FrameExperiment.Accent)
        {
            FrameDiagnostics.Log.Add($"accent hr={FrameExperiment.ApplyAccentAcrylic(hwnd, 0x99201512)}");
        }

        var backdrop = mode is FrameMode.MicaNoCaption or FrameMode.MicaWithCaption ? DwmsbtMainWindow : DwmsbtTransientWindow;
        var hrBackdrop = FrameExperiment.NoSystemBackdrop ? 0 : DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref backdrop, sizeof(int));
        FrameDiagnostics.Log.Add($"TryApply mode={mode} dark=0x{hrDark:X8} corner=0x{hrCorner:X8} border=0x{hrBorder:X8} extend=0x{hrExtend:X8} backdrop={backdrop} hr=0x{hrBackdrop:X8}");
        return hrBackdrop == 0;
    }

    /// <summary>
    /// Ajusta os bits de estilo: sempre sem WS_SYSMENU (senão o DWM desenha os botões nativos atrás dos nossos)
    /// e, nos modos "sem barra", sem WS_CAPTION. O WPF pode recolocar os bits ao trocar de estado; chame de novo.
    /// </summary>
    public static void ApplyStyle(Window window, FrameMode mode)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        var style = GetWindowLong(hwnd, GwlStyle);
        var wanted = style & ~WsSysMenu;
        wanted = mode is FrameMode.AcrylicNoCaption or FrameMode.MicaNoCaption ? wanted & ~WsCaption : wanted | WsCaption;
        if (wanted == style) return;

        FrameDiagnostics.Log.Add($"ApplyStyle 0x{style:X8} -> 0x{wanted:X8}");
        SetWindowLong(hwnd, GwlStyle, wanted);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpFrameChanged | SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate);
    }
}
