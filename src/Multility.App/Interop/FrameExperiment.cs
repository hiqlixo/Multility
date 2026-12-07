using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Multility.App.Interop;

/// <summary>Opções de diagnóstico do quadro, lidas da linha de comando (usadas só pelo CI de captura).</summary>
internal static class FrameExperiment
{
    public static uint? CaptionColor;
    public static int StyleAdd;
    public static int StyleRemove;
    public static bool Accent;
    public static bool NoSystemBackdrop;
    public static bool NoExtend;
    public static bool Glass0;
    public static bool GlassBottom;
    public static double GlassBottomFixed;
    public static bool Maximize;

    public static void Parse(string[] args)
    {
        foreach (var a in args)
        {
            var (k, v) = a.Split('=', 2) is [var key, var val] ? (key, val) : (a, "");
            switch (k)
            {
                case "--caption-color": CaptionColor = uint.Parse(v, NumberStyles.HexNumber); break;
                case "--style-add": StyleAdd = (int)uint.Parse(v, NumberStyles.HexNumber); break;
                case "--style-remove": StyleRemove = (int)uint.Parse(v, NumberStyles.HexNumber); break;
                case "--accent": Accent = true; break;
                case "--no-system-backdrop": NoSystemBackdrop = true; break;
                case "--no-extend": NoExtend = true; break;
                case "--glass0": Glass0 = true; break;
                case "--glass-bottom": GlassBottom = true; NoExtend = true; if (v.Length > 0) GlassBottomFixed = double.Parse(v, CultureInfo.InvariantCulture); break;
                case "--maximize": Maximize = true; break;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy { public int State; public int Flags; public uint GradientColor; public int AnimationId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CompositionData { public int Attribute; public IntPtr Data; public int Size; }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref CompositionData data);

    /// <summary>Acrylic pelo método antigo (ACCENT_ENABLE_ACRYLICBLURBEHIND), cor ABGR.</summary>
    public static int ApplyAccentAcrylic(IntPtr hwnd, uint abgr)
    {
        var policy = new AccentPolicy { State = 4, Flags = 2, GradientColor = abgr };
        var size = Marshal.SizeOf<AccentPolicy>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, ptr, false);
            var data = new CompositionData { Attribute = 19, Data = ptr, Size = size };
            return SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }
}
