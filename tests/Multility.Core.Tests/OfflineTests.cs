using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Multility.Core.External;
using Multility.Core.Media;
using Multility.Core.Security;

namespace Multility.Core.Tests;

/// <summary>
/// O app não pode ter conexão com a internet: arquivos preparados para buscar algo na rede (playlist, SVG, XML...)
/// passam pelos motores e um servidor local confere que ninguém bateu à porta.
/// </summary>
public sealed class OfflineTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("multility-offline-").FullName;
    private readonly TcpListener _server = new(IPAddress.Loopback, 0);
    private readonly List<string> _hits = [];
    private readonly string _url;

    public OfflineTests()
    {
        _server.Start();
        _url = $"http://127.0.0.1:{((IPEndPoint)_server.LocalEndpoint).Port}";
        _ = ListenAsync();
    }

    public void Dispose()
    {
        _server.Stop();
        TestFiles.DeleteDir(_dir);
    }

    private async Task ListenAsync()
    {
        try
        {
            while (true)
            {
                using var client = await _server.AcceptTcpClientAsync();
                var buffer = new byte[512];
                var n = await client.GetStream().ReadAsync(buffer);
                lock (_hits) _hits.Add(Encoding.ASCII.GetString(buffer, 0, n).Split('\r')[0]);
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or IOException or InvalidOperationException)
        {
            // Servidor encerrado no Dispose.
        }
    }

    private void AssertNoConnections()
    {
        Thread.Sleep(200); // dá tempo de a conexão ser aceita e registrada
        lock (_hits) Assert.Empty(_hits);
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    public static TheoryData<string, string> Playlists => new()
    {
        { "hls.mp4", "#EXTM3U\n#EXT-X-TARGETDURATION:5\n#EXTINF:5,\n{0}/a.ts\n#EXT-X-ENDLIST\n" },
        { "hls.ts", "#EXTM3U\n#EXT-X-TARGETDURATION:5\n#EXTINF:5,\n{0}/a.ts\n#EXT-X-ENDLIST\n" },
        { "concat.mp4", "ffconcat version 1.0\nfile '{0}/a.mp4'\n" },
        { "dash.mp4", "<?xml version=\"1.0\"?><MPD xmlns=\"urn:mpeg:dash:schema:mpd:2011\" type=\"static\" mediaPresentationDuration=\"PT5S\"><Period><AdaptationSet mimeType=\"video/mp4\"><Representation id=\"1\" bandwidth=\"1\"><BaseURL>{0}/a.mp4</BaseURL></Representation></AdaptationSet></Period></MPD>" },
    };

    [Theory]
    [MemberData(nameof(Playlists))]
    public async Task Playlist_disguised_as_video_never_reaches_the_network(string name, string content)
    {
        if (MediaConverter.LocateFfmpeg() is null) return;
        var input = Write(name, content.Replace("{0}", _url));
        await Assert.ThrowsAsync<ConversionException>(() =>
            ConversionService.ConvertAsync(input, Formats.ById("mp3"), new ConversionOptions()));
        AssertNoConnections();
    }

    /// <summary>Uma playlist também não pode puxar outro arquivo (em \\servidor\pasta isso seria tráfego de rede).</summary>
    [Fact]
    public async Task Playlist_disguised_as_video_does_not_open_other_files()
    {
        if (MediaConverter.LocateFfmpeg() is null) return;
        await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-y", "-f", "lavfi", "-i", "sine=duration=1", Path.Combine(_dir, "outro.wav")]);
        var input = Write("lista.mp4", "ffconcat version 1.0\nfile 'outro.wav'\n");
        await Assert.ThrowsAsync<ConversionException>(() =>
            ConversionService.ConvertAsync(input, Formats.ById("mp3"), new ConversionOptions()));
    }

    [Fact]
    public async Task Ffmpeg_refuses_network_addresses()
    {
        if (MediaConverter.LocateFfmpeg() is null) return;
        await Assert.ThrowsAsync<ConversionException>(() =>
            FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-i", _url + "/a.mp4", "-f", "null", "-"]));
        AssertNoConnections();
    }

    public static TheoryData<string, string> Drawings => new()
    {
        { "a.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"50\" height=\"50\"><style>@import url({0}/a.css);</style><image xlink:href=\"{0}/a.png\" width=\"50\" height=\"50\"/><image href=\"{0}/b.png\" width=\"50\" height=\"50\"/><rect width=\"9\" height=\"9\"/></svg>" },
        { "dtd.svg", "<?xml version=\"1.0\"?><!DOCTYPE svg SYSTEM \"{0}/a.dtd\" [<!ENTITY x SYSTEM \"{0}/x\">]><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"50\" height=\"50\"><text>&x;</text></svg>" },
        { "mvg.png", "push graphic-context\nviewbox 0 0 50 50\nimage over 0,0 50,50 '{0}/a.png'\npop graphic-context\n" },
        { "msl.png", "<?xml version=\"1.0\"?><image><read filename=\"{0}/a.png\"/></image>" },
        { "msl.svg", "<?xml version=\"1.0\"?><image><read filename=\"{0}/a.png\"/></image>" },
    };

    [Theory]
    [MemberData(nameof(Drawings))]
    public async Task Image_with_remote_references_never_reaches_the_network(string name, string content)
    {
        var input = Write(name, content.Replace("{0}", _url));
        try
        {
            await ConversionService.ConvertAsync(input, Formats.ById("jpg"), new ConversionOptions());
        }
        catch (ConversionException)
        {
            // Recusar o arquivo também serve; o que não pode é buscar o endereço.
        }
        AssertNoConnections();
    }

    [Theory]
    [InlineData("http")]
    [InlineData("https")]
    [InlineData("ftp")]
    [InlineData("url")]
    public void ImageMagick_refuses_network_addresses(string scheme)
    {
        Images.ImageLimits.Ensure();
        var address = scheme == "url" ? "url:" + _url + "/a.png" : _url.Replace("http", scheme) + "/a.png";
        Assert.ThrowsAny<Exception>(() => new ImageMagick.MagickImage(address));
        AssertNoConnections();
    }

    [Fact]
    public void Office_xml_with_remote_entity_never_reaches_the_network()
    {
        var path = Path.Combine(_dir, "a.docx");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var part in new[] { "[Content_Types].xml", "docProps/core.xml", "docProps/app.xml" })
            {
                using var w = new StreamWriter(zip.CreateEntry(part).Open());
                w.Write($"<?xml version=\"1.0\"?><!DOCTYPE a SYSTEM \"{_url}/a.dtd\" [<!ENTITY x SYSTEM \"{_url}/x\">]><a>&x;</a>");
            }
        }
        try { MetadataStripper.Strip(path, Path.Combine(_dir, "b.docx")); }
        catch (Exception ex) when (ex is ConversionException or System.Xml.XmlException) { }
        AssertNoConnections();
    }

    [Theory]
    [InlineData("<img alt='x' src=\"https://exemplo.com/a.png\">", true)]
    [InlineData("<IMG SRC=//exemplo.com/a.png>", true)]
    [InlineData("<link rel=\"stylesheet\" href=\"http://exemplo.com/a.css\">", true)]
    [InlineData("<style>@import 'https://exemplo.com/a.css';</style>", true)]
    [InlineData("<div style=\"background: url(https://exemplo.com/a.png)\"></div>", true)]
    [InlineData("<img src=\"raio-x.png\">", false)]
    [InlineData("<img src=\"data:image/png;base64,AAAA\">", false)]
    [InlineData("<a href=\"https://exemplo.com\">link</a>", false)]
    [InlineData("<link rel=\"canonical\" href=\"https://exemplo.com\">", false)]
    public void Detects_remote_content_in_documents(string html, bool remote) =>
        Assert.Equal(remote, Conversion.MarkupHtml.HasRemoteContent(html));

    /// <summary>O Tesseract do pacote traz a libcurl e abre endereços; o app nunca passa um, e o ambiente ainda barra.</summary>
    [Fact]
    public void External_tools_run_with_a_dead_proxy()
    {
        var psi = new System.Diagnostics.ProcessStartInfo("x");
        psi.Environment["HTTPS_PROXY"] = "http://proxy.exemplo:8080";
        psi.Environment["NO_PROXY"] = "*";
        ExternalTool.BlockNetwork(psi);
        foreach (var name in new[] { "http_proxy", "https_proxy", "all_proxy" })
            Assert.Equal(ExternalTool.DeadProxy, psi.Environment[name]);
        Assert.DoesNotContain(psi.Environment, e => e.Value == "http://proxy.exemplo:8080" || e.Key.Equals("no_proxy", StringComparison.OrdinalIgnoreCase));
    }
}
