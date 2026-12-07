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
            _ => one ? "arquivo" : "arquivos",
        };
    }
}
