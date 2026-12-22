using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Multility.Core;
using Multility.Core.Media;
using Multility.Core.Tools;

namespace Multility.App.ViewModels;

/// <summary>Ferramentas de mídia em lote: aparar, comprimir vídeo, vídeo → GIF e volume.</summary>
public sealed class MediaToolViewModel : FileToolViewModel
{
    // Aparar
    private Choice<bool> _trimByDuration;
    private string _trimStartText = "0:00";
    private string _trimEndText = "";
    private Choice<TrimMode> _trimMode;

    // Comprimir
    private Choice<VideoPreset> _preset;
    private Choice<VideoCodec> _codec;
    private Choice<int> _resolution;
    private int _crf;
    private Choice<int> _audioKbps;
    private bool _useTarget;
    private string _targetText = "16";

    // GIF
    private string _gifStartText = "0:00";
    private string _gifDurationText = "5";
    private Choice<int> _gifFps;
    private Choice<int> _gifWidth;
    private bool _gifLoop = true;
    private Choice<AnimationFormat> _gifFormat;

    // Volume
    private Choice<VolumeMode> _volumeMode;
    private Choice<double> _loudness;
    private int _gainDb = 3;

    // Arquivo da fila
    private string _infoText = "";
    private CancellationTokenSource? _probeCts;

    public MediaToolViewModel() : base(ToolCatalog.ById("trim-media")!)
    {
        _trimByDuration = TrimRangeModes[0];
        _trimMode = TrimModes[0];
        _codec = Codecs[0];
        _audioKbps = AudioRates[1];
        _gifFps = GifFpsChoices[1];
        _gifWidth = GifWidths[1];
        _gifFormat = GifFormats[0];
        _volumeMode = VolumeModes[0];
        _loudness = LoudnessTargets[0];
        _resolution = Resolutions[1];
        _preset = Presets[1];
        ApplyPreset(_preset.Value);

        Jobs.CollectionChanged += (_, _) => _ = RefreshInfoAsync();
        ImageToolViewModel.RequeryWhenIdle(this);
    }

    // ---- Ferramenta ----

    public override bool IsCombined => false;

    private bool VideoOnly => Tool.Id is "compress-video" or "video-to-gif";

    protected override (string One, string Many) Noun => VideoOnly ? ("vídeo", "vídeos") : ("áudio/vídeo", "áudios/vídeos");

    protected override string Verb => Tool.Id switch
    {
        "trim-media" => "Aparar",
        "compress-video" => "Comprimir",
        "video-to-gif" => GifFormat.Value == AnimationFormat.WebP ? "Criar WebP" : "Criar GIF",
        "audio-volume" => VolumeMode.Value == Core.Media.VolumeMode.Normalize ? "Normalizar" : "Ajustar volume",
        _ => "Executar",
    };

    private const string VideoPatterns = "*.mp4;*.mov;*.mkv;*.webm;*.avi;*.wmv;*.m4v;*.mpg;*.mpeg;*.3gp;*.flv;*.ts";
    private const string AudioPatterns = "*.mp3;*.m4a;*.aac;*.wav;*.flac;*.ogg;*.oga;*.opus;*.aiff;*.aif;*.wma;*.amr";

    public override string BrowseFilter => VideoOnly
        ? $"Vídeos|{VideoPatterns}|Todos os arquivos|*.*"
        : $"Áudio e vídeo|{VideoPatterns};{AudioPatterns}|Todos os arquivos|*.*";

    public override string QueueHint => Tool.Id switch
    {
        "trim-media" => "O mesmo trecho é cortado de cada arquivo da fila.",
        "video-to-gif" => "Cada vídeo da fila vira uma animação.",
        _ => base.QueueHint,
    };

    protected override bool CanRunOptions => OptionsError.Length == 0;

    protected override void OnConfigured() => _ = RefreshInfoAsync();

    public bool ShowTrim => Tool.Id == "trim-media";
    public bool ShowCompress => Tool.Id == "compress-video";
    public bool ShowGif => Tool.Id == "video-to-gif";
    public bool ShowVolume => Tool.Id == "audio-volume";

    // ---- Arquivo da fila (duração) ----

    /// <summary>Duração e tamanho do primeiro arquivo da fila, lidos pelo FFmpeg.</summary>
    public string InfoText { get => _infoText; private set { if (Set(ref _infoText, value)) Raise(nameof(HasInfo)); } }
    public bool HasInfo => InfoText.Length > 0;

    private string? _probedPath;
    private MediaInfo? _probedInfo;

    private async Task RefreshInfoAsync()
    {
        var first = Jobs.FirstOrDefault(j => j.IsSupported)?.Path;
        var others = Jobs.Count(j => j.IsSupported) - 1;
        string Text(MediaInfo info) =>
            $"{Path.GetFileName(first)} · {info.Describe()}" + (others > 0 ? $" (e mais {others})" : "");

        if (first is null)
        {
            _probeCts?.Cancel();
            _probedPath = null;
            InfoText = "";
            return;
        }
        // Mesmo primeiro arquivo (ex.: 50 arquivos soltos de uma vez): só atualiza a contagem, sem abrir o FFmpeg de novo.
        if (string.Equals(first, _probedPath, StringComparison.OrdinalIgnoreCase))
        {
            if (_probedInfo is { } known) InfoText = Text(known);
            return;
        }

        _probeCts?.Cancel();
        _probeCts?.Dispose();
        var cts = _probeCts = new CancellationTokenSource();
        _probedPath = first;
        _probedInfo = null;
        try
        {
            var info = await MediaProbe.ProbeAsync(first, cts.Token);
            if (cts.IsCancellationRequested) return;
            _probedInfo = info;
            others = Jobs.Count(j => j.IsSupported) - 1;
            InfoText = Text(info);
        }
        catch (Exception) when (!cts.IsCancellationRequested)
        {
            InfoText = ""; // sem FFmpeg ou arquivo ilegível: o erro aparece ao executar
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // ---- Opções: aparar ----

    public IReadOnlyList<Choice<bool>> TrimRangeModes { get; } = [new("Início e fim", false), new("Início e duração", true)];
    public IReadOnlyList<Choice<TrimMode>> TrimModes { get; } =
        [new("Rápido", Core.Media.TrimMode.Fast), new("Preciso", Core.Media.TrimMode.Precise)];

    public Choice<bool> TrimByDuration
    {
        get => _trimByDuration;
        set
        {
            if (!Set(ref _trimByDuration, value)) return;
            Raise(nameof(TrimEndLabel));
            OptionsChanged();
        }
    }

    public string TrimEndLabel => TrimByDuration.Value ? "Duração" : "Fim";
    public string TrimStartText { get => _trimStartText; set { if (Set(ref _trimStartText, value ?? "")) OptionsChanged(); } }
    public string TrimEndText { get => _trimEndText; set { if (Set(ref _trimEndText, value ?? "")) OptionsChanged(); } }

    public Choice<TrimMode> TrimMode
    {
        get => _trimMode;
        set { if (Set(ref _trimMode, value)) Raise(nameof(TrimModeHint)); }
    }

    public string TrimModeHint => TrimMode.Value == Core.Media.TrimMode.Fast
        ? "Instantâneo e sem perda de qualidade. No vídeo, o corte cai no quadro-chave mais próximo (pode começar um pouco antes)."
        : "Corta no ponto exato recodificando (H.264 em alta qualidade). Mais lento. Vídeos que não são MP4, MOV ou MKV saem em MP4.";

    // ---- Opções: comprimir ----

    public IReadOnlyList<Choice<VideoPreset>> Presets { get; } =
        MediaToolRunner.Presets.Select(p => new Choice<VideoPreset>(p.Label, p)).ToList();

    public IReadOnlyList<Choice<VideoCodec>> Codecs { get; } =
        [new("H.264 · compatível", VideoCodec.H264), new("H.265 · menor", VideoCodec.H265)];

    public IReadOnlyList<Choice<int>> Resolutions { get; } =
        [new("Original", 0), new("1080p", 1080), new("720p", 720), new("480p", 480)];

    public IReadOnlyList<Choice<int>> AudioRates { get; } = [new("96 kbps", 96), new("128 kbps", 128)];

    public Choice<VideoPreset> Preset
    {
        get => _preset;
        set { if (Set(ref _preset, value) && value is not null) ApplyPreset(value.Value); }
    }

    private void ApplyPreset(VideoPreset p)
    {
        Resolution = Resolutions.FirstOrDefault(r => r.Value == p.ShortSide) ?? Resolutions[0];
        Crf = p.Crf;
        AudioKbps = AudioRates.FirstOrDefault(a => a.Value == p.AudioKbps) ?? AudioRates[1];
    }

    public Choice<VideoCodec> Codec
    {
        get => _codec;
        set { if (Set(ref _codec, value)) Raise(nameof(CodecHint)); }
    }

    public string CodecHint => Codec.Value == VideoCodec.H264
        ? "Abre em qualquer celular, PC e no WhatsApp."
        : "30–50% menor na mesma qualidade, porém mais lento; aparelhos antigos podem não abrir.";

    public Choice<int> Resolution { get => _resolution; set => Set(ref _resolution, value); }

    public int Crf
    {
        get => _crf;
        set { if (Set(ref _crf, Math.Clamp(value, 18, 34))) Raise(nameof(CrfLabel)); }
    }

    /// <summary>Nome da faixa de qualidade, para quem não conhece CRF.</summary>
    public string CrfLabel => Crf switch
    {
        <= 20 => $"Muito alta · CRF {Crf}",
        <= 24 => $"Alta · CRF {Crf}",
        <= 28 => $"Boa · CRF {Crf}",
        _ => $"Baixa · CRF {Crf}",
    };

    public Choice<int> AudioKbps { get => _audioKbps; set => Set(ref _audioKbps, value); }

    public bool UseTarget
    {
        get => _useTarget;
        set
        {
            if (!Set(ref _useTarget, value)) return;
            Raise(nameof(UseCrf));
            OptionsChanged();
        }
    }

    public bool UseCrf => !UseTarget;
    public string TargetText { get => _targetText; set { if (Set(ref _targetText, value ?? "")) OptionsChanged(); } }

    // ---- Opções: GIF ----

    public IReadOnlyList<Choice<int>> GifFpsChoices { get; } = [new("10 fps", 10), new("15 fps", 15), new("20 fps", 20)];
    public IReadOnlyList<Choice<int>> GifWidths { get; } = [new("320 px", 320), new("480 px", 480), new("640 px", 640), new("Original", 0)];
    public IReadOnlyList<Choice<AnimationFormat>> GifFormats { get; } =
        [new("GIF", AnimationFormat.Gif), new("WebP animado", AnimationFormat.WebP)];

    public string GifStartText { get => _gifStartText; set { if (Set(ref _gifStartText, value ?? "")) OptionsChanged(); } }
    public string GifDurationText { get => _gifDurationText; set { if (Set(ref _gifDurationText, value ?? "")) OptionsChanged(); } }
    public Choice<int> GifFps { get => _gifFps; set => Set(ref _gifFps, value); }
    public Choice<int> GifWidth { get => _gifWidth; set => Set(ref _gifWidth, value); }
    public bool GifLoop { get => _gifLoop; set => Set(ref _gifLoop, value); }

    public Choice<AnimationFormat> GifFormat
    {
        get => _gifFormat;
        set
        {
            if (!Set(ref _gifFormat, value)) return;
            Raise(nameof(RunLabel));
            Raise(nameof(GifFormatHint));
        }
    }

    public string GifFormatHint => GifFormat.Value == AnimationFormat.Gif
        ? "Paleta otimizada de 256 cores. Abre em qualquer lugar."
        : "Cores completas e arquivo bem menor; abre em navegadores, WhatsApp e no Windows 11.";

    // ---- Opções: volume ----

    public IReadOnlyList<Choice<VolumeMode>> VolumeModes { get; } =
        [new("Normalizar", Core.Media.VolumeMode.Normalize), new("Ajustar", Core.Media.VolumeMode.Adjust)];

    public IReadOnlyList<Choice<double>> LoudnessTargets { get; } =
        [new("Fala · −16 LUFS", MediaToolRunner.SpeechLufs), new("Música · −14 LUFS", MediaToolRunner.MusicLufs)];

    public Choice<VolumeMode> VolumeMode
    {
        get => _volumeMode;
        set
        {
            if (!Set(ref _volumeMode, value)) return;
            Raise(nameof(IsNormalize));
            Raise(nameof(IsAdjust));
            Raise(nameof(RunLabel));
            OptionsChanged();
        }
    }

    public bool IsNormalize => VolumeMode.Value == Core.Media.VolumeMode.Normalize;
    public bool IsAdjust => !IsNormalize;
    public Choice<double> Loudness { get => _loudness; set => Set(ref _loudness, value); }

    public int GainDb
    {
        get => _gainDb;
        set
        {
            if (!Set(ref _gainDb, Math.Clamp(value, -20, 20))) return;
            Raise(nameof(GainLabel));
            OptionsChanged();
        }
    }

    public string GainLabel => GainDb > 0 ? $"+{GainDb} dB" : GainDb < 0 ? $"−{-GainDb} dB" : "0 dB";

    // ---- Validação ----

    /// <summary>Problema nas opções digitadas; vazio = pode executar.</summary>
    public string OptionsError
    {
        get
        {
            switch (Tool.Id)
            {
                case "trim-media":
                {
                    if (!MediaTime.TryParse(TrimStartText, out var start)) return "Início inválido. Use 1:23, 01:02:03 ou segundos (83,5).";
                    if (!MediaTime.TryParse(TrimEndText, out var end))
                        return (TrimByDuration.Value ? "Duração" : "Fim") + " inválido. Use 1:23, 01:02:03 ou segundos (83,5).";
                    var s = start ?? TimeSpan.Zero;
                    if (end is { } e)
                    {
                        if (TrimByDuration.Value && e <= TimeSpan.Zero) return "A duração precisa ser maior que zero.";
                        if (!TrimByDuration.Value && e <= s) return "O fim precisa ser depois do início.";
                    }
                    else if (s == TimeSpan.Zero)
                    {
                        return TrimNothingChosen;
                    }
                    return "";
                }
                case "compress-video":
                    return UseTarget && ParseMegabytes(TargetText) is null ? "Informe o tamanho em MB (ex.: 16 ou 24,5)." : "";
                case "video-to-gif":
                {
                    if (!MediaTime.TryParse(GifStartText, out _)) return "Início inválido. Use 1:23 ou segundos.";
                    if (!MediaTime.TryParse(GifDurationText, out var d) || d is not { } dur || dur <= TimeSpan.Zero)
                        return "Informe a duração em segundos.";
                    if (dur > MediaToolRunner.MaxGifDuration) return $"No máximo {MediaToolRunner.MaxGifDuration.TotalSeconds:0} segundos.";
                    return "";
                }
                case "audio-volume":
                    return IsAdjust && GainDb == 0 ? "Escolha um ajuste diferente de 0 dB." : "";
                default:
                    return "";
            }
        }
    }

    public bool HasOptionsError => OptionsError.Length > 0;

    private const string TrimNothingChosen = "Informe onde o trecho começa ou termina.";

    /// <summary>A "falha" é só falta de escolha (tela recém-aberta): mostrada em cinza, não em vermelho.</summary>
    public bool OptionsErrorIsHint => OptionsError == TrimNothingChosen;

    private void OptionsChanged()
    {
        Raise(nameof(OptionsError));
        Raise(nameof(HasOptionsError));
        Raise(nameof(OptionsErrorIsHint));
        CommandManager.InvalidateRequerySuggested();
    }

    private static double? ParseMegabytes(string text) =>
        double.TryParse(text.Trim().Replace('.', ','), NumberStyles.AllowDecimalPoint, CultureInfo.GetCultureInfo("pt-BR"), out var v)
        && v > 0 && v < 100_000 ? v : null;

    private static TimeSpan Time(string text) => MediaTime.TryParse(text, out var t) && t is { } v ? v : TimeSpan.Zero;

    private MediaToolSettings Settings()
    {
        MediaTime.TryParse(TrimEndText, out var trimEnd);
        return new MediaToolSettings
        {
            TrimStart = Time(TrimStartText),
            TrimEnd = TrimByDuration.Value ? null : trimEnd,
            TrimDuration = TrimByDuration.Value ? trimEnd : null,
            TrimMode = TrimMode.Value,
            Codec = Codec.Value,
            Crf = Crf,
            MaxShortSide = Resolution.Value,
            AudioKbps = AudioKbps.Value,
            TargetMegabytes = UseTarget ? ParseMegabytes(TargetText) : null,
            GifStart = Time(GifStartText),
            GifDuration = Time(GifDurationText),
            GifFps = GifFps.Value,
            GifWidth = GifWidth.Value,
            GifLoop = GifLoop,
            GifFormat = GifFormat.Value,
            VolumeMode = VolumeMode.Value,
            LoudnessTarget = Loudness.Value,
            GainDb = GainDb,
        };
    }

    protected override Task<IReadOnlyList<string>> RunCombinedAsync(IReadOnlyList<string> inputs, IProgress<double> progress,
        CancellationToken ct) => throw new NotSupportedException();

    protected override Task<IReadOnlyList<string>> RunOneAsync(string input, IProgress<double> progress, CancellationToken ct) =>
        MediaToolRunner.RunAsync(Tool.Id, input, Settings(), progress, ct);

    protected override string SkippedDetail => "A compressão não deixaria o vídeo ao menos 3% menor; nada foi criado.";

    protected override string DescribeSize(long inputBytes, long outputBytes) => Tool.Id == "compress-video"
        ? $"{base.DescribeSize(inputBytes, outputBytes)} (−{Multility.Core.Pdf.PdfCompressor.Percent(inputBytes, outputBytes)})"
        : base.DescribeSize(inputBytes, outputBytes);
}
