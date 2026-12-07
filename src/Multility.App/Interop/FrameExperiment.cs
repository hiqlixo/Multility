using System.Globalization;

namespace Multility.App.Interop;

/// <summary>Opções de diagnóstico do quadro, lidas da linha de comando (usadas só pelo CI de captura).</summary>
internal static class FrameExperiment
{
    /// <summary>--caption-color=HEX (COLORREF): pinta a barra de título nativa, para ver se o DWM a desenha.</summary>
    public static uint? CaptionColor;

    /// <summary>--maximize: captura com a janela maximizada.</summary>
    public static bool Maximize;

    public static void Parse(string[] args)
    {
        foreach (var a in args)
        {
            var (k, v) = a.Split('=', 2) is [var key, var val] ? (key, val) : (a, "");
            switch (k)
            {
                case "--caption-color": CaptionColor = uint.Parse(v, NumberStyles.HexNumber); break;
                case "--maximize": Maximize = true; break;
            }
        }
    }
}
