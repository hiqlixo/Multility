using System.Linq;
using Multility.Core;
using Multility.Core.Tools;

namespace Multility.Core.Tests;

public class FileKindsTests
{
    [Theory]
    [InlineData("laudo.PDF", FileKind.Pdf)]
    [InlineData("foto.heic", FileKind.Image)]
    [InlineData("eco.mov", FileKind.Video)]
    [InlineData("ditado.m4a", FileKind.Audio)]
    [InlineData("notas.md", FileKind.Text)]
    [InlineData("tabela.csv", FileKind.Data)]
    [InlineData("pacote.zip", FileKind.Archive)]
    [InlineData("programa.exe", FileKind.Other)]
    public void Detects_kind(string path, FileKind expected) => Assert.Equal(expected, FileKinds.Detect(path));
}

public class ToolCatalogTests
{
    [Fact]
    public void Ids_are_unique_and_categories_exist()
    {
        Assert.Equal(ToolCatalog.All.Count, ToolCatalog.All.Select(t => t.Id).Distinct().Count());
        Assert.All(ToolCatalog.All, t => Assert.Contains(ToolCatalog.Categories, c => c.Id == t.CategoryId));
    }

    [Fact]
    public void Search_ignores_accents_and_case()
    {
        var results = ToolCatalog.Search("AUDIO");
        Assert.Contains(results, t => t.Id == "convert-media");
        Assert.Contains(results, t => t.Id == "extract-audio");
    }

    [Fact]
    public void Search_ranks_name_prefix_first()
    {
        var results = ToolCatalog.Search("compr");
        Assert.StartsWith("Comprimir", results[0].Name);
    }

    [Fact]
    public void Search_finds_by_keyword()
    {
        Assert.Equal("anonymize-text", ToolCatalog.Search("lgpd")[0].Id);
    }

    [Fact]
    public void V1_scope_has_43_tools_and_nothing_clinical()
    {
        Assert.Equal(43, ToolCatalog.All.Count);
        Assert.DoesNotContain(ToolCatalog.All, t => t.Id.Contains("clinical"));
        Assert.Empty(ToolCatalog.Search("glicose"));
    }

    [Fact]
    public void Empty_search_lists_available_tools_first()
    {
        var results = ToolCatalog.Search("", max: 50);
        var firstUnavailable = results.ToList().FindIndex(t => !t.IsAvailable);
        if (firstUnavailable < 0) return; // todas disponíveis
        Assert.True(firstUnavailable > 0);
        Assert.All(results.Skip(firstUnavailable), t => Assert.False(t.IsAvailable));
    }

    [Fact]
    public void All_v1_tools_are_available()
    {
        Assert.Equal(43, ToolCatalog.All.Count);
        Assert.All(ToolCatalog.All, t => Assert.True(t.IsAvailable, t.Id));
    }

    [Fact]
    public void Suggestions_match_dropped_kinds()
    {
        var forVideo = ToolCatalog.SuggestFor([FileKind.Video]);
        // O Conversor vem primeiro quando há arquivo convertível; depois as ferramentas do tipo.
        Assert.Equal(["converter", "convert-media"], forVideo.Take(2).Select(t => t.Id));
        Assert.Contains(forVideo, t => t.Id == "extract-audio");
        Assert.DoesNotContain(forVideo, t => t.Id == "convert-image");

        var mixed = ToolCatalog.SuggestFor([FileKind.Image, FileKind.Pdf]);
        Assert.All(mixed, t => Assert.True(t.AcceptsKind(FileKind.Image) && t.AcceptsKind(FileKind.Pdf)));
        // Qualquer arquivo aceita o hash; tipos desconhecidos não sugerem mais nada.
        Assert.Equal(["file-hash"], ToolCatalog.SuggestFor([FileKind.Other]).Select(t => t.Id));
    }
}

public class UserPrefsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mlt-prefs-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Toggle_and_recents_roundtrip()
    {
        var path = Path.Combine(_dir, "sub", "prefs.json");
        var prefs = new UserPrefs { Favorites = [] };
        Assert.True(prefs.ToggleFavorite("ocr-pdf"));
        for (var i = 0; i < 10; i++) prefs.Touch($"t{i}");
        prefs.Touch("t5");
        prefs.Save(path);

        var loaded = UserPrefs.Load(path);
        Assert.Equal(["ocr-pdf"], loaded.Favorites);
        Assert.Equal(UserPrefs.MaxRecents, loaded.Recents.Count);
        Assert.Equal("t5", loaded.Recents[0]);
        Assert.False(loaded.ToggleFavorite("ocr-pdf"));
    }

    [Fact]
    public void Corrupt_file_falls_back_to_defaults()
    {
        var path = Path.Combine(_dir, "prefs.json");
        File.WriteAllText(path, "{ não é json");
        var prefs = UserPrefs.Load(path);
        Assert.NotEmpty(prefs.Favorites);
    }
}

public class FriendlyErrorsTests
{
    [Fact]
    public void Conversion_message_is_kept() =>
        Assert.Equal("Senha errada.", FriendlyErrors.Describe(new ConversionException("Senha errada.")));

    [Fact]
    public void File_errors_are_in_portuguese()
    {
        Assert.Contains("laudo.pdf", FriendlyErrors.Describe(new FileNotFoundException("x", @"C:\a\laudo.pdf")));
        Assert.Contains("somente leitura", FriendlyErrors.Describe(new UnauthorizedAccessException("Access denied")));
        Assert.Contains("outro programa",
            FriendlyErrors.Describe(new IOException("used by another process", unchecked((int)0x80070020))));
        Assert.Contains("espaço", FriendlyErrors.Describe(new IOException("disk full", unchecked((int)0x80070070))));
        Assert.StartsWith("Erro inesperado", FriendlyErrors.Describe(new InvalidOperationException("x")));
    }
}

public class InputFilesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mlt-input-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Touch(string relative)
    {
        var path = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void Expands_folders_filters_and_skips_missing_and_duplicates()
    {
        var loose = Touch("solto.txt");
        var a = Touch(Path.Combine("pasta", "b.pdf"));
        var b = Touch(Path.Combine("pasta", "sub", "a ção.pdf"));
        Touch(Path.Combine("pasta", "ignorar.exe"));

        var (files, truncated) = InputFiles.Expand(
            [loose, Path.Combine(_dir, "nao-existe.pdf"), Path.Combine(_dir, "pasta"), loose],
            f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase), StringComparer.Ordinal);

        Assert.False(truncated);
        Assert.Equal(3, files.Count);
        Assert.Equal(loose, files[0]);
        Assert.Contains(a, files);
        Assert.Contains(b, files);
    }

    [Fact]
    public void Stops_at_the_limit()
    {
        for (var i = 0; i < 5; i++) Touch(Path.Combine("muitos", $"{i}.txt"));
        var (files, truncated) = InputFiles.Expand([Path.Combine(_dir, "muitos")], max: 3);
        Assert.True(truncated);
        Assert.Equal(3, files.Count);
    }
}

public class ShellRulesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mlt-shell-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Default_favorites_exist_in_the_catalog()
    {
        Assert.All(new UserPrefs().Favorites, id => Assert.NotNull(ToolCatalog.ById(id)));
    }

    [Fact]
    public void Prefs_drop_nulls_duplicates_and_unknown_tools()
    {
        var path = Path.Combine(_dir, "prefs.json");
        File.WriteAllText(path, """{ "Favorites": ["ocr-pdf", null, "ocr-pdf", "clinical-units"], "Recents": null }""");
        var prefs = UserPrefs.Load(path);
        Assert.Equal(["ocr-pdf", "clinical-units"], prefs.Favorites);
        Assert.Empty(prefs.Recents);

        prefs.RemoveUnknown(id => ToolCatalog.ById(id) is not null);
        Assert.Equal(["ocr-pdf"], prefs.Favorites);
    }

    [Theory]
    [InlineData("pdf juntar", "merge-pdf")]
    [InlineData("vídeo comprimir", "compress-video")]
    public void Search_accepts_words_in_any_order(string query, string expected) =>
        Assert.Equal(expected, ToolCatalog.Search(query)[0].Id);

    [Fact]
    public void Search_with_several_words_keeps_only_tools_matching_all()
    {
        var ids = ToolCatalog.Search("SENHA pdf").Select(t => t.Id).ToList();
        Assert.Contains("protect-pdf", ids);
        Assert.Contains("unlock-pdf", ids);
        Assert.DoesNotContain("password", ids);
    }

    [Fact]
    public void Search_with_unrelated_words_finds_nothing() => Assert.Empty(ToolCatalog.Search("pdf glicose"));
}

public class ExternalToolTests
{
    [Fact]
    public void Locate_prefers_the_environment_variable()
    {
        var file = Path.GetTempFileName();
        try
        {
            Environment.SetEnvironmentVariable("MULTILITY_TESTE_LOCATE", file);
            Assert.Equal(file, External.ExternalTool.Locate("MULTILITY_TESTE_LOCATE", "nada", "nao-existe.exe"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("MULTILITY_TESTE_LOCATE", null);
            File.Delete(file);
        }
    }

    [Fact]
    public void App_directories_include_the_assembly_folder()
    {
        var dirs = External.ExternalTool.AppDirectories();
        Assert.Contains(dirs, d => string.Equals(Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Callback_errors_do_not_crash_and_output_is_utf8()
    {
        if (OperatingSystem.IsWindows()) return; // usa /bin/sh
        var r = await External.ExternalTool.RunAsync("/bin/sh", ["-c", "printf 'ação\\nlinha 2\\n'"],
            options: new External.ExternalTool.RunOptions { OnLine = _ => throw new InvalidOperationException("falha no progresso") });
        Assert.Equal(0, r.ExitCode);
        Assert.StartsWith("ação", r.Output);
    }

    [Fact]
    public async Task Cancel_kills_the_process()
    {
        if (OperatingSystem.IsWindows()) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => External.ExternalTool.RunAsync("/bin/sh", ["-c", "sleep 30"], cts.Token));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10));
    }
}
