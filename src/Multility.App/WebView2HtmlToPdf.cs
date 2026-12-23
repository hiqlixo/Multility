using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Multility.Core;
using Multility.Core.Conversion;

namespace Multility.App;

/// <summary>
/// HTML → PDF com o WebView2 do Windows (o mesmo motor do Edge; o runtime já vem no Windows 11), sem janela visível:
/// o WebView2 fica preso a uma janela oculta, abre a página e imprime com <c>PrintToPdfAsync</c> (A4, margens de 15 mm,
/// fundos impressos). Tudo roda na thread da interface; uma conversão por vez.
/// <para>
/// A página é gravada num .html temporário e aberta por um host virtual (sem o limite de 2 MB do NavigateToString);
/// a pasta do arquivo original é servida em <see cref="MarkupHtml.BaseHost"/>, para imagens e links relativos funcionarem.
/// </para>
/// <para>
/// Sem internet: o documento pode citar imagens, estilos e scripts remotos, e o próprio Edge tem serviços que falam com a
/// Microsoft. Três barreiras: <see cref="OfflineArguments"/> tira a rede do navegador (sem DNS, proxy morto),
/// <c>WebResourceRequested</c> recusa todo endereço que não seja uma das duas pastas locais, e os scripts do documento não
/// rodam: o WebRTC sai por UDP, que não passa por nenhuma das outras duas (visto na auditoria do CI).
/// </para>
/// </summary>
public sealed class WebView2HtmlToPdf : IHtmlToPdf
{
    private const string PageHost = "multility-page.example";
    private const string PageName = "pagina.html";
    /// <summary>
    /// Argumentos do Chromium que deixam o WebView2 sem rede. Os hosts virtuais não passam por DNS nem proxy, então seguem
    /// funcionando. <c>&lt;-loopback&gt;</c>: nem os endereços da própria máquina escapam do proxy morto.
    /// </summary>
    private static readonly string OfflineArguments = string.Join(' ',
        "--proxy-server=" + Multility.Core.External.ExternalTool.DeadProxy,
        "--proxy-bypass-list=<-loopback>",
        "--host-resolver-rules=\"MAP * ~NOTFOUND\"",
        "--force-webrtc-ip-handling-policy=disable_non_proxied_udp",
        "--dns-prefetch-disable",
        "--disable-background-networking",
        "--disable-component-update",
        "--disable-domain-reliability",
        "--disable-sync",
        "--no-pings",
        "--no-first-run");

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(45);

    // A4 e margens em polegadas (é a unidade do WebView2): 210 × 297 mm, 15 mm.
    private const double A4Width = 210 / 25.4;
    private const double A4Height = 297 / 25.4;
    private const double Margin = 15 / 25.4;

    private readonly Dispatcher _dispatcher;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lazy<string?> _unavailable = new(CheckRuntime);
    private CoreWebView2Environment? _environment;
    private HwndSource? _host;

    public WebView2HtmlToPdf(Dispatcher dispatcher) => _dispatcher = dispatcher;

    public static string UserDataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Multility", "WebView2");

    public string? UnavailableReason => _unavailable.Value;

    private static string? CheckRuntime()
    {
        const string missing = "falta o WebView2 Runtime da Microsoft (já vem no Windows 11; no Windows 10, instale-o pelo site da Microsoft e abra o Multility de novo).";
        try
        {
            return string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()) ? missing : null;
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return missing;
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or COMException or FileNotFoundException)
        {
            return "não foi possível carregar o WebView2 (" + ex.Message + ").";
        }
    }

    public async Task ConvertAsync(string html, string baseDir, string outputPdf, CancellationToken ct)
    {
        if (UnavailableReason is { } reason) throw new ConversionException("Não dá para gerar PDF: " + reason);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        var work = Directory.CreateTempSubdirectory("multility-html-");
        try
        {
            // BOM: o navegador lê como UTF-8 mesmo que o HTML do usuário declare outro charset (o texto já foi decodificado).
            await File.WriteAllTextAsync(Path.Combine(work.FullName, PageName), html, new UTF8Encoding(true), ct).ConfigureAwait(false);

            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(Limit);
            try
            {
                await _dispatcher.InvokeAsync(() => PrintAsync(work.FullName, baseDir, outputPdf, limit.Token)).Task.Unwrap()
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new ConversionException(
                    $"O WebView2 não respondeu em {Limit.TotalSeconds:0} segundos. Tente de novo; se continuar, reinicie o Multility.");
            }
        }
        finally
        {
            _gate.Release();
            try { work.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Roda na thread da interface (o WebView2 exige).</summary>
    private async Task PrintAsync(string pageDir, string baseDir, string outputPdf, CancellationToken ct)
    {
        CoreWebView2Controller controller;
        try
        {
            _environment ??= await CoreWebView2Environment.CreateAsync(null, UserDataFolder,
                new CoreWebView2EnvironmentOptions(OfflineArguments)
                {
                    IsCustomCrashReportingEnabled = true, // relatório de falha fica no disco, não vai para a Microsoft
                }).WaitAsync(ct);
            _host ??= CreateHiddenWindow();
            controller = await _environment.CreateCoreWebView2ControllerAsync(_host.Handle).WaitAsync(ct);
        }
        catch (Exception ex) when (ex is COMException or WebView2RuntimeNotFoundException or InvalidOperationException
                                       or UnauthorizedAccessException or IOException)
        {
            throw new ConversionException("Não foi possível iniciar o WebView2: " + ex.Message, ex);
        }

        try
        {
            controller.Bounds = new System.Drawing.Rectangle(0, 0, 900, 1270);
            controller.IsVisible = true;
            var web = controller.CoreWebView2;
            var settings = web.Settings;
            settings.IsScriptEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDefaultScriptDialogsEnabled = false; // alert() no HTML do usuário não pode travar a conversão
            settings.AreHostObjectsAllowed = false;
            settings.IsWebMessageEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsReputationCheckingRequired = false; // SmartScreen consulta a Microsoft a cada página
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            web.WebResourceRequested += (_, e) =>
            {
                if (!IsLocal(e.Request.Uri)) e.Response = _environment.CreateWebResourceResponse(null, 403, "Sem internet", "");
            };
            web.SetVirtualHostNameToFolderMapping(PageHost, pageDir, CoreWebView2HostResourceAccessKind.Allow);
            web.SetVirtualHostNameToFolderMapping(MarkupHtml.BaseHost, baseDir, CoreWebView2HostResourceAccessKind.Allow);
            web.NewWindowRequested += (_, e) => e.Handled = true;
            var first = true;
            // Só a página do documento: redirecionamentos e links abertos por script ficam de fora.
            web.NavigationStarting += (_, e) =>
            {
                if (!first) e.Cancel = true;
                first = false;
            };
            var loaded = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
            web.NavigationCompleted += (_, e) => loaded.TrySetResult(e);

            web.Navigate($"https://{PageHost}/{PageName}");
            var navigation = await loaded.Task.WaitAsync(ct);
            if (!navigation.IsSuccess)
            {
                throw new ConversionException($"O WebView2 não conseguiu abrir o documento ({navigation.WebErrorStatus}).");
            }

            var print = _environment.CreatePrintSettings();
            print.Orientation = CoreWebView2PrintOrientation.Portrait;
            print.PageWidth = A4Width;
            print.PageHeight = A4Height;
            print.MarginTop = print.MarginBottom = print.MarginLeft = print.MarginRight = Margin;
            print.ShouldPrintBackgrounds = true;
            print.ShouldPrintHeaderAndFooter = false;
            print.ScaleFactor = 1;
            if (!await web.PrintToPdfAsync(outputPdf, print).WaitAsync(ct))
            {
                throw new ConversionException("O WebView2 não conseguiu gerar o PDF.");
            }
        }
        catch (COMException ex)
        {
            throw new ConversionException("O WebView2 falhou ao gerar o PDF: " + ex.Message, ex);
        }
        finally
        {
            controller.Close();
        }
    }

    /// <summary>As duas pastas locais e o que já está dentro do documento (data:, blob:); o resto seria rede.</summary>
    private static bool IsLocal(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && (uri.Scheme is "data" or "blob" or "about" || (uri.Scheme == "https" && uri.Host is PageHost or MarkupHtml.BaseHost));

    /// <summary>Janela nativa que nunca aparece (sem WS_VISIBLE, fora da tela, sem botão na barra de tarefas).</summary>
    private static HwndSource CreateHiddenWindow()
    {
        const int wsPopup = unchecked((int)0x80000000);
        const int wsExToolWindow = 0x00000080;
        const int wsExNoActivate = 0x08000000;
        return new HwndSource(new HwndSourceParameters("Multility PDF")
        {
            WindowStyle = wsPopup,
            ExtendedWindowStyle = wsExToolWindow | wsExNoActivate,
            PositionX = -32000,
            PositionY = -32000,
            Width = 900,
            Height = 1270,
        });
    }
}
