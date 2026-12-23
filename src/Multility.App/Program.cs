using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Multility.App.Explorer;
using Multility.Core.Explorer;

namespace Multility.App;

/// <summary>
/// Entrada do programa, antes do WPF. O menu do Explorer abre um Multility.exe por arquivo selecionado: com o app já
/// aberto, esta parte só entrega o arquivo e sai, sem carregar a interface.
/// </summary>
public static class Program
{
    private const string InstanceName = "Multility.SingleInstance.v1";
    internal const string PipeName = "Multility.Pipe.v1";

    /// <summary>Ao converter vários arquivos com o app fechado, os demais esperam o primeiro terminar de abrir.</summary>
    private const int ForwardTimeoutMs = 30_000;

    [STAThread]
    public static int Main(string[] args)
    {
        // Usados pelo instalador; não abrem janela e funcionam com o app aberto.
        if (Has(args, "--register-explorer-menu")) return ExplorerMenuRegistration.TryRegister() ? 0 : 1;
        if (Has(args, "--unregister-explorer-menu")) return ExplorerMenuRegistration.TryUnregister() ? 0 : 1;

        var isDiagnostic = args.Any(a => a.StartsWith("--diag=", StringComparison.OrdinalIgnoreCase));
        using var mutex = new Mutex(initiallyOwned: true, InstanceName, out var isFirst);
        // Já existe um Multility aberto: entrega os arquivos para ele e sai.
        if (!isFirst && !isDiagnostic) return Forward(LaunchRequest.FromArgs(args)) ? 0 : 1;

        try
        {
            var app = new App();
            app.InitializeComponent();
            return app.Run();
        }
        finally
        {
            if (isFirst) mutex.ReleaseMutex();
        }
    }

    private static bool Has(string[] args, string option) => args.Any(a => a.Equals(option, StringComparison.OrdinalIgnoreCase));

    private static bool Forward(LaunchRequest request)
    {
        try
        {
            // Quem recebeu o clique foi este processo: sem isto o Windows não deixa a outra instância vir para a frente.
            if (request.ConvertTo is null) AllowSetForegroundWindow(AnyProcess);
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(ForwardTimeoutMs);
            using var writer = new StreamWriter(client);
            writer.WriteLine(request.ToLine());
            return true;
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex); // a outra instância não respondeu
            return false;
        }
    }

    private const int AnyProcess = -1; // ASFW_ANY

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
