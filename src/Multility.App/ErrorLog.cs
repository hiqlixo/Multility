using System;
using System.IO;

namespace Multility.App;

/// <summary>Registro local de erros inesperados (nada é enviado); limitado a ~1 MB.</summary>
internal static class ErrorLog
{
    public static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Multility", "erros.log");

    public static void Write(Exception ex)
    {
        try
        {
            var path = FilePath;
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
