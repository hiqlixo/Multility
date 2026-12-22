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
    public void V1_scope_has_42_tools_and_nothing_clinical()
    {
        Assert.Equal(42, ToolCatalog.All.Count);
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
        Assert.Equal(42, ToolCatalog.All.Count);
        Assert.All(ToolCatalog.All, t => Assert.True(t.IsAvailable, t.Id));
    }

    [Fact]
    public void Suggestions_match_dropped_kinds()
    {
        var forVideo = ToolCatalog.SuggestFor([FileKind.Video]);
        Assert.Equal("convert-media", forVideo[0].Id);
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
