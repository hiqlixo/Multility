using System.Globalization;

namespace Multility.App.Interop;

/// <summary>Opções de diagnóstico do quadro, lidas da linha de comando (usadas só pelo CI de captura).</summary>
internal static class FrameExperiment
{
    /// <summary>--caption-color=HEX (COLORREF): pinta a barra de título nativa, para ver se o DWM a desenha.</summary>
    public static uint? CaptionColor;

    /// <summary>--maximize: captura com a janela maximizada.</summary>
    public static bool Maximize;

    /// <summary>--size=LxA: tamanho da janela na captura.</summary>
    public static (double Width, double Height) Size = (1080, 700);

    /// <summary>--nav=pdf: seção da barra lateral; --palette=texto: busca aberta; --drag: véu de arrastar arquivos.</summary>
    public static string? Nav;
    public static string? Palette;
    public static bool Drag;

    public static void Parse(string[] args)
    {
        foreach (var a in args)
        {
            var (k, v) = a.Split('=', 2) is [var key, var val] ? (key, val) : (a, "");
            switch (k)
            {
                case "--caption-color": CaptionColor = uint.Parse(v, NumberStyles.HexNumber); break;
                case "--maximize": Maximize = true; break;
                case "--size" when v.Split('x') is [var w, var h]:
                    Size = (double.Parse(w, CultureInfo.InvariantCulture), double.Parse(h, CultureInfo.InvariantCulture));
                    break;
                case "--nav": Nav = v; break;
                case "--palette": Palette = v; break;
                case "--drag": Drag = true; break;
            }
        }
    }
}
