using Multility.Core;
using Multility.Core.Explorer;

namespace Multility.Core.Tests;

/// <summary>Menu do botão direito do Explorer: itens por extensão, chaves do Registro e mensagem entre execuções.</summary>
public sealed class ExplorerMenuTests
{
    private const string Exe = @"C:\Users\Zé Ávila\Multility\Multility.exe";

    [Fact]
    public void Every_convertible_extension_has_a_menu_whose_formats_apply_to_it()
    {
        Assert.Equal(AutoConvert.InputExtensions.Count, AutoConvert.InputExtensions.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(AutoConvert.InputExtensions, ext =>
        {
            var kind = AutoConvert.Detect("x" + ext);
            Assert.NotEqual(SourceKind.Unsupported, kind);
            var items = ExplorerMenu.ItemsFor(ext);
            Assert.InRange(items.Count, 2, 16); // ao menos um formato + "Abrir no Multility"; o Explorer corta depois de 16
            Assert.Null(items[^1].FormatId);
            Assert.All(items.SkipLast(1), i =>
            {
                // O grupo "Documento" do PDF depende do Ghostscript, que pode faltar na máquina de teste.
                var targets = kind == SourceKind.Pdf ? AutoConvert.PdfGroups(hasGhostscript: true).SelectMany(g => g.Formats) : AutoConvert.TargetsFor(kind);
                Assert.Contains(targets, f => f.Id == i.FormatId);
                Assert.False(AutoConvert.IsAlreadyIn("x" + ext, i.FormatId!));
            });
        });
    }

    [Theory]
    [InlineData(".jpeg", "png,webp,avif,tiff,pdf")]
    [InlineData(".heic", "jpg,png,webp,avif,tiff,pdf")]
    [InlineData(".mp4", "webm,mov,gif-anim,mp3,m4a")]
    [InlineData(".pdf", "jpg,png,pdf-txt,pdf-pdfa,pdf-gray")]
    [InlineData(".csv", "data-json")]
    [InlineData(".html", "markup-pdf")]
    [InlineData(".docx", "")]
    public void Items_skip_the_format_the_file_already_has(string ext, string expected) =>
        Assert.Equal(expected, string.Join(',', ExplorerMenu.ItemsFor(ext).Select(i => i.FormatId).OfType<string>()));

    [Theory]
    [InlineData("a.JPG", "jpg", true)]
    [InlineData("a.tif", "tiff", true)]
    [InlineData("a.mp4", "mp4", true)]
    [InlineData("a.mp4", "mp4-hevc", false)] // muda o codec
    [InlineData("a.m4a", "alac", false)]
    [InlineData("a.pdf", "pdf-pdfa", false)]
    [InlineData("a.txt", "txt-ansi", false)]
    [InlineData("a.png", "jpg", false)]
    public void Knows_when_there_is_nothing_to_convert(string path, string format, bool expected) =>
        Assert.Equal(expected, AutoConvert.IsAlreadyIn(path, format));

    [Fact]
    public void Registry_entries_quote_the_paths_and_stay_under_the_per_extension_key()
    {
        var entries = ExplorerMenu.Build(Exe);

        Assert.All(entries, e => Assert.Matches(@"^SystemFileAssociations\\\.[a-z0-9]+\\shell\\Multility(\\|$)", e.Key));
        Assert.Contains(entries, e => e.Key.EndsWith(@"\.png\shell\Multility\shell\01_jpg\command", StringComparison.Ordinal)
            && (string)e.Value == $"\"{Exe}\" --convert=jpg \"%1\"");
        Assert.Contains(entries, e => e.Key.Contains(@"\.png\") && e.Key.EndsWith(@"_abrir\command", StringComparison.Ordinal)
            && (string)e.Value == $"\"{Exe}\" \"%1\"");
        // Os subitens também precisam do modelo "Player", senão somem com mais de 15 arquivos.
        var verbs = entries.Where(e => e.Name == "MUIVerb").Select(e => e.Key).ToHashSet();
        Assert.Equal(verbs, entries.Where(e => e is { Name: "MultiSelectModel", Value: "Player" }).Select(e => e.Key).ToHashSet());
    }

    [Fact]
    public void Launch_request_survives_the_trip_between_instances()
    {
        var file = Path.Combine(Path.GetTempPath(), "Relatórios do mês", "foto 1.heic");
        var other = Path.Combine(Path.GetTempPath(), "b.png");

        var convert = LaunchRequest.FromLine(LaunchRequest.FromArgs(["--tray", "--convert=jpg", file]).ToLine());
        Assert.Equal("jpg", convert.ConvertTo);
        Assert.Equal([file], convert.Files);

        var open = LaunchRequest.FromLine(LaunchRequest.FromArgs([file, other]).ToLine());
        Assert.Null(open.ConvertTo);
        Assert.Equal([file, other], open.Files);

        var show = LaunchRequest.FromLine(LaunchRequest.FromArgs([]).ToLine());
        Assert.Null(show.ConvertTo);
        Assert.Empty(show.Files);

        // Argumento vazio (atalho com "" no fim) não é arquivo: Path.GetFullPath("") derrubaria a abertura do app.
        Assert.Empty(LaunchRequest.FromArgs(["", " "]).Files);
    }
}
