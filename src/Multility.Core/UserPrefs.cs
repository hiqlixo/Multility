using System.Text.Json;

namespace Multility.Core;

/// <summary>Preferências locais (favoritos e recentes), salvas em JSON na pasta do usuário.</summary>
public sealed class UserPrefs
{
    public const int MaxRecents = 8;

    public List<string> Favorites { get; set; } = ["convert-image", "convert-media", "merge-pdf"];

    public List<string> Recents { get; set; } = [];

    /// <summary>Último formato escolhido no Conversor para cada tipo de arquivo (ex.: "Image" → "webp").</summary>
    public Dictionary<string, string> ConverterFormats { get; set; } = [];

    /// <summary>Tecla que abre a roda ao arrastar arquivos: "shift", "ctrl", "alt" ou "off" (desligada).</summary>
    public string WheelKey { get; set; } = "shift";

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Multility", "prefs.json");

    public bool IsFavorite(string toolId) => Favorites.Contains(toolId);

    /// <returns>true se passou a ser favorito.</returns>
    public bool ToggleFavorite(string toolId)
    {
        if (Favorites.Remove(toolId)) return false;
        Favorites.Add(toolId);
        return true;
    }

    public void Touch(string toolId)
    {
        Recents.Remove(toolId);
        Recents.Insert(0, toolId);
        if (Recents.Count > MaxRecents) Recents.RemoveRange(MaxRecents, Recents.Count - MaxRecents);
    }

    public static UserPrefs Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var prefs = JsonSerializer.Deserialize<UserPrefs>(File.ReadAllText(path));
                if (prefs is not null)
                {
                    // Arquivo editado à mão ou de versão antiga: sem nulos nem repetidos.
                    prefs.Favorites = Clean(prefs.Favorites);
                    prefs.Recents = Clean(prefs.Recents);
                    prefs.ConverterFormats = (prefs.ConverterFormats ?? [])
                        .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                        .ToDictionary(kv => kv.Key, kv => kv.Value);
                    if (prefs.WheelKey is not ("shift" or "ctrl" or "alt" or "off")) prefs.WheelKey = "shift";
                    if (prefs.Recents.Count > MaxRecents) prefs.Recents.RemoveRange(MaxRecents, prefs.Recents.Count - MaxRecents);
                    return prefs;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            // Arquivo corrompido ou inacessível: volta ao padrão.
        }
        return new UserPrefs();
    }

    /// <summary>Tira favoritos e recentes de ferramentas que não existem (mais) no catálogo.</summary>
    public void RemoveUnknown(Func<string, bool> isKnown)
    {
        Favorites.RemoveAll(id => !isKnown(id));
        Recents.RemoveAll(id => !isKnown(id));
    }

    private static List<string> Clean(List<string>? ids) =>
        (ids ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Preferências são conveniência; falhar ao salvar não deve derrubar o app.
        }
    }
}
