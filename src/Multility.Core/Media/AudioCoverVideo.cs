using System.Text;

namespace Multility.Core.Media;

/// <summary>
/// Áudio → vídeo MP4 com imagem parada, para postar música ou gravação onde só se aceita vídeo.
/// A imagem é a capa embutida no próprio áudio; sem capa, um fundo escuro com o nome do arquivo
/// (ou só o fundo, se o FFmpeg não tiver o filtro de texto ou nenhuma fonte for encontrada).
/// Sempre 1280×720, capa centralizada sem distorcer, H.264 + AAC.
/// </summary>
public static class AudioCoverVideo
{
    /// <summary>Saída do bloco de áudio do Conversor. Fica fora de <see cref="Formats.All"/> para não aparecer no bloco de vídeo.</summary>
    public static readonly OutputFormat Format = new("mp4-cover", "Vídeo com capa (MP4)", ".mp4", MediaKind.Video, [MediaKind.Audio]);

    public const int Width = 1280;
    public const int Height = 720;

    /// <summary>Cor do fundo (a mesma família escura da interface).</summary>
    public const string Background = "0x16181d";

    /// <summary>Imagem parada: 2 quadros por segundo bastam e deixam o arquivo pequeno; um quadro-chave a cada 2 s para avançar no player.</summary>
    private const string Fps = "2";

    public static async Task ConvertAsync(string input, string output, MediaInfo info, ConversionOptions options,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!info.HasAudio) throw new ConversionException($"{Path.GetFileName(input)} não tem áudio.");

        string? title = null, font = null;
        if (!info.HasCoverArt && (font = FindFont()) is not null && await FfmpegFeatures.HasFilterAsync("drawtext", ct).ConfigureAwait(false))
        {
            title = TitleFrom(input);
        }

        try
        {
            await FfmpegRunner.RunAsync(BuildArguments(input, output, options, info.HasCoverArt, title, font, info.Duration),
                info.Duration, progress, ct).ConfigureAwait(false);
        }
        catch (ConversionException) when (title is not null && !ct.IsCancellationRequested)
        {
            // O texto é enfeite: se a fonte ou o filtro falharem neste computador, sai só com o fundo.
            await FfmpegRunner.RunAsync(BuildArguments(input, output, options, false, null, null, info.Duration),
                info.Duration, progress, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Monta os argumentos. Público para ser testável sem executar nada.</summary>
    /// <param name="hasCover">Usa a capa embutida (primeira trilha de vídeo, que num áudio é a "attached pic").</param>
    /// <param name="title">Texto centralizado no fundo (só sem capa); nulo = fundo liso.</param>
    /// <param name="fontFile">Fonte do texto (obrigatória com <paramref name="title"/>).</param>
    public static IReadOnlyList<string> BuildArguments(string input, string output, ConversionOptions options, bool hasCover,
        string? title, string? fontFile, TimeSpan? duration)
    {
        var args = new List<string>
        {
            "-hide_banner", "-nostdin", "-y", "-i", input,
            "-f", "lavfi", "-i", $"color=c={Background}:s={Width}x{Height}:r={Fps}",
        };

        string graph;
        if (hasCover)
        {
            // Capa centralizada sem distorcer (amplia as pequenas), medidas pares; "repeat" mantém o único quadro da capa até o fim.
            graph = $"[0:v:0]scale={Width}:{Height}:force_original_aspect_ratio=decrease:force_divisible_by=2,setsar=1[capa];" +
                    "[1:v][capa]overlay=(W-w)/2:(H-h)/2:eof_action=repeat,format=yuv420p[v]";
        }
        else if (title is not null && fontFile is not null && FilterPath(fontFile) is { } font)
        {
            graph = $"[1:v]drawtext=fontfile={font}:text={FilterText(title)}:expansion=none:fontcolor=0xEEEEF2:" +
                    $"fontsize={FontSize(title)}:x=(w-text_w)/2:y=(h-text_h)/2,format=yuv420p[v]";
        }
        else
        {
            graph = "[1:v]format=yuv420p[v]";
        }

        args.AddRange(["-filter_complex", graph, "-map", "[v]", "-map", "0:a:0"]);
        if (options.StripMetadata) args.AddRange(["-map_metadata", "-1"]);
        args.AddRange(["-c:v", "libx264", "-tune", "stillimage", "-preset", "medium", "-crf", "23", "-g", "4", "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-b:a", MediaConverter.AudioBitrate(options.ClampedQuality), "-shortest"]);
        // O fundo é infinito: o -shortest para no fim do áudio, e a duração explícita garante (em versões antigas ele passava um pouco).
        if (duration is { } d && d > TimeSpan.Zero) args.AddRange(["-t", MediaTime.ToArgument(d)]);
        args.AddRange(["-movflags", "+faststart", "-progress", "pipe:1", "-nostats", output]);
        return args;
    }

    /// <summary>Nome do arquivo como título: sem extensão, "_" vira espaço, no máximo 60 caracteres.</summary>
    public static string TitleFrom(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path).Replace('_', ' ').Trim();
        var sb = new StringBuilder(name.Length);
        foreach (var c in name) sb.Append(char.IsControl(c) ? ' ' : c);
        name = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.Length == 0) return "Áudio";
        return name.Length <= 60 ? name : name[..59].TrimEnd() + "…";
    }

    private static int FontSize(string title) => title.Length switch { <= 24 => 64, <= 40 => 48, _ => 36 };

    /// <summary>
    /// Texto para o drawtext dentro do -filter_complex: entre aspas simples (protege , ; [ ] do grafo) e com \ e : escapados
    /// para a segunda leitura (opções do filtro). Aspas simples viram o apóstrofo tipográfico, que não precisa de escape.
    /// </summary>
    public static string FilterText(string text) =>
        "'" + text.Replace('\'', '’').Replace("\\", "\\\\").Replace(":", "\\:") + "'";

    /// <summary>Caminho de arquivo para opção de filtro ("C\:/Windows/Fonts/segoeui.ttf" entre aspas); nulo se tiver aspas simples.</summary>
    public static string? FilterPath(string path)
    {
        if (path.Contains('\'')) return null;
        return "'" + path.Replace('\\', '/').Replace(":", "\\:") + "'";
    }

    /// <summary>Fonte para o título: Segoe UI/Arial no Windows; DejaVu/Liberation no Linux (testes).</summary>
    public static string? FindFont()
    {
        var candidates = new List<string>();
        var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (string.IsNullOrEmpty(fonts) && OperatingSystem.IsWindows())
        {
            fonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
        }
        if (!string.IsNullOrEmpty(fonts))
        {
            candidates.AddRange([Path.Combine(fonts, "segoeui.ttf"), Path.Combine(fonts, "arial.ttf")]);
        }
        candidates.AddRange([
            "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
        ]);
        return candidates.FirstOrDefault(File.Exists);
    }
}
