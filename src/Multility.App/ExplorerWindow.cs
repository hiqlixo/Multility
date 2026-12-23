using System;
using System.Diagnostics;
using System.IO;

namespace Multility.App;

internal static class ExplorerWindow
{
    /// <summary>Abre a pasta no Explorador de Arquivos com o arquivo selecionado.</summary>
    public static void Reveal(string? path)
    {
        if (!File.Exists(path)) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Sem Explorador de Arquivos: nada a mostrar.
        }
    }
}
