namespace Multility.Core.Explorer;

/// <summary>Um item do submenu "Converter com o Multility".</summary>
/// <param name="Label">Texto mostrado.</param>
/// <param name="FormatId">Formato de saída, ou null para "Abrir no Multility".</param>
/// <param name="SeparatorBefore">Linha separadora acima do item.</param>
public sealed record ExplorerMenuItem(string Label, string? FormatId, bool SeparatorBefore = false);

/// <summary>Um valor a gravar no Registro. <paramref name="Name"/> vazio = valor padrão da chave.</summary>
/// <param name="Key">Caminho a partir de <c>HKCU\Software\Classes</c>.</param>
/// <param name="Value">string (REG_SZ) ou int (REG_DWORD).</param>
public sealed record RegistryEntry(string Key, string Name, object Value);

/// <summary>
/// Menu do botão direito do Explorer: decide os itens de cada extensão e as chaves do Registro. É um menu estático
/// (sem DLL dentro do Explorer): cada item só chama <c>Multility.exe --convert=formato "arquivo"</c>. Quem grava é o App.
/// </summary>
public static class ExplorerMenu
{
    public const string Title = "Converter com o Multility";
    public const string OpenLabel = "Abrir no Multility";

    /// <summary>Nome da chave do verbo; também é o que a remoção procura em cada extensão.</summary>
    public const string VerbKey = "Multility";

    /// <summary>Associações por extensão que valem seja qual for o programa padrão do usuário.</summary>
    public const string AssociationsKey = "SystemFileAssociations";

    /// <summary>Valor extra na chave do verbo com o executável registrado (para reconhecer a pasta movida).</summary>
    public const string ExecutableValue = "MultilityExe";

    /// <summary>ECF_SEPARATORBEFORE, do Explorer.</summary>
    private const int SeparatorBeforeFlag = 0x20;

    /// <summary>
    /// Itens do submenu de uma extensão (com ponto): os formatos mais usados do tipo, sem o que o arquivo já tem, e
    /// "Abrir no Multility" para o resto. Vazio se a extensão não é convertível.
    /// </summary>
    public static IReadOnlyList<ExplorerMenuItem> ItemsFor(string extension)
    {
        var sample = "x" + extension;
        List<ExplorerMenuItem> items = AutoConvert.Detect(sample) switch
        {
            SourceKind.Image => [new("JPG", "jpg"), new("PNG", "png"), new("WebP", "webp"), new("AVIF", "avif"), new("TIFF", "tiff"), new("PDF", "pdf")],
            SourceKind.Video =>
            [
                new("MP4 (H.264)", "mp4"), new("WebM", "webm"), new("MOV", "mov"), new("GIF animado", "gif-anim"),
                new("MP3 (só o áudio)", "mp3", SeparatorBefore: true), new("M4A (só o áudio)", "m4a"),
            ],
            SourceKind.Audio => [new("MP3", "mp3"), new("M4A (AAC)", "m4a"), new("WAV", "wav"), new("FLAC", "flac"), new("OGG", "ogg")],
            SourceKind.Pdf =>
            [
                new("JPG (uma imagem por página)", "jpg"), new("PNG (uma imagem por página)", "png"),
                new("Texto (TXT)", "pdf-txt", SeparatorBefore: true), new("PDF/A", "pdf-pdfa"), new("PDF em tons de cinza", "pdf-gray"),
            ],
            SourceKind.Subtitle => [new("SRT", "sub-srt"), new("VTT (WebVTT)", "sub-vtt"), new("ASS", "sub-ass")],
            SourceKind.Text => [new("TXT em UTF-8", "txt-utf8"), new("TXT em ANSI (Windows-1252)", "txt-ansi")],
            SourceKind.Data => [new("JSON", "data-json"), new("CSV (Excel)", "data-csv")],
            SourceKind.Markup => Conversion.TextTargets.IsMarkdown(sample)
                ? [new("PDF", "markup-pdf"), new("HTML", "markup-html")]
                : [new("PDF", "markup-pdf")],
            _ => [],
        };
        if (items.Count == 0) return items;

        items.RemoveAll(i => AutoConvert.IsAlreadyIn(sample, i.FormatId!));
        items.Add(new(OpenLabel, null, SeparatorBefore: true));
        return items;
    }

    /// <summary>Todas as chaves e valores do menu para o executável em <paramref name="exePath"/>.</summary>
    public static IReadOnlyList<RegistryEntry> Build(string exePath)
    {
        var entries = new List<RegistryEntry>();
        var icon = $"\"{exePath}\",0";
        foreach (var ext in AutoConvert.InputExtensions)
        {
            var root = VerbPath(ext);
            entries.Add(new(root, "MUIVerb", Title));
            entries.Add(new(root, "Icon", icon));
            entries.Add(new(root, "SubCommands", "")); // vazio = os subitens estão em "shell", logo abaixo
            entries.Add(new(root, "MultiSelectModel", "Player")); // sem isto o menu some acima de 15 arquivos (aqui, 100)
            entries.Add(new(root, ExecutableValue, exePath));

            var items = ItemsFor(ext);
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                // O Explorer ordena os subitens pelo nome da chave.
                var key = $@"{root}\shell\{i + 1:00}_{item.FormatId ?? "abrir"}";
                entries.Add(new(key, "MUIVerb", item.Label));
                entries.Add(new(key, "MultiSelectModel", "Player"));
                if (item.SeparatorBefore && i > 0) entries.Add(new(key, "CommandFlags", SeparatorBeforeFlag));
                if (item.FormatId is null) entries.Add(new(key, "Icon", icon));
                entries.Add(new($@"{key}\command", "", CommandLine(exePath, item.FormatId)));
            }
        }
        return entries;
    }

    public static string VerbPath(string extension) => $@"{AssociationsKey}\{extension}\shell\{VerbKey}";

    private static string CommandLine(string exePath, string? formatId) => formatId is null
        ? $"\"{exePath}\" \"%1\""
        : $"\"{exePath}\" {LaunchRequest.ConvertOption}{formatId} \"%1\"";
}
