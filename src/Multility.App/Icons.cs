using System.Collections.Generic;
using System.Windows.Media;

namespace Multility.App;

/// <summary>
/// Ícones de traço em grade 24×24 (desenhar com Path Width/Height=24, Stretch=None, StrokeThickness≈1.8, pontas redondas).
/// Desenho baseado no conjunto Lucide (licença ISC).
/// </summary>
public static class Icons
{
    private static readonly Dictionary<string, Geometry> Cache = new()
    {
        ["home"] = G("M15,21 L15,13 L9,13 L9,21 M3,10 A2,2 0 0 1 3.71,8.47 L10.71,2.47 A2,2 0 0 1 13.29,2.47 L20.29,8.47 A2,2 0 0 1 21,10 L21,19 A2,2 0 0 1 19,21 L5,21 A2,2 0 0 1 3,19 Z"),
        ["star"] = G("M12,2.5 L14.94,8.46 L21.5,9.41 L16.75,14.04 L17.87,20.58 L12,17.49 L6.13,20.58 L7.25,14.04 L2.5,9.41 L9.06,8.46 Z"),
        ["history"] = G("M3,12 A9,9 0 1 0 12,3 A9.75,9.75 0 0 0 5.26,5.74 L3,8 M3,3 L3,8 L8,8 M12,7 L12,12 L16,14"),
        ["image"] = G("M5,3 L19,3 A2,2 0 0 1 21,5 L21,19 A2,2 0 0 1 19,21 L5,21 A2,2 0 0 1 3,19 L3,5 A2,2 0 0 1 5,3 Z M7,9 A2,2 0 1 0 11,9 A2,2 0 1 0 7,9 Z M21,15 L17.91,11.91 A2,2 0 0 0 15.09,11.91 L6,21"),
        ["file-text"] = G("M15,2 L6,2 A2,2 0 0 0 4,4 L4,20 A2,2 0 0 0 6,22 L18,22 A2,2 0 0 0 20,20 L20,7 Z M14,2 L14,6 A2,2 0 0 0 16,8 L20,8 M10,9 L8,9 M16,13 L8,13 M16,17 L8,17"),
        ["file-x"] = G("M15,2 L6,2 A2,2 0 0 0 4,4 L4,20 A2,2 0 0 0 6,22 L18,22 A2,2 0 0 0 20,20 L20,7 Z M14,2 L14,6 A2,2 0 0 0 16,8 L20,8 M14.5,12.5 L9.5,17.5 M9.5,12.5 L14.5,17.5"),
        ["play"] = G("M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 Z M10,8.5 L15.5,12 L10,15.5 Z"),
        ["film"] = G("M5,3 L19,3 A2,2 0 0 1 21,5 L21,19 A2,2 0 0 1 19,21 L5,21 A2,2 0 0 1 3,19 L3,5 A2,2 0 0 1 5,3 Z M7,3 L7,21 M17,3 L17,21 M3,12 L21,12 M3,7.5 L7,7.5 M3,16.5 L7,16.5 M17,7.5 L21,7.5 M17,16.5 L21,16.5"),
        ["music"] = G("M9,18 L9,5 L21,3 L21,16 M3,18 A3,3 0 1 0 9,18 A3,3 0 1 0 3,18 Z M15,16 A3,3 0 1 0 21,16 A3,3 0 1 0 15,16 Z"),
        ["type"] = G("M4,7 L4,4 L20,4 L20,7 M9,20 L15,20 M12,4 L12,20"),
        ["hash"] = G("M4,9 L20,9 M4,15 L20,15 M10,3 L8,21 M16,3 L14,21"),
        ["lines"] = G("M3,6 L21,6 M3,12 L15,12 M3,18 L11,18 M17,15 L21,19 M21,15 L17,19"),
        ["pen"] = G("M21.17,6.81 A2.83,2.83 0 1 0 17.19,2.83 L3.84,16.17 A2,2 0 0 0 3.34,17.01 L2.02,21.36 A0.5,0.5 0 0 0 2.64,21.98 L6.99,20.66 A2,2 0 0 0 7.82,20.16 Z M15,5 L19,9"),
        ["grid"] = G("M4,3 L9,3 A1,1 0 0 1 10,4 L10,9 A1,1 0 0 1 9,10 L4,10 A1,1 0 0 1 3,9 L3,4 A1,1 0 0 1 4,3 Z M15,3 L20,3 A1,1 0 0 1 21,4 L21,9 A1,1 0 0 1 20,10 L15,10 A1,1 0 0 1 14,9 L14,4 A1,1 0 0 1 15,3 Z M15,14 L20,14 A1,1 0 0 1 21,15 L21,20 A1,1 0 0 1 20,21 L15,21 A1,1 0 0 1 14,20 L14,15 A1,1 0 0 1 15,14 Z M4,14 L9,14 A1,1 0 0 1 10,15 L10,20 A1,1 0 0 1 9,21 L4,21 A1,1 0 0 1 3,20 L3,15 A1,1 0 0 1 4,14 Z"),
        ["shield"] = G("M20,13 C20,18 16.5,20.5 12.34,21.95 A1,1 0 0 1 11.67,21.94 C7.5,20.5 4,18 4,13 L4,6 A1,1 0 0 1 5,5 C7,5 9.5,3.8 11.24,2.28 A1.17,1.17 0 0 1 12.76,2.28 C14.51,3.81 17,5 19,5 A1,1 0 0 1 20,6 Z M9,12 L11,14 L15,10"),
        ["shrink"] = G("M4,14 L10,14 L10,20 M20,10 L14,10 L14,4 M14,10 L21,3 M3,21 L10,14"),
        ["expand"] = G("M15,3 L21,3 L21,9 M9,21 L3,21 L3,15 M21,3 L14,10 M3,21 L10,14"),
        ["crop"] = G("M6,2 L6,16 A2,2 0 0 0 8,18 L22,18 M18,22 L18,8 A2,2 0 0 0 16,6 L2,6"),
        ["pin-off"] = G("M12.75,7.09 A3,3 0 0 1 16.92,11.26 M18.5,15.65 A17.6,17.6 0 0 0 20,10 A8,8 0 0 0 7.66,3.25 M5.53,5.53 A8,8 0 0 0 4,10 C4,14.99 9.54,20.19 11.4,21.8 A1,1 0 0 0 12.6,21.8 A30,30 0 0 0 16.35,17.86 M2,2 L22,22"),
        ["layers"] = G("M12,2.5 L21.5,7 L12,11.5 L2.5,7 Z M2.5,12 L12,16.5 L21.5,12 M2.5,17 L12,21.5 L21.5,17"),
        ["scissors"] = G("M3,6 A3,3 0 1 0 9,6 A3,3 0 1 0 3,6 Z M3,18 A3,3 0 1 0 9,18 A3,3 0 1 0 3,18 Z M8.12,8.12 L12,12 M20,4 L8.12,15.88 M14.8,14.8 L20,20"),
        ["reorder"] = G("M21,16 L17,20 L13,16 M17,20 L17,4 M3,8 L7,4 L11,8 M7,4 L7,20"),
        ["scan"] = G("M3,7 L3,5 A2,2 0 0 1 5,3 L7,3 M17,3 L19,3 A2,2 0 0 1 21,5 L21,7 M21,17 L21,19 A2,2 0 0 1 19,21 L17,21 M7,21 L5,21 A2,2 0 0 1 3,19 L3,17 M7,8 L15,8 M7,12 L17,12 M7,16 L13,16"),
        ["activity"] = G("M22,12 L18,12 L15,21 L9,3 L6,12 L2,12"),
        ["swap"] = G("M8,3 L4,7 L8,11 M4,7 L20,7 M16,21 L20,17 L16,13 M20,17 L4,17"),
        ["calculator"] = G("M6,2 L18,2 A2,2 0 0 1 20,4 L20,20 A2,2 0 0 1 18,22 L6,22 A2,2 0 0 1 4,20 L4,4 A2,2 0 0 1 6,2 Z M8,6 L16,6 M16,14 L16,18 M16,10 L16,10.01 M12,10 L12,10.01 M8,10 L8,10.01 M12,14 L12,14.01 M8,14 L8,14.01 M12,18 L12,18.01 M8,18 L8,18.01"),
        ["qr"] = G("M4,3 L7,3 A1,1 0 0 1 8,4 L8,7 A1,1 0 0 1 7,8 L4,8 A1,1 0 0 1 3,7 L3,4 A1,1 0 0 1 4,3 Z M17,3 L20,3 A1,1 0 0 1 21,4 L21,7 A1,1 0 0 1 20,8 L17,8 A1,1 0 0 1 16,7 L16,4 A1,1 0 0 1 17,3 Z M4,16 L7,16 A1,1 0 0 1 8,17 L8,20 A1,1 0 0 1 7,21 L4,21 A1,1 0 0 1 3,20 L3,17 A1,1 0 0 1 4,16 Z M21,16 L18,16 A2,2 0 0 0 16,18 L16,21 M21,21 L21,21.01 M12,7 L12,10 A2,2 0 0 1 10,12 L7,12 M3,12 L3,12.01 M12,3 L12,3.01 M12,16 L12,16.01 M16,12 L17,12 M21,12 L21,12.01 M12,21 L12,20"),
        ["lock"] = G("M5,11 L19,11 A2,2 0 0 1 21,13 L21,20 A2,2 0 0 1 19,22 L5,22 A2,2 0 0 1 3,20 L3,13 A2,2 0 0 1 5,11 Z M7,11 L7,7 A5,5 0 0 1 17,7 L17,11"),
        ["search"] = G("M3,11 A8,8 0 1 0 19,11 A8,8 0 1 0 3,11 Z M21,21 L16.65,16.65"),
        ["rotate"] = G("M21,12 A9,9 0 1 1 12,3 C14.52,3 16.93,4 18.74,5.74 L21,8 M21,3 L21,8 L16,8"),
        ["stamp"] = G("M5,22 L19,22 M19.27,13.73 A2.5,2.5 0 0 0 17.5,13 L6.5,13 A2.5,2.5 0 0 0 4,15.5 L4,17 A1,1 0 0 0 5,18 L19,18 A1,1 0 0 0 20,17 L20,15.5 C20,14.84 19.74,14.2 19.27,13.73 Z M14,13 L14,8.5 C14,7 15,6 15,4.5 A3,3 0 0 0 9,4.5 C9,6 10,7 10,8.5 L10,13"),
        ["interleave"] = G("M5,2 L12,2 A1,1 0 0 1 13,3 L13,12 A1,1 0 0 1 12,13 L5,13 A1,1 0 0 1 4,12 L4,3 A1,1 0 0 1 5,2 Z M17,9 L19,9 A1,1 0 0 1 20,10 L20,21 A1,1 0 0 1 19,22 L10,22 A1,1 0 0 1 9,21 L9,17 M16,5 L20,5 L20,6 M7,19 L4,19 L4,17"),
        ["unlock"] = G("M5,11 L19,11 A2,2 0 0 1 21,13 L21,20 A2,2 0 0 1 19,22 L5,22 A2,2 0 0 1 3,20 L3,13 A2,2 0 0 1 5,11 Z M7,11 L7,7 A5,5 0 0 1 16.9,6"),
        ["volume"] = G("M11,4.7 A0.7,0.7 0 0 0 9.8,4.2 L6.4,7.6 A1.4,1.4 0 0 1 5.4,8 L3,8 A1,1 0 0 0 2,9 L2,15 A1,1 0 0 0 3,16 L5.4,16 A1.4,1.4 0 0 1 6.4,16.4 L9.8,19.8 A0.7,0.7 0 0 0 11,19.3 Z M16,9 A5,5 0 0 1 16,15 M19.36,5.64 A9,9 0 0 1 19.36,18.36"),
        ["calendar"] = G("M5,4 L19,4 A2,2 0 0 1 21,6 L21,20 A2,2 0 0 1 19,22 L5,22 A2,2 0 0 1 3,20 L3,6 A2,2 0 0 1 5,4 Z M16,2 L16,6 M8,2 L8,6 M3,10 L21,10"),
        ["convert"] = G("M3,12 A9,9 0 0 1 12,3 A9.75,9.75 0 0 1 18.74,5.74 L21,8 M21,3 L21,8 L16,8 M21,12 A9,9 0 0 1 12,21 A9.75,9.75 0 0 1 5.26,18.26 L3,16 M8,16 L3,16 L3,21"),
        ["upload"] = G("M21,15 L21,19 A2,2 0 0 1 19,21 L5,21 A2,2 0 0 1 3,19 L3,15 M17,8 L12,3 L7,8 M12,3 L12,15"),
        ["globe"] = G("M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 Z M2,12 L22,12 M12,2 C14.5,4.74 16,8.2 16,12 C16,15.8 14.5,19.26 12,22 C9.5,19.26 8,15.8 8,12 C8,8.2 9.5,4.74 12,2 Z"),
        ["printer"] = G("M6,18 L4,18 A2,2 0 0 1 2,16 L2,11 A2,2 0 0 1 4,9 L20,9 A2,2 0 0 1 22,11 L22,16 A2,2 0 0 1 20,18 L18,18 M6,9 L6,3 A1,1 0 0 1 7,2 L17,2 A1,1 0 0 1 18,3 L18,9 M7,14 L17,14 A1,1 0 0 1 18,15 L18,21 A1,1 0 0 1 17,22 L7,22 A1,1 0 0 1 6,21 L6,15 A1,1 0 0 1 7,14 Z"),
        ["app-window"] = G("M4,4 L20,4 A2,2 0 0 1 22,6 L22,18 A2,2 0 0 1 20,20 L4,20 A2,2 0 0 1 2,18 L2,6 A2,2 0 0 1 4,4 Z M2,9.5 L22,9.5 M6,6.8 L6,6.81 M9.5,6.8 L9.5,6.81"),
        ["archive"] = G("M3,3 L21,3 A1,1 0 0 1 22,4 L22,7 A1,1 0 0 1 21,8 L3,8 A1,1 0 0 1 2,7 L2,4 A1,1 0 0 1 3,3 Z M4,8 L4,19 A2,2 0 0 0 6,21 L18,21 A2,2 0 0 0 20,19 L20,8 M10,12 L14,12"),
        ["bell"] = G("M10.27,21 A2,2 0 0 0 13.73,21 M3.26,15.33 A1,1 0 0 0 4,17 L20,17 A1,1 0 0 0 20.74,15.33 C19.41,13.96 18,12.5 18,8 A6,6 0 0 0 6,8 C6,12.5 4.59,13.96 3.26,15.33 Z"),
        ["contrast"] = G("M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 Z M12,18 A6,6 0 0 0 12,6 Z"),
        ["braces"] = G("M8,3 L7,3 A2,2 0 0 0 5,5 L5,10 A2,2 0 0 1 3,12 A2,2 0 0 1 5,14 L5,19 A2,2 0 0 0 7,21 L8,21 M16,21 L17,21 A2,2 0 0 0 19,19 L19,14 A2,2 0 0 1 21,12 A2,2 0 0 1 19,10 L19,5 A2,2 0 0 0 17,3 L16,3"),
        ["table"] = G("M5,3 L19,3 A2,2 0 0 1 21,5 L21,19 A2,2 0 0 1 19,21 L5,21 A2,2 0 0 1 3,19 L3,5 A2,2 0 0 1 5,3 Z M3,9 L21,9 M3,15 L21,15 M12,3 L12,21"),
        ["code"] = G("M16,18 L22,12 L16,6 M8,6 L2,12 L8,18"),
        ["captions"] = G("M5,5 L19,5 A2,2 0 0 1 21,7 L21,17 A2,2 0 0 1 19,19 L5,19 A2,2 0 0 1 3,17 L3,7 A2,2 0 0 1 5,5 Z M7,15 L11,15 M15,15 L17,15 M7,11 L9,11 M13,11 L17,11"),
        ["disc"] = G("M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 Z M10,12 A2,2 0 1 0 14,12 A2,2 0 1 0 10,12 Z"),
        ["dots"] = G("M5,12 L5,12.01 M12,12 L12,12.01 M19,12 L19,12.01"),
        ["check"] = G("M20,6 L9,17 L4,12"),
        ["info"] = G("M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 Z M12,16 L12,12 M12,8 L12,8.01"),
        ["alert"] = G("M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 Z M12,8 L12,12 M12,16 L12,16.01"),
    };

    /// <summary>Fatias da roda: ícone pelo uso do formato e categoria que dá a cor (as mesmas da barra lateral).</summary>
    private static readonly Dictionary<string, (string Icon, string Category)> FormatIcons = new()
    {
        ["jpg"] = ("image", "images"),
        ["png"] = ("layers", "images"),
        ["webp"] = ("globe", "images"),
        ["avif"] = ("shrink", "images"),
        ["tiff"] = ("printer", "images"),
        ["ico"] = ("app-window", "images"),
        ["gif"] = ("grid", "images"),
        ["bmp"] = ("image", "images"),
        ["pdf"] = ("file-text", "pdf"),
        ["mp4"] = ("film", "media"),
        ["mp4-hevc"] = ("shrink", "media"),
        ["mov"] = ("play", "media"),
        ["webm"] = ("globe", "media"),
        ["gif-anim"] = ("image", "images"),
        ["mp3"] = ("music", "media"),
        ["wav"] = ("activity", "media"),
        ["m4a"] = ("volume", "media"),
        ["flac"] = ("disc", "media"),
        ["ogg"] = ("unlock", "media"),
        ["opus"] = ("volume", "media"),
        ["m4r"] = ("bell", "media"),
        ["mp4-cover"] = ("film", "media"),
        ["pdf-txt"] = ("type", "text"),
        ["pdf-pdfa"] = ("archive", "pdf"),
        ["pdf-gray"] = ("contrast", "pdf"),
        ["sub-srt"] = ("captions", "text"),
        ["sub-vtt"] = ("globe", "text"),
        ["sub-ass"] = ("pen", "text"),
        ["txt-utf8"] = ("type", "text"),
        ["txt-ansi"] = ("history", "text"),
        ["data-json"] = ("braces", "utilities"),
        ["data-csv"] = ("table", "utilities"),
        ["markup-pdf"] = ("file-text", "pdf"),
        ["markup-html"] = ("code", "text"),
    };

    private static readonly Dictionary<string, string> CategoryIcons = new()
    {
        ["images"] = "image",
        ["pdf"] = "file-text",
        ["media"] = "play",
        ["text"] = "type",
        ["utilities"] = "grid",
        ["security"] = "shield",
    };

    private static readonly Dictionary<string, string> ToolIcons = new()
    {
        ["converter"] = "convert",
        ["convert-image"] = "image",
        ["compress-image"] = "shrink",
        ["resize-image"] = "expand",
        ["crop-image"] = "crop",
        ["strip-exif"] = "pin-off",
        ["merge-pdf"] = "layers",
        ["split-pdf"] = "scissors",
        ["reorder-pdf"] = "reorder",
        ["compress-pdf"] = "shrink",
        ["images-to-pdf"] = "file-text",
        ["delete-pages"] = "file-x",
        ["rotate-pdf"] = "rotate",
        ["pdf-to-images"] = "image",
        ["page-numbers"] = "hash",
        ["watermark-pdf"] = "stamp",
        ["interleave-pdf"] = "interleave",
        ["protect-pdf"] = "lock",
        ["unlock-pdf"] = "unlock",
        ["rotate-image"] = "rotate",
        ["watermark-image"] = "stamp",
        ["combine-images"] = "layers",
        ["audio-volume"] = "volume",
        ["change-case"] = "type",
        ["sort-lines"] = "lines",
        ["diff-text"] = "swap",
        ["date-calc"] = "calendar",
        ["file-hash"] = "hash",
        ["anonymize-text"] = "shield",
        ["ocr-pdf"] = "scan",
        ["convert-media"] = "film",
        ["trim-media"] = "scissors",
        ["extract-audio"] = "music",
        ["video-to-gif"] = "play",
        ["compress-video"] = "shrink",
        ["word-count"] = "hash",
        ["clean-text"] = "lines",
        ["markdown"] = "pen",
        ["unit-converter"] = "swap",
        ["calculator"] = "calculator",
        ["qr-code"] = "qr",
        ["password"] = "lock",
        ["strip-metadata"] = "file-x",
    };

    public static Geometry Search => Get("search");
    public static Geometry Upload => Get("upload");
    public static Geometry Convert => Get("convert");
    public static Geometry Check => Get("check");
    public static Geometry Alert => Get("alert");
    public static Geometry Info => Get("info");
    public static Geometry Shield => Get("shield");

    public static Geometry Get(string key) => Cache.TryGetValue(key, out var g) ? g : Cache["grid"];

    public static Geometry ForCategory(string categoryId) =>
        Get(CategoryIcons.TryGetValue(categoryId, out var key) ? key : "grid");

    public static Geometry ForTool(string toolId, string categoryId) =>
        ToolIcons.TryGetValue(toolId, out var key) ? Get(key) : ForCategory(categoryId);

    public static (Geometry Icon, string CategoryId) ForFormat(string formatId) =>
        FormatIcons.TryGetValue(formatId, out var f) ? (Get(f.Icon), f.Category) : (Get("convert"), "utilities");

    private static Geometry G(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }
}
