using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Multility.App.ViewModels;

namespace Multility.App;

/// <summary>
/// Inicialização: instância única, ícone na bandeja e recebimento de arquivos pela linha de comando.
/// Uso: Multility.exe [--tray] [--open=id-da-ferramenta] [arquivos...]
/// </summary>
public partial class App : Application
{
    private const string InstanceName = "Multility.SingleInstance.v1";
    private const string PipeName = "Multility.Pipe.v1";

    private Mutex? _mutex;
    private TrayIcon? _tray;
    private MainWindow? _window;
    private CancellationTokenSource? _pipeCts;
    private Wheel.WheelController? _wheel;
    private readonly Wheel.WheelConversions _wheelConversions = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        // Números, datas e ordenação sempre em português do Brasil, mesmo em Windows em inglês.
        var ptBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = ptBr;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = ptBr;
        System.Threading.Thread.CurrentThread.CurrentCulture = ptBr;
        System.Threading.Thread.CurrentThread.CurrentUICulture = ptBr;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage(ptBr.IetfLanguageTag)));
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledUiException;
        TaskScheduler.UnobservedTaskException += (_, ev) =>
        {
            LogError(ev.Exception);
            ev.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ev) => { if (ev.ExceptionObject is Exception ex) LogError(ex); };

        var startInTray = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        string? Arg(string key) => e.Args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))?[(key.Length + 1)..];
        var diagDir = Arg("--diag");
        if (diagDir is not null) Interop.FrameExperiment.Parse(e.Args);
        var files = e.Args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();

        _mutex = new Mutex(initiallyOwned: true, InstanceName, out var isFirst);
        if (!isFirst && diagDir is null)
        {
            // Já existe um Multility aberto: entrega os arquivos para ele e sai.
            ForwardToRunningInstance(files);
            Shutdown();
            return;
        }

        // Conversor: Markdown/HTML → PDF pelo WebView2 do Windows (o Core só conhece a interface).
        Multility.Core.AutoConvert.HtmlToPdf = new WebView2HtmlToPdf(Dispatcher);
        var converter = new ConverterViewModel();
        var shell = new ShellViewModel(converter);
        _window = new MainWindow(shell)
        {
            NoTint = e.Args.Contains("--no-tint"),
        };
        _tray = new TrayIcon(open: () => _window.ShowAndActivate(), exit: () =>
        {
            if (shell.IsAnyBusy || _wheelConversions.IsBusy)
            {
                _window.ShowAndActivate();
                var answer = MessageBox.Show(_window, "Ainda há arquivos sendo processados. Sair mesmo assim? O trabalho em andamento será interrompido.",
                    "Multility", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                if (answer != MessageBoxResult.Yes) return;
            }
            ExitApp();
        }, shell.Prefs.WheelKey, key =>
        {
            shell.SetWheelKey(key);
            _wheel?.SetKey(key);
        });

        converter.Completed += (_, r) =>
        {
            if (_window.IsActive) return;
            var text = r.Failed == 0
                ? $"{r.Done} arquivo(s) convertido(s)."
                : $"{r.Done} concluído(s), {r.Failed} com erro.";
            _tray.Notify("Multility", text);
        };
        EventHandler<(int Done, int Failed)> notify = (_, r) =>
        {
            // Cancelado (nada feito, nada falhou): sem aviso.
            if (_window.IsActive || (r.Done == 0 && r.Failed == 0)) return;
            _tray.Notify("Multility", r.Failed == 0 ? "Pronto." : $"{r.Done} concluído(s), {r.Failed} com erro.");
        };
        shell.Pdf.Completed += notify;
        shell.Images.Completed += notify;
        shell.Media.Completed += notify;
        shell.Metadata.Completed += notify;
        shell.Ocr.Completed += notify;

        // Desligar/sair do Windows: a janela não pode cancelar o fechamento (ela só se esconde no "X").
        SessionEnding += (_, _) => _window.AllowClose = true;

        _pipeCts = new CancellationTokenSource();
        _ = ListenForOtherInstancesAsync(_pipeCts.Token);

        // Na captura do CI a roda fica desligada: cada execução é um processo separado e curto.
        if (diagDir is null) StartWheel(shell);

        if (files.Length > 0) shell.HandleDrop(files);
        // Diagnóstico/captura: --open=<id da ferramenta> abre a ferramenta já com os arquivos passados.
        if (Arg("--open") is { } toolId && Multility.Core.Tools.ToolCatalog.ById(toolId) is { } tool)
        {
            shell.OpenTool(tool);
            // --run (só no diagnóstico): executa a ferramenta, para a captura mostrar o resultado e o CI conferir os arquivos.
            if (diagDir is not null && shell.CurrentTool is FileToolViewModel fileTool)
            {
                if (fileTool is PdfToolViewModel pdf && Arg("--password") is { } password) pdf.Password = pdf.PasswordConfirm = password;
                if (fileTool is ImageToolViewModel img && Arg("--text") is { } text) img.WatermarkText = text;
                if (fileTool is MediaToolViewModel media)
                {
                    if (Arg("--start") is { } start) media.TrimStartText = media.GifStartText = start;
                    if (Arg("--end") is { } end) media.TrimEndText = end;
                }
                if (e.Args.Contains("--run")) fileTool.RunCommand.Execute(null);
            }
            // Utilidades (painéis): --text= preenche a entrada, --mode= escolhe aba/categoria, --run grava (calculadora).
            // Conversor: --mode=webp ou por tipo (--mode=image:webp,video:mp3,pdf:png) e --run converte.
            if (diagDir is not null && shell.CurrentTool is IDiagnosticInput diagInput)
                diagInput.ApplyDiagnostic(Arg("--text"), Arg("--mode"), e.Args.Contains("--run"));
        }
        if (!startInTray || files.Length > 0) _window.ShowAndActivate();

        if (diagDir is not null)
        {
            var window = _window;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    // --run: espera a ferramenta terminar (OCR e compressão levam alguns segundos) para capturar o resultado.
                    for (var i = 0; i < 100 && shell.CurrentTool is FileToolViewModel { IsBusy: true } or ConverterViewModel { IsBusy: true }; i++)
                        await Task.Delay(500);
                    await Interop.FrameDiagnostics.RunAsync(window, diagDir, Arg("--name") ?? "diag");
                }
                finally { ExitApp(); }
            };
        }
    }

    /// <summary>Roda de formatos ao arrastar arquivos em qualquer lugar do Windows (com o app aberto ou na bandeja).</summary>
    private void StartWheel(ShellViewModel shell)
    {
        _wheel = new Wheel.WheelController();
        _wheel.MoreChosen += (_, paths) =>
        {
            shell.SuggestFor(paths);
            _window?.ShowAndActivate();
        };
        _wheel.FormatChosen += async (_, choice) => await _wheelConversions.RunAsync(shell.Converter, choice.Files, choice.Option);
        // Roda aberta sobre a própria janela: o arrasto termina na roda, e a janela não recebe o aviso para tirar o véu.
        _wheel.Closed += (_, _) => _window?.HideDragOverlay();
        _wheel.SetKey(shell.Prefs.WheelKey);
    }

    private void ExitApp()
    {
        // Editor Markdown com arquivo alterado: pergunta se salva antes de sair (Cancelar mantém o app aberto).
        if (_window?.ViewModel.Markdown.ConfirmDiscardChanges() == false) return;
        if (_window is not null)
        {
            _window.AllowClose = true;
            _window.Close();
        }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _pipeCts?.Cancel();
        _wheel?.Dispose();
        _tray?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch (ApplicationException) { /* não era o dono */ }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private static void ForwardToRunningInstance(string[] files)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(2000);
            using var writer = new StreamWriter(client);
            // Linha vazia = só mostrar a janela.
            writer.WriteLine(string.Join("\t", files.Select(Path.GetFullPath)));
        }
        catch (Exception)
        {
            // A outra instância não respondeu; nada a fazer.
        }
    }

    private async Task ListenForOtherInstancesAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(ct);
                using var reader = new StreamReader(server);
                var line = await reader.ReadLineAsync(ct) ?? "";
                var files = line.Split('\t', StringSplitOptions.RemoveEmptyEntries);

                await Dispatcher.InvokeAsync(() =>
                {
                    if (files.Length > 0) _window?.ViewModel.HandleDrop(files);
                    _window?.ShowAndActivate();
                });
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                // Qualquer falha (pipe quebrado, arquivo inválido) não pode encerrar a escuta: a próxima instância
                // só mostraria a janela se este laço continuar vivo.
                if (ex is not IOException) LogError(ex);
                await Task.Delay(250, CancellationToken.None);
            }
        }
    }

    private void OnUnhandledUiException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        LogError(e.Exception);
        e.Handled = true; // mantém o app aberto; o trabalho em andamento já tratou os próprios erros
        try
        {
            MessageBox.Show(_window is { IsVisible: true } ? _window : null!,
                "Algo deu errado, mas o Multility continua aberto.\n\n" + e.Exception.Message +
                $"\n\nDetalhes em {ErrorLogPath}", "Multility", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception)
        {
            // Sem janela para mostrar a mensagem (ex.: durante o encerramento).
        }
    }

    private static string ErrorLogPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Multility", "erros.log");

    /// <summary>Registro local de erros inesperados (nada é enviado); limitado a ~1 MB.</summary>
    private static void LogError(Exception ex)
    {
        try
        {
            var path = ErrorLogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Delete(path);
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch (Exception)
        {
            // Registrar o erro não pode causar outro.
        }
    }
}
