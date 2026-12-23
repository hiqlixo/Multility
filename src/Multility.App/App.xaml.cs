using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Multility.App.Explorer;
using Multility.App.ViewModels;
using Multility.Core.Explorer;

namespace Multility.App;

/// <summary>
/// Inicialização: ícone na bandeja e recebimento de arquivos pela linha de comando e pelas outras execuções
/// (a instância única é garantida em <see cref="Program"/>).
/// Uso: Multility.exe [--tray] [--open=id-da-ferramenta] [--convert=formato] [arquivos...]
/// </summary>
public partial class App : Application
{
    /// <summary>"Abrir no Multility" com vários arquivos chega um por vez: junta os que vierem neste intervalo.</summary>
    private static readonly TimeSpan OpenSettleTime = TimeSpan.FromMilliseconds(400);

    /// <summary>Conversão rápida mais longa que isto ganha um aviso de que está em andamento.</summary>
    private static readonly TimeSpan SlowConversion = TimeSpan.FromSeconds(4);

    private TrayIcon? _tray;
    private MainWindow? _window;
    private CancellationTokenSource? _pipeCts;
    private readonly List<string> _openPending = [];
    private DispatcherTimer? _openTimer;
    private DispatcherTimer? _slowTimer;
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
            ErrorLog.Write(ev.Exception);
            ev.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ev) => { if (ev.ExceptionObject is Exception ex) ErrorLog.Write(ex); };

        var startInTray = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        string? Arg(string key) => e.Args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))?[(key.Length + 1)..];
        var diagDir = Arg("--diag");
        if (diagDir is not null) Interop.FrameExperiment.Parse(e.Args);
        var request = LaunchRequest.FromArgs(e.Args);
        if (diagDir is null)
        {
            // Aberto pelo menu do Explorer, o app começa na pasta do arquivo e continua na bandeja: sem sair dela, o Windows
            // não deixaria apagar a pasta nem ejetar o pendrive.
            request = request with { Files = request.Files.Select(Path.GetFullPath).ToList() };
            Environment.CurrentDirectory = AppContext.BaseDirectory;
        }
        var files = request.Files;

        // Conversor: Markdown/HTML → PDF pelo WebView2 do Windows (o Core só conhece a interface).
        Multility.Core.AutoConvert.HtmlToPdf = new WebView2HtmlToPdf(Dispatcher);
        var converter = new ConverterViewModel();
        var shell = new ShellViewModel(converter);
        _window = new MainWindow(shell)
        {
            NoTint = e.Args.Contains("--no-tint"),
        };
        _tray = new TrayIcon(open: () => _window.ShowAndActivate(), openQuick: ShowQuick, exit: () =>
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

        // Conversões rápidas (menu do Explorer): a janela não abre; avisa no fim e, se demorar, no meio.
        _slowTimer = new DispatcherTimer { Interval = SlowConversion };
        _slowTimer.Tick += (_, _) =>
        {
            _slowTimer.Stop();
            if (shell.Quick.IsBusy && !IsShowingQuick) _tray.Notify("Multility", "Convertendo… Clique para acompanhar.", ShowQuick);
        };
        shell.Quick.Completed += (_, jobs) =>
        {
            _slowTimer.Stop();
            if (!IsShowingQuick && QuickConvertViewModel.Describe(jobs) is { } text) _tray.Notify("Multility", text, ShowQuick);
        };

        // Desligar/sair do Windows: a janela não pode cancelar o fechamento (ela só se esconde no "X").
        SessionEnding += (_, _) => _window.AllowClose = true;

        _pipeCts = new CancellationTokenSource();
        _ = ListenForOtherInstancesAsync(_pipeCts.Token);

        // Na captura do CI a roda fica desligada: cada execução é um processo separado e curto.
        if (diagDir is null) StartWheel(shell);

        if (diagDir is null) _ = Task.Run(ExplorerMenuRegistration.RepairIfMoved);

        if (request.ConvertTo is not null || (files.Count > 0 && diagDir is null && Arg("--open") is null)) Handle(request);
        else if (files.Count > 0) shell.HandleDrop(files);
        if (request.ConvertTo is not null && diagDir is not null) shell.OpenQuick();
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
        if (diagDir is not null || (request.ConvertTo is null && (!startInTray || files.Count > 0))) _window.ShowAndActivate();

        if (diagDir is not null)
        {
            var window = _window;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    // --run: espera a ferramenta terminar (OCR e compressão levam alguns segundos) para capturar o resultado.
                    for (var i = 0; i < 100 && shell.CurrentTool is FileToolViewModel { IsBusy: true } or ConverterViewModel { IsBusy: true } or QuickConvertViewModel { IsBusy: true }; i++)
                        await Task.Delay(500);
                    await Interop.FrameDiagnostics.RunAsync(window, diagDir, Arg("--name") ?? "diag");
                }
                finally { ExitApp(); }
            };
        }
    }

    private bool IsShowingQuick => _window is { IsActive: true } && _window.ViewModel.CurrentTool is QuickConvertViewModel;

    private void ShowQuick()
    {
        _window?.ViewModel.OpenQuick();
        _window?.ShowAndActivate();
    }

    /// <summary>Atende um pedido da linha de comando ou de outra execução: converter direto, abrir arquivos ou só mostrar a janela.</summary>
    private void Handle(LaunchRequest request)
    {
        if (_window is null) return;
        if (request.ConvertTo is { } format)
        {
            if (Multility.Core.AutoConvert.FindFormat(format) is null)
            {
                _tray?.Notify("Multility", "Esta conversão não está disponível nesta instalação.");
                return;
            }
            if (_slowTimer is { IsEnabled: false }) _slowTimer.Start();
            _ = _window.ViewModel.Quick.ConvertNow(request.Files, format);
            return;
        }
        if (request.Files.Count > 0)
        {
            _openPending.AddRange(request.Files);
            if (_openTimer is null)
            {
                _openTimer = new DispatcherTimer { Interval = OpenSettleTime };
                _openTimer.Tick += (_, _) =>
                {
                    _openTimer.Stop();
                    var files = _openPending.ToList();
                    _openPending.Clear();
                    _window?.ViewModel.HandleDrop(files);
                };
            }
            _openTimer.Stop(); // recomeça a contagem
            _openTimer.Start();
        }
        _window.ShowAndActivate();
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
        base.OnExit(e);
    }

    private async Task ListenForOtherInstancesAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(Program.PipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(ct);
                using var reader = new StreamReader(server);
                var request = LaunchRequest.FromLine(await reader.ReadLineAsync(ct));
                await Dispatcher.InvokeAsync(() => Handle(request));
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                // Qualquer falha (pipe quebrado, arquivo inválido) não pode encerrar a escuta: a próxima instância
                // só mostraria a janela se este laço continuar vivo.
                if (ex is not IOException) ErrorLog.Write(ex);
                await Task.Delay(250, CancellationToken.None);
            }
        }
    }

    private void OnUnhandledUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        ErrorLog.Write(e.Exception);
        e.Handled = true; // mantém o app aberto; o trabalho em andamento já tratou os próprios erros
        try
        {
            var text = "Algo deu errado, mas o Multility continua aberto.\n\n" + e.Exception.Message +
                       $"\n\nDetalhes em {ErrorLog.FilePath}";
            // Com a janela na bandeja não há "dona" para a mensagem (passar null lançaria outra exceção).
            if (_window is { IsVisible: true }) MessageBox.Show(_window, text, "Multility", MessageBoxButton.OK, MessageBoxImage.Warning);
            else MessageBox.Show(text, "Multility", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception)
        {
            // Sem janela para mostrar a mensagem (ex.: durante o encerramento).
        }
    }
}
