using System.Linq;
using ImageMagick;
using Multility.Core;
using Multility.Core.Tools;

namespace Multility.Core.Tests;

/// <summary>Aba Conversor: reconhecimento do tipo, formatos por tipo, padrões e fila mista.</summary>
public sealed class AutoConvertTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mlt-autoconv-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData("foto.HEIC", SourceKind.Image)]
    [InlineData("print.png", SourceKind.Image)]
    [InlineData("C:\\x\\eco.mov", SourceKind.Video)]
    [InlineData("ditado.m4a", SourceKind.Audio)]
    [InlineData("laudo.PDF", SourceKind.Pdf)]
    [InlineData("notas.rtf", SourceKind.Unsupported)] // .txt agora é SourceKind.Text
    [InlineData("planilha.xlsx", SourceKind.Unsupported)]
    [InlineData("sem_extensao", SourceKind.Unsupported)]
    public void Detects_kind_including_pdf(string path, SourceKind expected) =>
        Assert.Equal(expected, AutoConvert.Detect(path));

    [Fact]
    public void Offers_only_the_formats_of_each_kind()
    {
        var image = Ids(SourceKind.Image);
        Assert.Contains("webp", image);
        Assert.Contains("pdf", image); // imagem → PDF
        Assert.DoesNotContain("mp3", image);

        var audio = Ids(SourceKind.Audio);
        Assert.Equal(["mp3", "m4a", "wav", "flac", "ogg", "opus", "aiff", "alac", "m4r", "wma", "mp4-cover"], audio);

        Assert.Equal(["png", "jpg"], AutoConvert.GroupsFor(SourceKind.Pdf)[0].Formats.Select(f => f.Id)); // + "Documento", com o Ghostscript
        Assert.Empty(AutoConvert.TargetsFor(SourceKind.Unsupported));
    }

    [Fact]
    public void Video_separates_video_formats_from_audio_extraction()
    {
        var groups = AutoConvert.GroupsFor(SourceKind.Video);
        Assert.Equal(["Vídeo", "Só o áudio", "Legendas"], groups.Select(g => g.Label));
        Assert.Contains(groups[0].Formats, f => f.Id == "mp4");
        Assert.DoesNotContain(groups[0].Formats, f => f.Kind == MediaKind.Audio);
        Assert.All(groups[1].Formats, f => Assert.Equal(MediaKind.Audio, f.Kind));
        Assert.NotNull(groups[1].Hint);
    }

    [Fact]
    public void CanConvert_follows_the_kind()
    {
        Assert.True(AutoConvert.CanConvert(SourceKind.Video, Formats.ById("mp3")));
        Assert.False(AutoConvert.CanConvert(SourceKind.Audio, Formats.ById("mp4")));
        Assert.True(AutoConvert.CanConvert(SourceKind.Pdf, Formats.ById("jpg")));
        Assert.False(AutoConvert.CanConvert(SourceKind.Pdf, Formats.ById("webp")));
    }

    [Theory]
    [InlineData(SourceKind.Image, new[] { "a.heic", "b.png" }, "jpg")]
    [InlineData(SourceKind.Image, new[] { "a.jpg" }, "png")]
    [InlineData(SourceKind.Image, new[] { "a.png", "b.PNG" }, "jpg")] // não sugere PNG → PNG
    [InlineData(SourceKind.Audio, new[] { "a.wav" }, "mp3")]
    [InlineData(SourceKind.Audio, new[] { "a.mp3" }, "m4a")]
    [InlineData(SourceKind.Video, new[] { "a.mov" }, "mp4")]
    [InlineData(SourceKind.Video, new[] { "a.mp4" }, "mp4")] // recodificar para H.264 é a conversão "compatível"
    [InlineData(SourceKind.Pdf, new[] { "a.pdf" }, "png")]
    public void Default_format_per_kind(SourceKind kind, string[] inputs, string expected) =>
        Assert.Equal(expected, AutoConvert.DefaultFor(kind, inputs).Id);

    [Fact]
    public void Remembered_choice_wins_when_it_fits_the_kind()
    {
        Assert.Equal("webp", AutoConvert.DefaultFor(SourceKind.Image, ["a.heic"], "webp").Id);
        Assert.Equal("mp3", AutoConvert.DefaultFor(SourceKind.Video, ["a.mov"], "mp3").Id);
        // Escolha que não serve para o tipo (ou id antigo) é ignorada.
        Assert.Equal("png", AutoConvert.DefaultFor(SourceKind.Pdf, ["a.pdf"], "webp").Id);
        Assert.Equal("mp4", AutoConvert.DefaultFor(SourceKind.Video, ["a.mov"], "formato-que-sumiu").Id);
    }

    [Fact]
    public void Summarize_groups_a_mixed_queue_in_block_order()
    {
        var summary = AutoConvert.Summarize(["laudo.pdf", "a.png", "b.heic", "c.mp4", "nota.rtf", "d.jpg", "voz.m4a"]);
        Assert.Equal(
            [(SourceKind.Image, 3), (SourceKind.Video, 1), (SourceKind.Audio, 1), (SourceKind.Pdf, 1)],
            summary.ToArray());
        Assert.Equal("Imagens · 3 arquivos", AutoConvert.Title(SourceKind.Image, 3));
        Assert.Equal("Vídeo · 1 arquivo", AutoConvert.Title(SourceKind.Video, 1));
        Assert.Equal("PDFs · 2 arquivos", AutoConvert.Title(SourceKind.Pdf, 2));
    }

    [Fact]
    public void Parses_diagnostic_choices()
    {
        // Um id só vale para todo tipo que o aceita (compatível com --mode=webp e --mode=mp3).
        var single = AutoConvert.ParseChoices("mp3");
        Assert.Equal("mp3", single[SourceKind.Video].Id);
        Assert.Equal("mp3", single[SourceKind.Audio].Id);
        Assert.False(single.ContainsKey(SourceKind.Image));

        var webp = AutoConvert.ParseChoices("webp");
        Assert.Equal([SourceKind.Image], webp.Keys);

        var mixed = AutoConvert.ParseChoices("image:webp, vídeo:mp3,pdf:jpg,pdf:mp4,xyz:png,image:nada");
        Assert.Equal("webp", mixed[SourceKind.Image].Id);
        Assert.Equal("mp3", mixed[SourceKind.Video].Id);
        Assert.Equal("jpg", mixed[SourceKind.Pdf].Id); // pdf:mp4 não serve e é ignorado
        Assert.Equal(3, mixed.Count);
        Assert.Empty(AutoConvert.ParseChoices(null));
    }

    [Fact]
    public async Task Converts_pdf_to_one_image_per_page_beside_the_original()
    {
        var pdf = MakePdf("laudo.pdf", 3);
        var first = await AutoConvert.ConvertAsync(pdf, Formats.ById("png"), new ConversionOptions());
        Assert.Equal(["laudo_p1.png", "laudo_p2.png", "laudo_p3.png"], first.Select(Path.GetFileName));
        Assert.All(first, p => Assert.Equal(_dir, Path.GetDirectoryName(p)));

        // De novo: não sobrescreve.
        var second = await AutoConvert.ConvertAsync(pdf, Formats.ById("jpg"), new ConversionOptions());
        Assert.Equal(["laudo_p1.jpg", "laudo_p2.jpg", "laudo_p3.jpg"], second.Select(Path.GetFileName));
        var third = await AutoConvert.ConvertAsync(pdf, Formats.ById("png"), new ConversionOptions());
        Assert.Equal("laudo_p1 (1).png", Path.GetFileName(third[0]));
        using var check = new MagickImage(second[0]);
        Assert.Equal(MagickFormat.Jpeg, check.Format);
    }

    [Fact]
    public async Task Pdf_output_goes_to_the_chosen_folder()
    {
        var pdf = MakePdf("exame.pdf", 1);
        var outDir = Path.Combine(_dir, "saida");
        var outputs = await AutoConvert.ConvertAsync(pdf, Formats.ById("png"), new ConversionOptions { OutputDirectory = outDir });
        Assert.Equal(Path.Combine(outDir, "exame_p1.png"), Assert.Single(outputs));
    }

    [Fact]
    public async Task Converts_a_mixed_queue_each_with_the_format_of_its_kind()
    {
        var png = MakePng("foto.png");
        var pdf = MakePdf("doc.pdf", 2);
        var plan = new Dictionary<SourceKind, OutputFormat>
        {
            [SourceKind.Image] = Formats.ById("webp"),
            [SourceKind.Pdf] = Formats.ById("jpg"),
        };

        var outputs = new List<string>();
        foreach (var input in new[] { png, pdf })
        {
            outputs.AddRange(await AutoConvert.ConvertAsync(input, plan[AutoConvert.Detect(input)], new ConversionOptions()));
        }
        Assert.Equal(["foto.webp", "doc_p1.jpg", "doc_p2.jpg"], outputs.Select(Path.GetFileName));
        Assert.All(outputs, p => Assert.True(new FileInfo(p).Length > 0));
    }

    [Fact]
    public async Task Converts_video_audio_with_ffmpeg_when_available()
    {
        var ffmpeg = MediaConverter.LocateFfmpeg();
        if (ffmpeg is null) return; // sem ffmpeg: os testes de argumentos já cobrem a montagem.
        var video = Path.Combine(_dir, "clipe.mp4");
        var gen = System.Diagnostics.Process.Start(ffmpeg,
        [
            "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "testsrc2=size=160x120:rate=10:duration=1",
            "-f", "lavfi", "-i", "sine=frequency=440:duration=1", "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-shortest", video,
        ])!;
        await gen.WaitForExitAsync();

        var audio = await AutoConvert.ConvertAsync(video, Formats.ById("mp3"), new ConversionOptions());
        Assert.Equal("clipe.mp3", Path.GetFileName(Assert.Single(audio)));
    }

    [Fact]
    public async Task Rejects_unsupported_files_and_wrong_formats()
    {
        var txt = Path.Combine(_dir, "nota.rtf");
        File.WriteAllText(txt, "oi");
        var ex = await Assert.ThrowsAsync<ConversionException>(() =>
            AutoConvert.ConvertAsync(txt, Formats.ById("png"), new ConversionOptions()));
        Assert.Contains("não suportado", ex.Message);

        var pdf = MakePdf("x.pdf", 1);
        await Assert.ThrowsAsync<ConversionException>(() => AutoConvert.ConvertAsync(pdf, Formats.ById("mp3"), new ConversionOptions()));
    }

    [Fact]
    public void Converter_is_in_the_catalog_and_suggested_for_convertible_drops()
    {
        var tool = ToolCatalog.ById(ToolCatalog.ConverterId)!;
        Assert.True(tool.IsAvailable);
        Assert.Equal("Conversor", tool.Name);
        Assert.Equal(ToolCatalog.ConverterId, ToolCatalog.Search("transformar")[0].Id);
        Assert.Contains(ToolCatalog.Search("conver"), t => t.Id == ToolCatalog.ConverterId);

        Assert.Equal(ToolCatalog.ConverterId, ToolCatalog.SuggestFor([FileKind.Pdf])[0].Id);
        Assert.Equal(ToolCatalog.ConverterId, ToolCatalog.SuggestFor([FileKind.Image, FileKind.Video, FileKind.Pdf])[0].Id);
        // Com um arquivo convertível no meio, o Conversor aparece (o resto entra na fila como não suportado).
        Assert.Contains(ToolCatalog.SuggestFor([FileKind.Image, FileKind.Text]), t => t.Id == ToolCatalog.ConverterId);
        Assert.DoesNotContain(ToolCatalog.SuggestFor([FileKind.Text]), t => t.Id == ToolCatalog.ConverterId);
    }

    [Fact]
    public void Prefs_keep_converter_choices_and_drop_empty_ones()
    {
        var path = Path.Combine(_dir, "prefs.json");
        var prefs = new UserPrefs();
        prefs.ConverterFormats["Image"] = "webp";
        prefs.Save(path);
        Assert.Equal("webp", UserPrefs.Load(path).ConverterFormats["Image"]);

        File.WriteAllText(path, """{ "ConverterFormats": { "Image": "jpg", "Video": null, "": "png" } }""");
        Assert.Equal(new Dictionary<string, string> { ["Image"] = "jpg" }, UserPrefs.Load(path).ConverterFormats);
        File.WriteAllText(path, """{ "Favorites": [] }""");
        Assert.Empty(UserPrefs.Load(path).ConverterFormats);
    }

    private static List<string> Ids(SourceKind kind) => AutoConvert.TargetsFor(kind).Select(f => f.Id).ToList();

    private string MakePdf(string name, int pages)
    {
        var path = Path.Combine(_dir, name);
        using var doc = new PdfSharp.Pdf.PdfDocument();
        for (var i = 0; i < pages; i++)
        {
            var page = doc.AddPage();
            page.Width = PdfSharp.Drawing.XUnit.FromPoint(120);
            page.Height = PdfSharp.Drawing.XUnit.FromPoint(160);
        }
        doc.Save(path);
        return path;
    }

    private string MakePng(string name)
    {
        var path = Path.Combine(_dir, name);
        using var img = new MagickImage(MagickColors.SteelBlue, 40, 30);
        img.Write(path, MagickFormat.Png);
        return path;
    }
}
