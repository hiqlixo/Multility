namespace Multility.Core;

/// <summary>Traduz exceções comuns de arquivo para mensagens curtas em português, para mostrar ao usuário.</summary>
public static class FriendlyErrors
{
    // HRESULTs de E/S do Windows (0x8007xxxx = erro Win32 xxxx).
    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);
    private const int DiskFull = unchecked((int)0x80070070);
    private const int HandleDiskFull = unchecked((int)0x80070027);

    public static string Describe(Exception ex) => ex switch
    {
        ConversionException => ex.Message,
        FileNotFoundException f =>
            $"Arquivo não encontrado{Name(f.FileName)}. Ele pode ter sido movido, renomeado ou apagado.",
        DirectoryNotFoundException => "A pasta do arquivo não existe mais (foi movida, renomeada ou apagada).",
        PathTooLongException => "O caminho do arquivo é longo demais. Mova-o para uma pasta mais curta e tente de novo.",
        UnauthorizedAccessException =>
            "Sem permissão para ler ou gravar o arquivo. Ele pode estar marcado como somente leitura ou numa pasta protegida.",
        IOException io when io.HResult is SharingViolation or LockViolation =>
            "O arquivo está aberto em outro programa. Feche-o e tente de novo.",
        IOException io when io.HResult is DiskFull or HandleDiskFull => "Não há espaço livre suficiente no disco.",
        OutOfMemoryException or InsufficientMemoryException =>
            "Memória insuficiente para processar este arquivo. Tente um arquivo menor ou feche outros programas.",
        IOException => "Erro ao ler ou gravar o arquivo: " + ex.Message,
        _ => "Erro inesperado: " + ex.Message,
    };

    private static string Name(string? path) => string.IsNullOrEmpty(path) ? "" : $" ({Path.GetFileName(path)})";
}
