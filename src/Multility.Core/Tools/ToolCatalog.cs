using System.Globalization;
using System.Text;

namespace Multility.Core.Tools;

/// <param name="Monogram">Letra mostrada no selo colorido da categoria.</param>
/// <param name="Accent">Cor do selo, em hexadecimal (#RRGGBB).</param>
public sealed record ToolCategory(string Id, string Name, string Monogram, string Accent);

/// <param name="Accepts">Tipos de arquivo que a ferramenta aceita (vazio = não recebe arquivos).</param>
/// <param name="IsAvailable">false = aparece como "Em breve".</param>
public sealed record ToolInfo(
    string Id,
    string Name,
    string Description,
    string CategoryId,
    string[] Keywords,
    FileKind[] Accepts,
    bool IsAvailable = false)
{
    public bool AcceptsKind(FileKind kind) => Array.IndexOf(Accepts, kind) >= 0;
}

public static class ToolCatalog
{
    public static readonly IReadOnlyList<ToolCategory> Categories =
    [
        new("images", "Imagens", "I", "#FFB070"),
        new("pdf", "PDF", "P", "#FF8A8A"),
        new("media", "Mídia", "V", "#9D8CFF"),
        new("text", "Texto", "T", "#7FD6C8"),
        new("utilities", "Utilidades", "U", "#8FC8FF"),
        new("security", "Segurança", "S", "#C9D27A"),
    ];

    private static readonly FileKind[] Img = [FileKind.Image];
    private static readonly FileKind[] Pdf = [FileKind.Pdf];
    private static readonly FileKind[] Av = [FileKind.Audio, FileKind.Video];
    private static readonly FileKind[] Vid = [FileKind.Video];
    private static readonly FileKind[] Txt = [FileKind.Text];
    private static readonly FileKind[] None = [];

    public static readonly IReadOnlyList<ToolInfo> All =
    [
        // Imagens
        new("convert-image", "Converter imagem", "HEIC, AVIF, WebP, PNG, JPG e outros", "images",
            ["formato", "heic", "png", "jpg", "jpeg", "webp", "avif", "converter"], Img, IsAvailable: true),
        new("compress-image", "Comprimir imagem", "Reduz o tamanho mantendo a qualidade", "images",
            ["reduzir", "tamanho", "otimizar", "compactar"], Img),
        new("resize-image", "Redimensionar", "Por pixels, porcentagem ou tamanho máximo", "images",
            ["tamanho", "escala", "pixels", "resolução"], Img),
        new("crop-image", "Recortar", "Livre ou em proporções fixas", "images", ["cortar", "crop", "proporção"], Img),
        new("strip-exif", "Remover EXIF/GPS", "Tira localização e dados da câmera", "images",
            ["metadados", "privacidade", "localização", "exif", "gps"], Img),

        // PDF
        new("merge-pdf", "Juntar PDF", "Une vários arquivos em um", "pdf", ["unir", "combinar", "mesclar"], [FileKind.Pdf, FileKind.Image]),
        new("split-pdf", "Dividir PDF", "Por intervalo ou página a página", "pdf", ["separar", "extrair páginas"], Pdf),
        new("reorder-pdf", "Reordenar páginas", "Arraste miniaturas para a nova ordem", "pdf",
            ["ordem", "organizar", "girar", "excluir páginas"], Pdf),
        new("compress-pdf", "Comprimir PDF", "Para anexar em e-mail e sistemas", "pdf", ["reduzir", "tamanho", "compactar"], Pdf),
        new("images-to-pdf", "Imagens → PDF", "Fotos de exames em um só PDF", "pdf", ["foto", "digitalizar", "scanner"], Img),
        new("ocr-pdf", "OCR", "Torna PDF escaneado pesquisável", "pdf", ["texto", "reconhecer", "escaneado", "digitalizado"], [FileKind.Pdf, FileKind.Image]),

        // Mídia
        new("convert-media", "Converter áudio/vídeo", "MP4, HEVC, WebM, MP3, FLAC e outros", "media",
            ["formato", "mp4", "mp3", "mov", "hevc", "webm", "flac", "m4a"], Av, IsAvailable: true),
        new("trim-media", "Aparar", "Corta início e fim sem recodificar", "media", ["cortar", "trim", "trecho"], Av),
        new("extract-audio", "Extrair áudio", "Do vídeo para MP3 ou M4A", "media", ["som", "mp3", "trilha"], Vid, IsAvailable: true),
        new("video-to-gif", "Vídeo → GIF", "Com paleta otimizada", "media", ["animação", "gif"], Vid),
        new("compress-video", "Comprimir vídeo", "Caber em X MB", "media", ["reduzir", "tamanho", "whatsapp", "email"], Vid),

        // Texto
        new("word-count", "Contador de palavras", "Palavras, caracteres e tempo de leitura", "text",
            ["caracteres", "contar", "leitura"], Txt),
        new("clean-text", "Limpar texto", "Espaços, quebras e linhas duplicadas", "text", ["formatar", "espaços", "duplicadas"], Txt),
        new("markdown", "Editor Markdown", "Com prévia lado a lado", "text", ["md", "editor", "notas"], Txt),

        // Utilidades
        new("clinical-units", "Unidades clínicas", "mg/dL ↔ mmol/L, °C/°F, lb/kg", "utilities",
            ["glicose", "colesterol", "creatinina", "mg/dl", "mmol", "laboratório", "exame"], None),
        new("unit-converter", "Conversor de unidades", "Comprimento, massa, volume e mais", "utilities",
            ["medidas", "metros", "quilos", "litros"], None),
        new("calculator", "Calculadora", "Científica, com histórico", "utilities", ["conta", "matemática"], None),
        new("qr-code", "QR Code", "Gera PNG ou SVG", "utilities", ["qr", "código", "link"], None),

        // Segurança
        new("password", "Gerador de senhas", "Senhas e frases-senha", "security", ["senha", "aleatória", "segura"], None),
        new("strip-metadata", "Remover metadados", "Imagens, PDF e documentos", "security",
            ["privacidade", "exif", "autor"], [FileKind.Image, FileKind.Pdf]),
    ];

    public static ToolInfo? ById(string id) => All.FirstOrDefault(t => t.Id == id);

    public static ToolCategory Category(string id) => Categories.First(c => c.Id == id);

    public static IReadOnlyList<ToolInfo> InCategory(string categoryId) =>
        All.Where(t => t.CategoryId == categoryId).ToList();

    /// <summary>Busca sem acentos e sem diferenciar maiúsculas; disponíveis e melhores correspondências primeiro.</summary>
    public static IReadOnlyList<ToolInfo> Search(string? query, int max = 8)
    {
        var q = Normalize(query);
        if (q.Length == 0)
        {
            return All.Where(t => t.IsAvailable).Concat(All.Where(t => !t.IsAvailable)).Take(max).ToList();
        }

        return All
            .Select(t => (Tool: t, Score: Score(t, q)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score + (x.Tool.IsAvailable ? 5 : 0))
            .ThenBy(x => x.Tool.Name, StringComparer.CurrentCulture)
            .Take(max)
            .Select(x => x.Tool)
            .ToList();
    }

    /// <summary>Ferramentas que aceitam todos os tipos soltos, disponíveis primeiro.</summary>
    public static IReadOnlyList<ToolInfo> SuggestFor(IReadOnlyCollection<FileKind> kinds, int max = 6)
    {
        var distinct = kinds.Distinct().ToList();
        if (distinct.Count == 0) return [];
        return All
            .Where(t => distinct.All(t.AcceptsKind))
            .OrderByDescending(t => t.IsAvailable)
            .Take(max)
            .ToList();
    }

    private static int Score(ToolInfo tool, string q)
    {
        var name = Normalize(tool.Name);
        if (name.StartsWith(q, StringComparison.Ordinal)) return 100;
        if (name.Split(' ', '/', '→').Any(w => w.StartsWith(q, StringComparison.Ordinal))) return 80;
        if (name.Contains(q, StringComparison.Ordinal)) return 60;
        if (tool.Keywords.Any(k => Normalize(k).StartsWith(q, StringComparison.Ordinal))) return 50;
        if (tool.Keywords.Any(k => Normalize(k).Contains(q, StringComparison.Ordinal))) return 40;
        if (Normalize(Category(tool.CategoryId).Name).StartsWith(q, StringComparison.Ordinal)) return 30;
        if (Normalize(tool.Description).Contains(q, StringComparison.Ordinal)) return 20;
        return 0;
    }

    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
