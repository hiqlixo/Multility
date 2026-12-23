using System;
using System.Diagnostics;
using System.IO;

namespace Multility.App;

internal static class ExplorerWindow
{
    /// <summary>Abre a pasta no Explorador de Arquivos com o arquivo selecionado. false = o arquivo sumiu ou o Explorer não abriu.</summary>
    public static bool Reveal(string? path)
    {
        if (!File.Exists(path)) return false;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false; // sem Explorador de Arquivos
        }
    }
}
