using System.Text;
using System.Text.RegularExpressions;
using Multility.Core.Media;
using Multility.Core.Text;

namespace Multility.Core;

/// <summary>Trilha de legenda dentro de um vídeo: posição entre as legendas (para <c>-map 0:s:N</c>), codec e língua.</summary>
public sealed record SubtitleTrack(int Index, string Codec, string? Language)
{
    /// <summary>Legendas de texto viram SRT; as de imagem (Blu-ray PGS, DVD VobSub, DVB) precisariam de OCR.</summary>
    public bool IsText => Codec is "subrip" or "srt" or "ass" or "ssa" or "mov_text" or "webvtt" or "text";
}

/// <summary>
/// Converte legendas entre SRT, WebVTT e ASS com o FFmpeg e extrai as legendas de texto embutidas em vídeos.
/// A entrada é lida como texto antes (UTF-8, UTF-16 ou Windows-1252, o comum em .srt baixado no Brasil) e entregue
/// ao FFmpeg em UTF-8, para os acentos saírem certos. Grava num temporário e move no fim, sem sobrescrever nada.
/// </summary>
public static partial class SubtitleConverter
{
    public static async Task<IReadOnlyList<string>> ConvertAsync(string input, OutputFormat format, ConversionOptions options,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!File.Exists(input)) throw new ConversionException("Arquivo não encontrado.");
        if (options.OutputDirectory is { } dir) Directory.CreateDirectory(dir);
        if (format.Id == SubtitleTargets.FromVideo.Id) return await ExtractAsync(input, options, progress, ct).ConfigureAwait(false);
        return [await ConvertFileAsync(input, format, options, progress, ct).ConfigureAwait(false)];
    }

    private static string Muxer(OutputFormat format) => format.Extension switch
    {
        ".vtt" => "webvtt",
        ".ass" => "ass",
        _ => "srt",
    };

    private static async Task<string> ConvertFileAsync(string input, OutputFormat format, ConversionOptions options,
        IProgress<double>? progress, CancellationToken ct)
    {
        var name = Path.GetFileName(input);
        if (SubtitleTargets.FormatOf(input) == format)
        {
            throw new ConversionException($"{name} já está em {format.Label}. Escolha outro formato.");
        }
        if (!SubtitleTargets.All.Contains(format)) throw new ConversionException($"{format.Label} não é um formato de legenda.");

        // TextFiles: detecta UTF-8/UTF-16 e cai para Windows-1252 quando não é UTF-8 válido.
        var text = TextFiles.Read(input);
        if (string.IsNullOrWhiteSpace(text)) throw new ConversionException($"{name} está vazio.");

        var work = Directory.CreateTempSubdirectory("multility-legenda-").FullName;
        string? output = null;
        try
        {
            // O FFmpeg reconhece o formato pela extensão (.ssa e .ass usam o mesmo leitor).
            var temp = Path.Combine(work, "entrada" + Path.GetExtension(input).ToLowerInvariant());
            await File.WriteAllTextAsync(temp, text.TrimStart('\uFEFF'), new UTF8Encoding(false), ct).ConfigureAwait(false);
            var result = Path.Combine(work, "saida" + format.Extension);
            progress?.Report(0.1);
            await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-y", "-i", temp, "-map", "0:s:0", "-f", Muxer(format), result],
                ct: ct).ConfigureAwait(false);
            if (!File.Exists(result) || !HasCues(result, format))
            {
                throw new ConversionException($"Nenhuma fala reconhecida em {name}: confira se é mesmo uma legenda {Path.GetExtension(input).TrimStart('.').ToUpperInvariant()}.");
            }

            output = ConversionService.ReserveOutput(input, format, options.OutputDirectory);
            File.Move(result, output, overwrite: true); // substitui só o arquivo vazio que reservou o nome
            progress?.Report(1);
            return output;
        }
        catch when (output is not null)
        {
            ConversionService.DeleteWithRetry(output);
            throw;
        }
        finally
        {
            TryDeleteDirectory(work);
        }
    }

    /// <summary>A saída tem ao menos uma fala (o FFmpeg grava só o cabeçalho quando não entende nada).</summary>
    private static bool HasCues(string path, OutputFormat format)
    {
        var text = File.ReadAllText(path);
        return format.Extension == ".ass" ? text.Contains("Dialogue:", StringComparison.Ordinal) : text.Contains("-->", StringComparison.Ordinal);
    }

    /// <summary>
    /// Extrai cada trilha de legenda em texto para "filme.por.srt", "filme.eng.srt"… (sem língua: "filme.srt", ou
    /// "filme.1.srt", "filme.2.srt" quando há várias). Players como VLC e MPC carregam esses nomes sozinhos.
    /// </summary>
    private static async Task<IReadOnlyList<string>> ExtractAsync(string input, ConversionOptions options, IProgress<double>? progress,
        CancellationToken ct)
    {
        var name = Path.GetFileName(input);
        var probe = await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-i", input], ct: ct, throwOnError: false).ConfigureAwait(false);
        var tracks = ParseTracks(probe);
        if (tracks.Count == 0) throw new ConversionException($"{name} não tem legendas embutidas.");
        var text = tracks.Where(t => t.IsText).ToList();
        if (text.Count == 0)
        {
            throw new ConversionException($"As legendas de {name} não são texto (são imagens, como as de Blu-ray e DVD): não dá para gerar SRT.");
        }

        var outputs = new List<string>();
        var work = Directory.CreateTempSubdirectory("multility-legenda-").FullName;
        try
        {
            // Uma passada só pelo vídeo, com uma saída por trilha (ler um filme inteiro por trilha seria lento).
            var args = new List<string> { "-hide_banner", "-nostdin", "-y", "-progress", "pipe:1", "-nostats", "-i", input };
            for (var i = 0; i < text.Count; i++)
            {
                args.AddRange(["-map", $"0:s:{text[i].Index}", "-c:s", "srt", "-f", "srt", Path.Combine(work, $"trilha{i}.srt")]);
            }
            await FfmpegRunner.RunAsync(args, progress: progress, ct: ct).ConfigureAwait(false);

            for (var i = 0; i < text.Count; i++)
            {
                var temp = Path.Combine(work, $"trilha{i}.srt");
                if (!File.Exists(temp) || new FileInfo(temp).Length == 0) continue; // trilha sem nenhuma fala

                var track = text[i];
                var suffix = track.Language is { } lang ? "." + lang : text.Count > 1 ? "." + (i + 1) : "";
                var output = OutputPaths.WithSuffix(input, suffix, ".srt", options.OutputDirectory);
                File.Move(temp, output, overwrite: false);
                outputs.Add(output);
            }
        }
        catch
        {
            foreach (var o in outputs) ConversionService.DeleteWithRetry(o);
            throw;
        }
        finally
        {
            TryDeleteDirectory(work);
        }

        if (outputs.Count == 0) throw new ConversionException($"As legendas de {name} estão vazias.");
        return outputs;
    }

    /// <summary>Lê as trilhas de legenda da descrição que o ffmpeg escreve (só da entrada).</summary>
    public static IReadOnlyList<SubtitleTrack> ParseTracks(string ffmpegOutput)
    {
        var tracks = new List<SubtitleTrack>();
        foreach (var raw in ffmpegOutput.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("Output #", StringComparison.Ordinal)) break;
            var m = SubtitleStream().Match(line);
            if (!m.Success) continue;
            var lang = m.Groups[1].Success ? m.Groups[1].Value.ToLowerInvariant() : null;
            if (lang is "und" or "unk" or "" || (lang is not null && !lang.All(char.IsAsciiLetter))) lang = null;
            tracks.Add(new SubtitleTrack(tracks.Count, m.Groups[2].Value, lang));
        }
        return tracks;
    }

    private static void TryDeleteDirectory(string dir)
    {
        try { Directory.Delete(dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* temporário: o sistema limpa depois */ }
    }

    [GeneratedRegex(@"^\s*Stream #\d+:\d+(?:\[[^\]]*\])?(?:\(([^)]*)\))?: Subtitle: (\w+)")]
    private static partial Regex SubtitleStream();
}
