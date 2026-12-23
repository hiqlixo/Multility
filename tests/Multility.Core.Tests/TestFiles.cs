namespace Multility.Core.Tests;

/// <summary>Limpeza das pastas temporárias dos testes.</summary>
internal static class TestFiles
{
    /// <summary>Alguns testes usam o Magick.NET direto: a política de rede do app precisa entrar antes do primeiro uso.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void ConfigureMagick() => Images.ImageLimits.Ensure();

    /// <summary>
    /// Apaga a pasta do teste. No Windows do CI o antivírus às vezes ainda está lendo um arquivo recém-gravado
    /// ("being used by another process"): tenta de novo por até 2 s e, se não der, deixa a pasta no %TEMP%.
    /// Os testes que exigem "nada sobrou" conferem isso com asserções próprias, não aqui.
    /// </summary>
    public static void DeleteDir(string dir)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }
}
