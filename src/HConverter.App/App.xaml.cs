using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using HConverter.App.ViewModels;

namespace HConverter.App;

/// <summary>
/// Inicialização: instância única, ícone na bandeja e recebimento de arquivos pela linha de comando.
/// Uso: HConverter.exe [--tray] [arquivos...]
/// </summary>
public partial class App : Application
{
    private const string InstanceName = "HConverter.SingleInstance.v1";
    private const string PipeName = "HConverter.Pipe.v1";

    private Mutex? _mutex;
    private TrayIcon? _tray;
    private MainWindow? _window;
    private CancellationTokenSource? _pipeCts;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var startInTray = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        var files = e.Args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();

        _mutex = new Mutex(initiallyOwned: true, InstanceName, out var isFirst);
        if (!isFirst)
        {
            // Já existe um HConverter aberto: entrega os arquivos para ele e sai.
            ForwardToRunningInstance(files);
            Shutdown();
            return;
        }

        var viewModel = new MainViewModel();
        _window = new MainWindow(viewModel);
        _tray = new TrayIcon(open: () => _window.ShowAndActivate(), exit: ExitApp);

        viewModel.Completed += (_, r) =>
        {
            if (_window.IsActive) return;
            var text = r.Failed == 0
                ? $"{r.Done} arquivo(s) convertido(s)."
                : $"{r.Done} concluído(s), {r.Failed} com erro.";
            _tray.Notify("HConverter", text);
        };

        _pipeCts = new CancellationTokenSource();
        _ = ListenForOtherInstancesAsync(_pipeCts.Token);

        if (files.Length > 0) viewModel.AddPaths(files);
        if (!startInTray || files.Length > 0) _window.ShowAndActivate();
    }

    private void ExitApp()
    {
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
                    if (files.Length > 0) _window?.ViewModel.AddPaths(files);
                    _window?.ShowAndActivate();
                });
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                await Task.Delay(250, CancellationToken.None);
            }
        }
    }
}
