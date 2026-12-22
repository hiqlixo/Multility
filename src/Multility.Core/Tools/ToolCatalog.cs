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
            ["reduzir", "tamanho", "otimizar", "compactar"], Img, IsAvailable: true),
        new("resize-image", "Redimensionar", "Por pixels, porcentagem ou tamanho máximo", "images",
            ["tamanho", "escala", "pixels", "resolução"], Img, IsAvailable: true),
        new("crop-image", "Recortar", "Em proporção fixa: 1:1, 4:3, 16:9…", "images", ["cortar", "crop", "proporção"], Img, IsAvailable: true),
        new("rotate-image", "Girar e espelhar", "90°, 180° ou espelho horizontal", "images", ["rodar", "virar", "espelho"], Img, IsAvailable: true),
        new("strip-exif", "Remover EXIF/GPS", "Tira localização e dados da câmera", "images",
            ["metadados", "privacidade", "localização", "exif", "gps"], Img, IsAvailable: true),
        new("watermark-image", "Marca d'água em imagem", "Texto no canto, no centro ou repetido", "images",
            ["marca", "logo", "assinatura", "proteger"], Img, IsAvailable: true),
        new("combine-images", "Juntar imagens", "Lado a lado ou uma embaixo da outra", "images",
            ["unir", "colagem", "emendar", "print"], Img, IsAvailable: true),

        // PDF
        new("merge-pdf", "Juntar PDF", "Une PDFs e imagens em um só arquivo", "pdf",
            ["unir", "combinar", "mesclar"], [FileKind.Pdf, FileKind.Image], IsAvailable: true),
        new("split-pdf", "Dividir PDF", "Página a página, por intervalos ou extrair páginas", "pdf",
            ["separar", "extrair páginas", "partes"], Pdf, IsAvailable: true),
        new("delete-pages", "Excluir páginas", "Remove as páginas informadas", "pdf", ["apagar", "remover", "tirar"], Pdf, IsAvailable: true),
        new("reorder-pdf", "Organizar páginas", "Arraste miniaturas; gire ou exclua páginas", "pdf",
            ["ordem", "reordenar", "organizar"], Pdf, IsAvailable: true),
        new("rotate-pdf", "Girar páginas", "Todas ou só as informadas", "pdf", ["rodar", "virar", "deitado"], Pdf, IsAvailable: true),
        new("compress-pdf", "Comprimir PDF", "Para anexar em e-mail e sistemas", "pdf", ["reduzir", "tamanho", "compactar"], Pdf, IsAvailable: true),
        new("images-to-pdf", "Imagens → PDF", "Fotos de documentos em um só PDF", "pdf",
            ["foto", "digitalizar", "scanner", "jpg"], Img, IsAvailable: true),
        new("pdf-to-images", "PDF → imagens", "Cada página como PNG ou JPG", "pdf", ["png", "jpg", "exportar", "foto"], Pdf, IsAvailable: true),
        new("protect-pdf", "Proteger com senha", "Criptografia AES-256", "pdf", ["senha", "criptografar", "bloquear"], Pdf, IsAvailable: true),
        new("unlock-pdf", "Desbloquear PDF", "Remove a senha que você conhece", "pdf", ["senha", "liberar", "destravar"], Pdf, IsAvailable: true),
        new("page-numbers", "Numerar páginas", "\"1 de 10\" no rodapé ou no topo", "pdf", ["número", "paginação", "rodapé"], Pdf, IsAvailable: true),
        new("watermark-pdf", "Marca d'água em PDF", "Texto semitransparente em todas as páginas", "pdf",
            ["marca", "confidencial", "cópia", "carimbo"], Pdf, IsAvailable: true),
        new("interleave-pdf", "Juntar frente e verso", "Intercala duas digitalizações (frentes e versos)", "pdf",
            ["scanner", "duplex", "verso", "intercalar"], Pdf, IsAvailable: true),
        new("ocr-pdf", "OCR: PDF pesquisável", "Reconhece o texto de PDFs escaneados e fotos", "pdf",
            ["ocr", "texto", "reconhecer", "escaneado", "digitalizado", "pesquisar", "copiar texto", "tesseract"],
            [FileKind.Pdf, FileKind.Image], IsAvailable: true),

        // Mídia
        new("convert-media", "Converter áudio/vídeo", "MP4, HEVC, WebM, MP3, FLAC e outros", "media",
            ["formato", "mp4", "mp3", "mov", "hevc", "webm", "flac", "m4a"], Av, IsAvailable: true),
        new("extract-audio", "Extrair áudio", "Do vídeo para MP3 ou M4A", "media", ["som", "mp3", "trilha"], Vid, IsAvailable: true),
        new("trim-media", "Aparar", "Corta início e fim, rápido ou no quadro exato", "media", ["cortar", "trim", "trecho"], Av,
            IsAvailable: true),
        new("compress-video", "Comprimir vídeo", "Para WhatsApp e e-mail, ou caber em X MB", "media",
            ["reduzir", "tamanho", "whatsapp", "email", "h265", "hevc"], Vid, IsAvailable: true),
        new("video-to-gif", "Vídeo → GIF", "Com paleta otimizada (ou WebP animado)", "media", ["animação", "gif", "webp"], Vid,
            IsAvailable: true),
        new("audio-volume", "Volume e normalizar", "Aumenta, reduz ou iguala o volume", "media",
            ["som", "alto", "baixo", "normalizar", "loudness"], Av, IsAvailable: true),

        // Texto
        new("word-count", "Contador de palavras", "Palavras, caracteres e tempo de leitura", "text",
            ["caracteres", "contar", "leitura"], Txt, IsAvailable: true),
        new("clean-text", "Limpar texto", "Espaços e quebras de linha de PDF colado", "text", ["formatar", "espaços", "quebras"], Txt, IsAvailable: true),
        new("change-case", "Maiúsculas e minúsculas", "MAIÚSCULAS, minúsculas, Título", "text", ["caixa", "caps", "título"], Txt, IsAvailable: true),
        new("sort-lines", "Ordenar linhas", "Ordena e remove linhas duplicadas ou vazias", "text",
            ["ordem", "duplicadas", "lista", "alfabética"], Txt, IsAvailable: true),
        new("diff-text", "Comparar textos", "Mostra o que mudou entre duas versões", "text", ["diferença", "diff", "versão"], Txt, IsAvailable: true),
        new("markdown", "Editor Markdown", "Com prévia lado a lado", "text", ["md", "editor", "notas"], Txt, IsAvailable: true),

        // Utilidades
        // Conversor: uma aba só para converter qualquer arquivo (também tem item próprio na barra lateral).
        new(ConverterId, "Conversor", "Solte qualquer arquivo e escolha o formato", "utilities",
            ["converter", "conversão", "transformar", "formato", "extensão", "mudar formato", "heic", "jpg", "png", "webp", "mp3", "mp4",
             "pdf para imagem", "extrair áudio",
             "raw", "dng", "cr2", "nef", "arw", "jpeg xl", "jxl", "jpeg 2000", "tga", "qoi", "pdf para texto", "pdf/a", "pdfa",
             "arquivamento", "tons de cinza", "preto e branco",
             "legenda", "srt", "vtt", "avi", "wma", "toque iphone", "m4r", "capa",
                         "csv", "json", "planilha", "markdown para pdf", "html para pdf", "utf-8", "ansi", "codificação", "acentos"],
            // Texto (.txt, .md, .html) fica com as ferramentas de texto nas sugestões; o Conversor também os aceita na aba.
            [FileKind.Image, FileKind.Audio, FileKind.Video, FileKind.Pdf, FileKind.Data], IsAvailable: true),
        new("unit-converter", "Conversor de unidades", "Comprimento, massa, temperatura, pressão e mais", "utilities",
            ["medidas", "metros", "quilos", "litros", "temperatura", "mmhg", "pressão", "calorias", "bytes"], None, IsAvailable: true),
        new("date-calc", "Datas e idade", "Diferença entre datas, idade e dias úteis", "utilities",
            ["dias", "prazo", "aniversário", "calendário", "feriados", "úteis", "semanas"], None, IsAvailable: true),
        new("qr-code", "QR Code", "Gera e lê QR (link, texto, Wi-Fi, WhatsApp)", "utilities",
            ["qr", "código", "link", "wifi", "whatsapp", "ler"], [FileKind.Image], IsAvailable: true),
        new("calculator", "Calculadora", "Científica, com histórico", "utilities", ["conta", "matemática", "porcentagem"], None,
            IsAvailable: true),

        // Segurança
        new("password", "Gerador de senhas", "Senhas e frases-senha", "security", ["senha", "aleatória", "segura"], None,
            IsAvailable: true),
        new("file-hash", "Hash de arquivo", "SHA-256 para conferir downloads", "security", ["checksum", "sha", "md5", "integridade"],
            Enum.GetValues<FileKind>(), IsAvailable: true),
        new("strip-metadata", "Remover metadados", "Imagens, PDF e Word/Excel/PowerPoint", "security",
            ["privacidade", "exif", "autor", "gps"], [FileKind.Image, FileKind.Pdf, FileKind.Document], IsAvailable: true),
        new("anonymize-text", "Anonimizar texto", "Oculta nomes, CPF, telefone e e-mail", "security",
            ["cpf", "lgpd", "ocultar", "privacidade", "cns"], Txt, IsAvailable: true),
    ];

    /// <summary>Id da aba Conversor (imagens, áudio, vídeo e PDF numa fila só).</summary>
    public const string ConverterId = "converter";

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

    /// <summary>
    /// Ferramentas que aceitam todos os tipos soltos, disponíveis primeiro. O Conversor vem na frente sempre que houver
    /// algum arquivo convertível (os outros entram na fila dele como "Formato não suportado").
    /// </summary>
    public static IReadOnlyList<ToolInfo> SuggestFor(IReadOnlyCollection<FileKind> kinds, int max = 6)
    {
        var distinct = kinds.Distinct().ToList();
        if (distinct.Count == 0) return [];
        var converter = ById(ConverterId)!;
        var others = All
            .Where(t => t != converter && distinct.All(t.AcceptsKind))
            .OrderByDescending(t => t.IsAvailable);
        IEnumerable<ToolInfo> first = distinct.Any(converter.AcceptsKind) ? [converter] : [];
        return first.Concat(others).Take(max).ToList();
    }

    private static int Score(ToolInfo tool, string q)
    {
        var whole = ScoreTerm(tool, q);
        if (whole > 0 || !q.Contains(' ')) return whole;
        // Várias palavras em qualquer ordem ("pdf juntar", "video comprimir"): todas precisam bater em algo.
        var terms = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return terms.Min(t => ScoreTerm(tool, t));
    }

    private static int ScoreTerm(ToolInfo tool, string q)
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
