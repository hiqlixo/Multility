namespace Multility.Core;

/// <summary>Arquivos soltos, colados ou escolhidos: abre pastas (com subpastas) e ignora o que não existe.</summary>
public static class InputFiles
{
    /// <summary>Limite de arquivos por vez, para uma pasta enorme (ex.: C:\) não travar o app.</summary>
    public const int DefaultMax = 5000;

    private static readonly EnumerationOptions FolderOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false,
    };

    /// <param name="filter">Só para arquivos dentro de pastas (arquivos soltos diretamente sempre entram).</param>
    /// <param name="folderOrder">Ordem dos arquivos de cada pasta (ex.: natural, como o Explorer).</param>
    /// <returns>Arquivos sem repetição, na ordem recebida; <c>Truncated</c> = passou de <paramref name="max"/>.</returns>
    public static (List<string> Files, bool Truncated) Expand(IEnumerable<string> paths, Func<string, bool>? filter = null,
        IComparer<string>? folderOrder = null, int max = DefaultMax)
    {
        var files = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in paths)
        {
            if (string.IsNullOrWhiteSpace(p)) continue;
            if (Directory.Exists(p))
            {
                IEnumerable<string> inFolder;
                try
                {
                    inFolder = Directory.EnumerateFiles(p, "*", FolderOptions);
                    if (filter is not null) inFolder = inFolder.Where(filter);
                    // Lê só um pouco além do limite antes de ordenar.
                    var list = inFolder.Take(max - files.Count + 1).ToList();
                    if (folderOrder is not null) list.Sort(folderOrder);
                    inFolder = list;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
                foreach (var f in inFolder)
                {
                    if (files.Count >= max) return (files, true);
                    if (seen.Add(f)) files.Add(f);
                }
            }
            else if (File.Exists(p))
            {
                if (files.Count >= max) return (files, true);
                if (seen.Add(p)) files.Add(p);
            }
        }
        return (files, false);
    }
}
