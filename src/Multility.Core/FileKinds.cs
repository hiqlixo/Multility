namespace Multility.Core;

/// <summary>Tipo amplo de arquivo, usado pela área de soltar universal para sugerir ferramentas.</summary>
public enum FileKind
{
    Other,
    Image,
    Audio,
    Video,
    Pdf,
    Text,
    Data,
    Archive,
    Document,
}

public static class FileKinds
{
    private static readonly Dictionary<string, FileKind> Extra = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = FileKind.Pdf,
        [".txt"] = FileKind.Text, [".md"] = FileKind.Text, [".markdown"] = FileKind.Text, [".rtf"] = FileKind.Text,
        [".log"] = FileKind.Text, [".html"] = FileKind.Text, [".htm"] = FileKind.Text,
        [".csv"] = FileKind.Data, [".tsv"] = FileKind.Data, [".json"] = FileKind.Data, [".xml"] = FileKind.Data,
        [".yaml"] = FileKind.Data, [".yml"] = FileKind.Data,
        [".zip"] = FileKind.Archive, [".7z"] = FileKind.Archive, [".rar"] = FileKind.Archive, [".tar"] = FileKind.Archive,
        [".gz"] = FileKind.Archive,
        [".docx"] = FileKind.Document, [".xlsx"] = FileKind.Document, [".pptx"] = FileKind.Document,
        [".docm"] = FileKind.Document, [".xlsm"] = FileKind.Document, [".pptm"] = FileKind.Document,
        [".doc"] = FileKind.Document, [".xls"] = FileKind.Document, [".ppt"] = FileKind.Document, [".odt"] = FileKind.Document,
    };

    public static FileKind Detect(string path)
    {
        switch (Formats.KindOf(path))
        {
            case MediaKind.Image: return FileKind.Image;
            case MediaKind.Audio: return FileKind.Audio;
            case MediaKind.Video: return FileKind.Video;
        }
        return Extra.TryGetValue(Path.GetExtension(path), out var kind) ? kind : FileKind.Other;
    }

    /// <summary>Extensões reconhecidas como este tipo, com ponto.</summary>
    public static IEnumerable<string> ExtensionsOf(FileKind kind) => kind switch
    {
        FileKind.Image => Formats.InputExtensionsOf(MediaKind.Image),
        FileKind.Audio => Formats.InputExtensionsOf(MediaKind.Audio),
        FileKind.Video => Formats.InputExtensionsOf(MediaKind.Video),
        _ => Extra.Where(e => e.Value == kind).Select(e => e.Key),
    };

    /// <summary>
    /// Filtro da janela "Abrir" com tudo o que os tipos aceitam (ex.: "Imagens|*.jpg;*.png|Todos os arquivos|*.*"):
    /// sai das mesmas listas que reconhecem os arquivos soltos, para os dois caminhos aceitarem o mesmo.
    /// </summary>
    public static string BrowseFilter(string label, params FileKind[] kinds) => BrowseFilter(label, kinds.SelectMany(ExtensionsOf));

    public static string BrowseFilter(string label, IEnumerable<string> extensions) =>
        $"{label}|{string.Join(';', extensions.Select(e => "*" + e))}|Todos os arquivos|*.*";

    public static string Describe(FileKind kind, int count = 1)
    {
        var one = count == 1;
        return kind switch
        {
            FileKind.Image => one ? "imagem" : "imagens",
            FileKind.Audio => one ? "áudio" : "áudios",
            FileKind.Video => one ? "vídeo" : "vídeos",
            FileKind.Pdf => one ? "PDF" : "PDFs",
            FileKind.Text => one ? "texto" : "textos",
            FileKind.Data => one ? "arquivo de dados" : "arquivos de dados",
            FileKind.Archive => one ? "arquivo compactado" : "arquivos compactados",
            FileKind.Document => one ? "documento" : "documentos",
            _ => one ? "arquivo" : "arquivos",
        };
    }
}
