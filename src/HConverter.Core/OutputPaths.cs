namespace HConverter.Core;

public static class OutputPaths
{
    /// <summary>
    /// Define o caminho de saída sem nunca sobrescrever nada:
    /// "foto.heic" → "foto.png"; se já existir, "foto (1).png", "foto (2).png"...
    /// </summary>
    public static string Resolve(string inputPath, OutputFormat format, string? outputDirectory, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var dir = string.IsNullOrWhiteSpace(outputDirectory)
            ? Path.GetDirectoryName(Path.GetFullPath(inputPath))!
            : outputDirectory;
        var stem = Path.GetFileNameWithoutExtension(inputPath);

        var candidate = Path.Combine(dir, stem + format.Extension);
        if (!exists(candidate) && !SamePath(candidate, inputPath)) return candidate;

        for (var i = 1; i < 10_000; i++)
        {
            candidate = Path.Combine(dir, $"{stem} ({i}){format.Extension}");
            if (!exists(candidate)) return candidate;
        }

        throw new ConversionException($"Não foi possível escolher um nome livre para {stem}{format.Extension}.");
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
}
