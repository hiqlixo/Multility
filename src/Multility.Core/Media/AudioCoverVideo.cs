using System.Text;

namespace Multility.Core.Media;

/// <summary>
/// Áudio → vídeo MP4 com imagem parada, para postar música ou gravação onde só se aceita vídeo.
/// A imagem é a capa embutida no próprio áudio; sem capa, um fundo escuro com o nome do arquivo
/// (ou só o fundo, se o ImageMagick não conseguir desenhar o texto).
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

        // Sem capa: o fundo com o nome do arquivo é desenhado pelo ImageMagick (o mesmo do resto do app) num PNG temporário.
        // Antes era o drawtext do FFmpeg, mas o caminho da fonte no Windows ("C\:/...") não sobrevivia ao grafo de filtros.
        var card = info.HasCoverArt ? null : TryRenderTitleCard(TitleFrom(input));
        try
        {
            await FfmpegRunner.RunAsync(BuildArguments(input, output, options, info.HasCoverArt, card, info.Duration),
                info.Duration, progress, ct).ConfigureAwait(false);
        }
        finally
        {
            if (card is not null) TryDelete(card);
        }
    }

    /// <summary>Monta os argumentos. Público para ser testável sem executar nada.</summary>
    /// <param name="hasCover">Usa a capa embutida (primeira trilha de vídeo, que num áudio é a "attached pic").</param>
    /// <param name="titleCard">PNG 1280×720 com o nome do arquivo (só sem capa); nulo = fundo liso.</param>
    public static IReadOnlyList<string> BuildArguments(string input, string output, ConversionOptions options, bool hasCover,
        string? titleCard, TimeSpan? duration)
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
        else if (titleCard is not null)
        {
            // O cartão entra como terceira entrada (um quadro) e fica parado sobre o fundo até o fim do áudio.
            args.AddRange(["-i", titleCard]);
            graph = "[1:v][2:v]overlay=0:0:eof_action=repeat,format=yuv420p[v]";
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

    /// <summary>
    /// Desenha o cartão do título (fundo escuro, nome centralizado) num PNG temporário. Nulo se não der: o texto é enfeite,
    /// e o vídeo sai com o fundo liso.
    /// </summary>
    public static string? TryRenderTitleCard(string title)
    {
        var path = Path.Combine(Path.GetTempPath(), $"multility-capa-{Guid.NewGuid():N}.png");
        try
        {
            Images.ImageLimits.Ensure();
            using var card = new ImageMagick.MagickImage(new ImageMagick.MagickColor("#" + Background[2..]), Width, Height);
            using var label = new ImageMagick.MagickImage("label:" + Images.ImageOps.LiteralLabel(title), new ImageMagick.MagickReadSettings
            {
                BackgroundColor = ImageMagick.MagickColors.Transparent,
                FillColor = new ImageMagick.MagickColor("#EEEEF2"),
                FontPointsize = FontSize(title),
                Font = FindFont(),
            });
            card.Composite(label, ImageMagick.Gravity.Center, ImageMagick.CompositeOperator.Over);
            card.Write(path, ImageMagick.MagickFormat.Png);
            return path;
        }
        catch (Exception ex) when (ex is ImageMagick.MagickException or IOException or UnauthorizedAccessException)
        {
            TryDelete(path);
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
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
