using Xunit;

namespace Multility.Core.Tests;

public class WheelTests
{
    private static List<string> Ids(params string[] names)
    {
        var dir = Directory.CreateTempSubdirectory("roda").FullName;
        try
        {
            foreach (var n in names) File.WriteAllText(Path.Combine(dir, n), "x");
            return WheelMenu.For(names.Select(n => Path.Combine(dir, n))).Options.Select(o => o.FormatId).ToList();
        }
        finally { TestFiles.DeleteDir(dir); }
    }

    [Fact]
    public void Imagem_NaoOfereceOProprioFormato()
    {
        Assert.Equal(["png", "webp", "pdf", "avif", "tiff", "ico", "gif"], Ids("foto.jpeg"));
        Assert.Equal(["jpg", "png", "webp", "pdf", "avif", "tiff", "ico"], Ids("foto.heic"));
        // Com formatos misturados, os dois continuam úteis.
        Assert.Equal(["jpg", "png"], Ids("a.jpg", "b.png").Take(2));
    }

    [Fact]
    public void Video_MantemMp4_ParaTrocarOCodec() => Assert.Equal("mp4", Ids("aula.mp4")[0]);

    [Fact]
    public void TiposMisturados_SoOferecemOQueServeParaTodos()
    {
        Assert.Equal(["mp3", "wav", "m4a", "flac"], Ids("aula.mkv", "voz.ogg"));
        Assert.Equal(["jpg", "png"], Ids("foto.heic", "laudo.pdf"));
        Assert.Empty(Ids("foto.heic", "voz.ogg"));
    }

    [Fact]
    public void NaoSuportado_FicaSemFormatos()
    {
        Assert.Empty(Ids("planilha.xlsx"));
        Assert.Equal(["png", "webp"], Ids("foto.jpg", "planilha.xlsx").Take(2)); // o resto do lote ainda converte
    }

    [Fact]
    public void Pasta_EntraComOsArquivosConvertiveis()
    {
        var dir = Directory.CreateTempSubdirectory("roda").FullName;
        try
        {
            foreach (var n in new[] { "a.png", "b.png", "leia.xyz" }) File.WriteAllText(Path.Combine(dir, n), "x");
            var menu = WheelMenu.For([dir]);
            Assert.Equal(2, menu.Files.Count);
            Assert.Equal("2 imagens", menu.Title);
        }
        finally { TestFiles.DeleteDir(dir); }
    }

    [Fact]
    public void TodasAsFatias_SaoConversoesValidas_ComNomeCurto()
    {
        foreach (var name in new[] { "a.heic", "a.mkv", "a.ogg", "a.pdf", "a.srt", "a.csv", "a.txt", "a.md" })
        {
            var dir = Directory.CreateTempSubdirectory("roda").FullName;
            try
            {
                var path = Path.Combine(dir, name);
                File.WriteAllText(path, "x");
                var options = WheelMenu.For([path]).Options;
                Assert.InRange(options.Count, 1, WheelMenu.MaxOptions);
                foreach (var o in options)
                {
                    Assert.True(AutoConvert.CanConvert(AutoConvert.Detect(path), AutoConvert.FindFormat(o.FormatId)!), $"{name} → {o.FormatId}");
                    Assert.InRange(o.Label.Length, 1, 6);
                    Assert.NotEqual("Converter", o.Hint); // toda fatia diz para que serve
                }
            }
            finally { TestFiles.DeleteDir(dir); }
        }
    }

    [Fact]
    public void NomeComprido_MantemAExtensao()
    {
        Assert.Equal("foto.png", WheelMenu.ShortName("foto.png", 16));
        var name = WheelMenu.ShortName("WhatsApp Image 2026-12-22 at 10.32.45.jpeg", 16);
        Assert.InRange(name.Length, 10, 16);
        Assert.EndsWith(".jpeg", name);
        Assert.StartsWith("Whats", name);
    }

    [Theory]
    [InlineData(0, -100, 0)]   // topo
    [InlineData(100, 0, 2)]    // direita
    [InlineData(0, 100, 4)]    // baixo
    [InlineData(-100, 0, 6)]   // esquerda
    [InlineData(-5, -100, 0)]  // um pouco à esquerda do topo ainda é a primeira
    [InlineData(10, 10, -1)]   // miolo
    [InlineData(200, 0, -1)]   // fora
    public void Fatia_PeloAngulo(double dx, double dy, int expected) =>
        Assert.Equal(expected, WheelGeometry.SliceAt(dx, dy, 8, 50, 150));

    [Fact]
    public void Gesto_AbreSoComATeclaTocadaDuranteOArrasto()
    {
        var g = new DragKeyGesture();
        Assert.Equal(DragKeyAction.None, g.Update(false, true, 0, 0));   // tecla sozinha
        Assert.Equal(DragKeyAction.None, g.Update(true, true, 0, 0));    // Shift+clique
        Assert.Equal(DragKeyAction.None, g.Update(true, true, 50, 0));   // arrasta com a tecla já apertada
        Assert.Equal(DragKeyAction.None, g.Update(true, false, 60, 0));
        Assert.Equal(DragKeyAction.Open, g.Update(true, true, 70, 0));
        Assert.Equal(DragKeyAction.None, g.Update(true, true, 80, 0));   // segurar não repete
        Assert.Equal(DragKeyAction.None, g.Update(true, false, 90, 0));  // soltar a tecla mantém aberta
        Assert.Equal(DragKeyAction.Released, g.Update(false, false, 90, 0));
        Assert.Equal(DragKeyAction.None, g.Update(false, false, 90, 0));
    }

    [Fact]
    public void Gesto_SegundoToqueFecha_ECliqueParadoNaoAbre()
    {
        var g = new DragKeyGesture();
        g.Update(true, false, 0, 0);
        Assert.Equal(DragKeyAction.None, g.Update(true, true, 2, 2)); // sem arrastar
        g.Update(true, false, 40, 0);
        Assert.Equal(DragKeyAction.Open, g.Update(true, true, 40, 0));
        g.Update(true, false, 40, 0);
        Assert.Equal(DragKeyAction.Close, g.Update(true, true, 40, 0));
        g.Update(true, false, 40, 0);
        Assert.Equal(DragKeyAction.Open, g.Update(true, true, 40, 0));
        g.Dismissed();
        g.Update(true, false, 40, 0);
        Assert.Equal(DragKeyAction.Open, g.Update(true, true, 40, 0));
    }

    [Fact]
    public void Preferencia_TeclaInvalidaVoltaAoShift()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            File.WriteAllText(path, """{ "WheelKey": "f13" }""");
            Assert.Equal("shift", UserPrefs.Load(path).WheelKey);
            new UserPrefs { WheelKey = "off" }.Save(path);
            Assert.Equal("off", UserPrefs.Load(path).WheelKey);
        }
        finally { File.Delete(path); }
    }
}
